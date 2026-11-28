namespace WebMaker.Api.Services.Sources;

/// <summary>Normaliseret virksomhed fra en vilkårlig datakilde, før den gemmes.</summary>
public class RawBusiness
{
    public string Source { get; set; } = "";
    public string? SourceId { get; set; }
    public string Name { get; set; } = "";
    public string? Cvr { get; set; }
    public string? PNumber { get; set; }
    public string? CompanyForm { get; set; }
    public DateTime? StartDate { get; set; }
    public bool? IsActive { get; set; }
    public string? IndustryCode { get; set; }
    public string? IndustryText { get; set; }
    public string? Category { get; set; }
    public string? Street { get; set; }
    public string? PostalCode { get; set; }
    public string? City { get; set; }
    public string? Municipality { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? FacebookUrl { get; set; }
    public string? InstagramUrl { get; set; }
    public string? OpeningHours { get; set; }
    public bool? AdProtected { get; set; }
    public int? Employees { get; set; }
    public string? EmployeesInterval { get; set; }
}

public static class ContactNormalizer
{
    public static string? Phone(string? p)
    {
        if (string.IsNullOrWhiteSpace(p)) return null;
        var digits = new string(p.Where(c => char.IsDigit(c) || c == '+').ToArray());
        if (digits.StartsWith("+45")) digits = digits[3..];
        else if (digits.StartsWith("0045")) digits = digits[4..];
        digits = digits.Replace("+", "");
        if (digits.Length == 8) return $"{digits[..2]} {digits[2..4]} {digits[4..6]} {digits[6..]}";
        return p.Trim();
    }

    public static string? Url(string? u)
    {
        if (string.IsNullOrWhiteSpace(u)) return null;
        u = u.Trim().Split(';', ' ')[0];
        if (!u.StartsWith("http", StringComparison.OrdinalIgnoreCase)) u = "https://" + u.TrimStart('/');
        return Uri.TryCreate(u, UriKind.Absolute, out var uri) ? uri.ToString().TrimEnd('/') : null;
    }

    public static bool IsSocial(string? url)
    {
        if (string.IsNullOrEmpty(url)) return false;
        var u = url.ToLowerInvariant();
        return u.Contains("facebook.com") || u.Contains("fb.com") || u.Contains("instagram.com") || u.Contains("linkedin.com")
               || u.Contains("tiktok.com") || u.Contains("youtube.com") || u.Contains("twitter.com") || u.Contains("x.com/")
               || u.Contains("google.com/maps") || u.Contains("goo.gl") || u.Contains("g.page") || u.Contains("business.site")
               || u.Contains("krak.dk") || u.Contains("degulesider.dk") || u.Contains("trustpilot") || u.Contains("bookbutler") || u.Contains("planway");
    }

    /// <summary>Freemail domains – an e-mail on one of these does not imply a website.</summary>
    public static readonly HashSet<string> FreemailDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "gmail.com", "googlemail.com", "hotmail.com", "hotmail.dk", "live.dk", "live.com", "outlook.com", "outlook.dk", "msn.com",
        "yahoo.com", "yahoo.dk", "icloud.com", "me.com", "mac.com", "mail.dk", "jubii.dk", "ofir.dk", "sol.dk", "post.tele.dk",
        "youmail.dk", "protonmail.com", "proton.me", "aol.com", "gmx.com", "gmx.net", "webspeed.dk", "privat.dk", "stofanet.dk",
        "mail.tele.dk", "c.dk", "get2net.dk", "city.dk", "dbmail.dk", "tdcadsl.dk", "pc.dk", "email.dk", "image.dk", "hansenet.dk"
    };

    public static string? EmailDomain(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@')) return null;
        var d = email.Split('@')[1].Trim().ToLowerInvariant();
        return FreemailDomains.Contains(d) ? null : d;
    }
}
