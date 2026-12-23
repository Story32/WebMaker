using WebMaker.Api.Data;

namespace WebMaker.Api.Services.WebsiteCheck;

public enum MatchVerdict { Verified, Possible, Rejected }

public record MatchResult(int Score, MatchVerdict Verdict, bool StrongMatch, double NameCoverage, List<string> Signals, string? Conflict);

/// <summary>
/// Sammenligner en hjemmeside med virksomhedens stamdata (navn, adresse, telefon, CVR, e-mail, placering).
/// Et website godkendes kun med mindst ét entydigt match – navnelighed alene er aldrig nok.
/// </summary>
public static class MatchScorer
{
    public const double GeoStrongKm = 0.15;

    /// <param name="geoDistanceKm">Afstand mellem virksomhedens koordinater og adressen på siden, hvis den er slået op.</param>
    public static MatchResult Score(Business b, PageFacts page, string? host, double? geoDistanceKm, int verifiedScore = 60, int uncertainScore = 30)
    {
        var signals = new List<string>();
        var score = 0;
        var strong = false;
        string? conflict = null;

        // Navn (højst 30 point – kan aldrig alene nå op på "verificeret")
        var titleCoverage = NameNormalizer.Coverage(b.Name, page.Title);
        var coverage = Math.Max(titleCoverage, NameNormalizer.Coverage(b.Name, page.Title + " " + page.Text));
        if (coverage > 0)
        {
            var pts = (int)Math.Round(25 * coverage);
            score += pts;
            signals.Add($"+{pts} navn ({coverage:P0} af navnet fundet på siden)");
        }
        if (titleCoverage >= 0.5) { score += 5; signals.Add("+5 navnet står i sidens titel"); }

        // Domænenavn ligner virksomhedsnavnet
        if (host != null && UrlClassifier.Classify("https://" + host) is UrlKind.Official or UrlKind.HostedSite)
        {
            var label = NameNormalizer.Fold(host.Split('.')[0]).Replace(" ", "");
            var core = NameNormalizer.CompactCore(b.Name);
            if (core.Length >= 3 && label.Length >= 3
                && (label.Contains(core) || core.Contains(label) && label.Length >= 5 || NameNormalizer.TokenMatches(label, core)
                    || NameNormalizer.Levenshtein(NameNormalizer.Key(label), NameNormalizer.Key(core)) <= Math.Max(1, core.Length / 6)))
            {
                score += 10;
                signals.Add($"+10 domænet ({host}) ligner navnet");
            }
        }

        // CVR
        if (!string.IsNullOrEmpty(b.Cvr) && page.Cvrs.Count > 0)
        {
            if (page.Cvrs.Contains(b.Cvr)) { score += 45; strong = true; signals.Add($"+45 CVR {b.Cvr} står på siden"); }
            else conflict = $"siden viser et andet CVR-nummer ({string.Join(", ", page.Cvrs.Take(2))})";
        }

        // Telefon
        var phone = NameNormalizer.PhoneDigits(b.Phone);
        if (phone != null && page.Phones.Contains(phone)) { score += 35; strong = true; signals.Add($"+35 telefonnummer {b.Phone} står på siden"); }

        // E-mail
        if (!string.IsNullOrWhiteSpace(b.Email) && page.Emails.Contains(b.Email.Trim())) { score += 30; strong = true; signals.Add($"+30 e-mail {b.Email} står på siden"); }

        // Link til virksomhedens kendte Facebook-/Instagram-side
        foreach (var known in new[] { b.FacebookUrl, b.InstagramUrl }.Where(u => !string.IsNullOrWhiteSpace(u)))
        {
            var k = NormalizeSocial(known!);
            if (page.SocialLinks.Any(l => NormalizeSocial(l) == k)) { score += 25; strong = true; signals.Add("+25 siden linker til virksomhedens kendte sociale profil"); break; }
        }

        // Adresse
        var (street, number) = NameNormalizer.SplitStreet(b.Street);
        var foldedText = " " + NameNormalizer.Fold(page.Text) + " ";
        var streetOnPage = street.Length >= 4 && foldedText.Contains(" " + street + " ");
        if (streetOnPage)
        {
            var withNumber = number != null && (page.Addresses.Any(a => NameNormalizer.Fold(a.Street).EndsWith(street) && Norm(a.Number) == Norm(number))
                                                || foldedText.Contains($" {street} {NameNormalizer.Fold(number)} "));
            if (withNumber) { score += 30; strong = true; signals.Add($"+30 adressen {b.Street} står på siden"); }
            else { score += 12; signals.Add($"+12 vejnavnet ({b.Street}) står på siden"); }
        }
        if (!string.IsNullOrEmpty(b.PostalCode) && page.PostalCodes.Contains(b.PostalCode)) { score += 8; signals.Add($"+8 postnummer {b.PostalCode} står på siden"); }
        if (!string.IsNullOrEmpty(b.City) && foldedText.Contains(" " + NameNormalizer.Fold(b.City) + " ")) { score += 4; signals.Add($"+4 byen ({b.City}) står på siden"); }

        // Geografisk placering (adressen på siden slået op og sammenlignet med virksomhedens koordinater)
        if (geoDistanceKm is { } km)
        {
            if (km <= GeoStrongKm) { score += 30; strong = true; signals.Add($"+30 adressen på siden ligger {km * 1000:0} m fra virksomhedens placering"); }
            else if (km <= 1) { score += 10; signals.Add($"+10 adressen på siden ligger {km * 1000:0} m fra virksomhedens placering"); }
            else if (km > 25 && !strong) conflict ??= $"adressen på siden ligger {km:0} km fra virksomhedens placering";
        }

        // Andre adresser og intet entydigt match: sandsynligvis en anden virksomhed med samme navn
        if (!strong && conflict == null && page.Addresses.Count > 0 && !string.IsNullOrEmpty(b.PostalCode)
            && !page.PostalCodes.Contains(b.PostalCode) && !streetOnPage && geoDistanceKm is null or > 1)
            conflict = $"siden viser andre adresser ({string.Join("; ", page.Addresses.Take(2))})";

        if (conflict != null) { score -= 25; signals.Add($"-25 {conflict}"); }
        score = Math.Clamp(score, 0, 100);

        var strongIdentity = page.Cvrs.Contains(b.Cvr ?? "-") || (phone != null && page.Phones.Contains(phone));
        MatchVerdict verdict;
        if (conflict != null && !strong) verdict = MatchVerdict.Rejected;
        else if (strong && score >= verifiedScore && (coverage >= 0.5 || strongIdentity)) verdict = MatchVerdict.Verified;
        else if (score >= uncertainScore || coverage >= 0.75 && conflict == null) verdict = MatchVerdict.Possible;
        else verdict = MatchVerdict.Rejected;
        return new MatchResult(score, verdict, strong, Math.Round(coverage, 2), signals, conflict);
    }

    private static string Norm(string s) => s.Replace(" ", "").ToLowerInvariant();

    private static string NormalizeSocial(string url)
    {
        var u = url.Trim().ToLowerInvariant().Replace("http://", "https://").Replace("://m.", "://").Replace("://www.", "://");
        var q = u.IndexOfAny(new[] { '?', '#' });
        if (q >= 0) u = u[..q];
        return u.TrimEnd('/');
    }

    /// <summary>Afstand i km mellem to punkter (haversine).</summary>
    public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double r = 6371.0;
        double Rad(double d) => d * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * r * Math.Asin(Math.Sqrt(a));
    }
}
