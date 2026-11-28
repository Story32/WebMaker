using WebMaker.Api.Data;
using WebMaker.Api.Services.Categories;

namespace WebMaker.Api.Services.Sites;

/// <summary>Bygger standard-indhold til en side ud fra virksomhedens data og branche (+ evt. AI-tekster).</summary>
public class SiteBuilder
{
    private readonly AiCopywriter _ai;
    public SiteBuilder(AiCopywriter ai) => _ai = ai;

    public static string LayoutFor(string category) => category switch
    {
        "elektriker" or "vvs" or "tomrer" or "maler" or "murer" or "tag" or "auto" or "rengoring" or "fitness" or "gartner" => "bold",
        "frisor" or "skonhed" or "klinik" or "radgivning" => "minimal",
        _ => "classic"
    };

    public async Task<SiteContent> BuildAsync(Business b, bool useAi, string? instruction = null, CancellationToken ct = default)
    {
        var content = BuildFromTemplate(b);
        if (useAi && _ai.Enabled)
        {
            var cat = CategoryCatalog.Get(b.Category);
            var ai = await _ai.WriteAsync(b, cat, instruction, ct);
            if (ai != null) Apply(content, ai);
        }
        return content;
    }

    public static SiteContent BuildFromTemplate(Business b)
    {
        var cat = CategoryCatalog.Get(b.Category);
        var name = CategoryCatalog.DisplayName(b.Name);
        var city = string.IsNullOrWhiteSpace(b.City) ? (b.Municipality ?? "dit område") : b.City!;
        string Fill(string t) => t.Replace("{name}", name).Replace("{city}", city);

        var hours = OpeningHoursFormatter.Format(b.OpeningHours);
        var since = b.StartDate.HasValue && b.StartDate.Value.Year < DateTime.UtcNow.Year - 1 ? $" siden {b.StartDate.Value.Year}" : "";

        var usps = new List<string>
        {
            since.Length > 0 ? $"Lokalt forankret{since}" : $"Lokal {cat.Noun} i {city}",
            cat.ConsumerFacing ? "Personlig service" : "Fast pris efter aftale",
            cat.ConsumerFacing ? "Nem booking" : "Hurtigt svar",
        };
        if (!cat.ConsumerFacing) usps.Add("Ordentligt håndværk");

        var subtitle = cat.ConsumerFacing
            ? $"Velkommen til {name}. Ring, skriv eller kig forbi – vi glæder os til at se dig."
            : $"Ring eller skriv til {name} – vi vender hurtigt tilbage med et uforpligtende tilbud.";

        return new SiteContent
        {
            BusinessName = name,
            Icon = cat.Icon,
            Layout = LayoutFor(cat.Key),
            PrimaryColor = cat.PrimaryColor,
            AccentColor = cat.AccentColor,
            HeroTitle = Fill(cat.HeroTemplate),
            HeroSubtitle = subtitle,
            CtaLabel = cat.CtaLabel,
            AboutTitle = $"Om {name}",
            About = Fill(cat.AboutTemplate),
            Usps = usps,
            ServicesTitle = cat.ConsumerFacing ? "Det tilbyder vi" : "Det hjælper vi med",
            Services = cat.Services.Select(s => new SiteServiceItem { Name = s.Name, Description = s.Description, Price = s.Price }).ToList(),
            Phone = b.Phone,
            Email = b.Email,
            Street = b.Street,
            PostalCode = b.PostalCode,
            City = b.City,
            Latitude = b.Latitude,
            Longitude = b.Longitude,
            OpeningHours = hours.Count > 0 ? hours : new List<string>(),
            FacebookUrl = b.FacebookUrl,
            InstagramUrl = b.InstagramUrl,
            Cvr = b.Cvr,
            ShowContactForm = true,
            SeoDescription = Truncate($"{name} – {cat.Noun} i {city}. {Fill(cat.HeroTemplate)}. Kontakt os{(b.Phone != null ? " på " + b.Phone : "")}.", 155),
        };
    }

    public static void Apply(SiteContent c, AiCopy ai)
    {
        if (!string.IsNullOrWhiteSpace(ai.HeroTitle)) c.HeroTitle = ai.HeroTitle.Trim();
        if (!string.IsNullOrWhiteSpace(ai.HeroSubtitle)) c.HeroSubtitle = ai.HeroSubtitle.Trim();
        if (!string.IsNullOrWhiteSpace(ai.About)) c.About = ai.About.Trim();
        if (ai.Usps is { Count: > 0 }) c.Usps = ai.Usps.Where(u => !string.IsNullOrWhiteSpace(u)).Take(4).ToList();
        if (ai.Services is { Count: > 0 })
        {
            // Bevar evt. priser fra skabelonen hvis navnene matcher
            var prices = c.Services.Where(s => s.Price != null).ToDictionary(s => s.Name.ToLowerInvariant(), s => s.Price);
            c.Services = ai.Services.Where(s => !string.IsNullOrWhiteSpace(s.Name)).Take(8)
                .Select(s => new SiteServiceItem { Name = s.Name, Description = s.Description, Price = prices.GetValueOrDefault(s.Name.ToLowerInvariant()) })
                .ToList();
        }
        if (!string.IsNullOrWhiteSpace(ai.SeoDescription)) c.SeoDescription = Truncate(ai.SeoDescription, 160);
    }

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";
}
