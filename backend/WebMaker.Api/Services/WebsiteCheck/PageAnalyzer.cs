using System.Net;
using System.Text.RegularExpressions;

namespace WebMaker.Api.Services.WebsiteCheck;

public record PageAddress(string Street, string Number, string PostalCode, string City)
{
    public override string ToString() => $"{Street} {Number}, {PostalCode} {City}";
}

/// <summary>Fakta trukket ud af en hentet side: navn/titel, telefonnumre, CVR, e-mails, adresser, links og parkering.</summary>
public class PageFacts
{
    public string Title { get; init; } = "";
    public string Text { get; init; } = "";
    public HashSet<string> Phones { get; init; } = new();
    public HashSet<string> Cvrs { get; init; } = new();
    public HashSet<string> Emails { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public List<PageAddress> Addresses { get; init; } = new();
    public HashSet<string> PostalCodes { get; init; } = new();
    public List<string> SocialLinks { get; init; } = new();
    /// <summary>Begrundelse hvis siden er parkeret/til salg/standardside, ellers null.</summary>
    public string? ParkedReason { get; init; }
    /// <summary>Meget lidt synlig tekst (fx en side der kun bygges med JavaScript).</summary>
    public bool ThinContent { get; init; }
}

public static partial class PageAnalyzer
{
    private static readonly string[] ParkedMarkers =
    {
        "domain is for sale", "this domain is for sale", "buy this domain", "this domain may be for sale", "domænet er til salg",
        "dette domæne er til salg", "domænet kan købes", "domain parking", "parked domain", "parkeret domæne", "is parked free",
        "sedoparking", "parkingcrew", "bodis.com", "dette domæne er registreret", "this domain has been registered",
        "domænet er registreret hos", "domain is registered at", "this domain is registered at", "domain name registered",
        "website coming soon", "kommer snart", "coming soon", "under construction", "under opbygning", "under konstruktion",
        "website is under construction", "siden er under opbygning", "hjemmesiden er under opbygning",
    };

    private static readonly string[] DefaultPageMarkers =
    {
        "welcome to nginx", "apache2 default page", "apache2 ubuntu default page", "it works!", "iis windows server",
        "default web site page", "plesk default page", "web server's default page", "index of /", "cpanel",
        "welcome to your new website", "your website is ready", "this site is under maintenance",
    };

    private static readonly string[] ParkingHosts =
    {
        "sedo.com", "sedoparking.com", "dan.com", "afternic.com", "hugedomains.com", "bodis.com", "parkingcrew.net", "above.com",
        "undeveloped.com", "atom.com", "domainmarket.com", "uniregistry.com", "parklogic.com", "domainlore.com", "efty.com",
    };

    public static PageFacts Analyze(string html, string? finalHost = null)
    {
        html ??= "";
        var lowerHtml = html.ToLowerInvariant();
        var title = WebUtility.HtmlDecode(TitleRx().Match(html).Groups[1].Value).Trim();
        var siteName = WebUtility.HtmlDecode(OgSiteNameRx().Match(html).Groups[1].Value).Trim();
        var h1 = WebUtility.HtmlDecode(TagRx().Replace(H1Rx().Match(html).Groups[1].Value, " ")).Trim();

        var body = ScriptStyleRx().Replace(html, " ");
        body = BlockTagRx().Replace(body, " \n ");
        var text = WebUtility.HtmlDecode(TagRx().Replace(body, " "));
        // Bevar linjeskift (fra <br>, </p> …), så en adresse ikke flettes sammen med linjen over
        text = LineBreakRx().Replace(InlineSpaceRx().Replace(text, " "), "\n").Trim();
        if (text.Length > 150_000) text = text[..150_000];
        var lowerText = text.ToLowerInvariant();

        var phones = new HashSet<string>();
        foreach (Match m in PhoneRx().Matches(text)) phones.Add(m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value + m.Groups[4].Value);
        foreach (Match m in TelLinkRx().Matches(html)) if (NameNormalizer.PhoneDigits(m.Groups[1].Value) is { } d) phones.Add(d);

        var cvrs = new HashSet<string>();
        foreach (Match m in CvrRx().Matches(text)) cvrs.Add(new string(m.Groups[1].Value.Where(char.IsDigit).ToArray()));
        foreach (Match m in VatIdRx().Matches(html)) cvrs.Add(m.Groups[1].Value);

        var emails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in EmailRx().Matches(html))
        {
            var e = m.Value.Trim('.').ToLowerInvariant();
            if (!e.EndsWith(".png") && !e.EndsWith(".jpg") && !e.EndsWith(".webp") && !e.Contains("sentry") && !e.Contains("example.")) emails.Add(e);
        }

        var addresses = new List<PageAddress>();
        foreach (Match m in AddressRx().Matches(text))
        {
            var street = TrimStreet(m.Groups["street"].Value);
            if (street.Length < 3) continue;
            var a = new PageAddress(street, m.Groups["no"].Value.Replace(" ", ""), m.Groups["postal"].Value, m.Groups["city"].Value.Trim());
            // Samme adresse skrevet flere steder (titel, sidefod): behold én
            var dup = addresses.FindIndex(x => x.Number == a.Number && x.PostalCode == a.PostalCode
                && (x.Street.EndsWith(a.Street, StringComparison.OrdinalIgnoreCase) || a.Street.EndsWith(x.Street, StringComparison.OrdinalIgnoreCase)));
            if (dup >= 0) { if (a.Street.Length < addresses[dup].Street.Length) addresses[dup] = a; continue; }
            addresses.Add(a);
            if (addresses.Count >= 10) break;
        }
        var postals = new HashSet<string>();
        foreach (Match m in PostalCityRx().Matches(text)) postals.Add(m.Groups[1].Value);

        var social = new List<string>();
        foreach (Match m in HrefRx().Matches(html))
        {
            var href = WebUtility.HtmlDecode(m.Groups[1].Value);
            if (UrlClassifier.Classify(href) == UrlKind.Social && !social.Contains(href, StringComparer.OrdinalIgnoreCase) && social.Count < 10) social.Add(href);
        }

        var visibleLength = text.Length;
        return new PageFacts
        {
            Title = string.Join(" · ", new[] { title, siteName, h1 }.Where(s => s.Length > 0).Distinct()),
            Text = text,
            Phones = phones,
            Cvrs = cvrs,
            Emails = emails,
            Addresses = addresses,
            PostalCodes = postals,
            SocialLinks = social,
            ParkedReason = DetectParking(lowerHtml, lowerText, finalHost, visibleLength),
            ThinContent = visibleLength < 200,
        };
    }

    /// <summary>Parkeret, til salg, standard-serverside eller under opbygning.</summary>
    public static string? DetectParking(string lowerHtml, string lowerText, string? finalHost, int visibleLength)
    {
        if (finalHost != null && ParkingHosts.Any(h => finalHost == h || finalHost.EndsWith("." + h)))
            return $"viderestiller til domænesalg ({finalHost})";
        if (finalHost != null && finalHost.Contains("godaddy.com") && lowerHtml.Contains("forsale")) return "til salg via GoDaddy";
        // Markører tæller kun på små sider – en rigtig side kan godt skrive "kommer snart" om et produkt
        if (visibleLength < 3000)
        {
            var marker = ParkedMarkers.FirstOrDefault(m => lowerText.Contains(m) || lowerHtml.Contains(m));
            if (marker != null) return $"parkeret/under opbygning (\"{marker}\")";
            var def = DefaultPageMarkers.FirstOrDefault(m => lowerText.Contains(m));
            if (def != null) return $"standardside fra webserver/webhotel (\"{def}\")";
        }
        if (lowerHtml.Contains("sedoparking") || lowerHtml.Contains("parkingcrew") || lowerHtml.Contains("bodis.com/")) return "parkeringstjeneste";
        return null;
    }

    /// <summary>"Kontakt os Sifs Plads" → "Sifs Plads": behold de sidste ord der starter med stort (højst 4).</summary>
    public static string TrimStreet(string s)
    {
        var words = s.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var keep = new List<string>();
        for (var i = words.Length - 1; i >= 0 && keep.Count < 4; i--)
        {
            var w = words[i];
            if (!char.IsUpper(w[0]) && keep.Count > 0) break;
            keep.Insert(0, w);
        }
        return string.Join(' ', keep);
    }

    [GeneratedRegex(@"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex TitleRx();
    [GeneratedRegex(@"<meta[^>]+property\s*=\s*[""']og:site_name[""'][^>]*content\s*=\s*[""']([^""']*)", RegexOptions.IgnoreCase)]
    private static partial Regex OgSiteNameRx();
    [GeneratedRegex(@"<h1[^>]*>(.*?)</h1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex H1Rx();
    [GeneratedRegex(@"<(script|style|noscript|svg|template)\b[^>]*>.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ScriptStyleRx();
    [GeneratedRegex(@"<(br|/p|/div|/li|/h\d|/td|/tr|/address|/span)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockTagRx();
    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRx();
    [GeneratedRegex(@"[^\S\n]+")]
    private static partial Regex InlineSpaceRx();
    [GeneratedRegex(@"\s*\n\s*")]
    private static partial Regex LineBreakRx();
    [GeneratedRegex(@"(?<![\d])(?:\+45|0045)?[\s.]?(\d{2})[\s.\-]?(\d{2})[\s.\-]?(\d{2})[\s.\-]?(\d{2})(?![\d])")]
    private static partial Regex PhoneRx();
    [GeneratedRegex(@"href\s*=\s*[""']tel:([^""']+)", RegexOptions.IgnoreCase)]
    private static partial Regex TelLinkRx();
    [GeneratedRegex(@"(?:cvr|se)[\s\-.]*(?:nr|nummer|no)?[\s.:\-]*(?:dk[\s\-]?)?(\d{2}\s?\d{2}\s?\d{2}\s?\d{2})(?!\d)", RegexOptions.IgnoreCase)]
    private static partial Regex CvrRx();
    [GeneratedRegex(@"""vatID""\s*:\s*""(?:DK)?\s?(\d{8})""", RegexOptions.IgnoreCase)]
    private static partial Regex VatIdRx();
    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")]
    private static partial Regex EmailRx();
    [GeneratedRegex(@"(?<street>[A-ZÆØÅ][\p{L}.\-' ]{1,60}?)\s(?<no>\d{1,4}\s?[A-Za-z]?)(?:\s*,?\s*\d{1,2}\.?\s*(?:sal|th|tv|mf|st)\.?)?[\s,]+(?:DK[\s\-]?)?(?<postal>[1-9]\d{3})\s+(?<city>[A-ZÆØÅ][\p{L}\-]+(?:\s[A-ZÆØÅ]\.?(?![\p{L}]))?)")]
    private static partial Regex AddressRx();
    [GeneratedRegex(@"(?<!\d)([1-9]\d{3})\s+[A-ZÆØÅ][\p{L}]+")]
    private static partial Regex PostalCityRx();
    [GeneratedRegex(@"href\s*=\s*[""'](https?://[^""']+)", RegexOptions.IgnoreCase)]
    private static partial Regex HrefRx();
}
