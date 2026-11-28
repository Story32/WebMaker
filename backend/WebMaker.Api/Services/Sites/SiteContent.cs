using System.Text.Json;
using System.Text.Json.Serialization;

namespace WebMaker.Api.Services.Sites;

public class SiteServiceItem
{
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string? Price { get; set; }
}

/// <summary>Alt indhold på en genereret side. Gemmes som JSON på Site og kan redigeres i admin.</summary>
public class SiteContent
{
    public string BusinessName { get; set; } = "";
    public string Icon { get; set; } = "✦";
    public string Layout { get; set; } = "classic"; // classic | bold | minimal
    public string PrimaryColor { get; set; } = "#1f2937";
    public string AccentColor { get; set; } = "#2563eb";

    public string HeroTitle { get; set; } = "";
    public string HeroSubtitle { get; set; } = "";
    public string? HeroImageUrl { get; set; }
    public string CtaLabel { get; set; } = "Kontakt os";

    public string AboutTitle { get; set; } = "Om os";
    public string About { get; set; } = "";
    public List<string> Usps { get; set; } = new();
    public string ServicesTitle { get; set; } = "Det tilbyder vi";
    public List<SiteServiceItem> Services { get; set; } = new();
    public List<string> Gallery { get; set; } = new();

    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Street { get; set; }
    public string? PostalCode { get; set; }
    public string? City { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    /// <summary>Linjer som "Mandag–fredag: 09:00–17:30".</summary>
    public List<string> OpeningHours { get; set; } = new();
    public string? FacebookUrl { get; set; }
    public string? InstagramUrl { get; set; }
    public string? Cvr { get; set; }

    public bool ShowContactForm { get; set; } = true;
    public string SeoDescription { get; set; } = "";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);
    public static SiteContent FromJson(string json)
    {
        try { return JsonSerializer.Deserialize<SiteContent>(json, Json) ?? new SiteContent(); }
        catch { return new SiteContent(); }
    }
}
