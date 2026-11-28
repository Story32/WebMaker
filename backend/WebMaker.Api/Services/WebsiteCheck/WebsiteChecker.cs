using System.Net;
using System.Text.RegularExpressions;
using WebMaker.Api.Data;
using WebMaker.Api.Services.Categories;
using WebMaker.Api.Services.Sources;

namespace WebMaker.Api.Services.WebsiteCheck;

public record WebsiteCheckResult(WebsiteStatus Status, string? Url, string Note);

/// <summary>
/// Afgør om en virksomhed reelt har en hjemmeside:
/// 1) Tjekker kendt URL (svarer den? er domænet parkeret/til salg?)
/// 2) Tjekker domænet fra virksomhedens e-mail (fx kontakt@frisorcarl.dk)
/// 3) Gætter på domæner ud fra navnet (frisorcarl.dk, frisor-carl.dk …) og ser om siden nævner virksomheden
/// </summary>
public class WebsiteChecker
{
    private readonly HttpClient _http;
    private readonly ILogger<WebsiteChecker> _log;

    private static readonly string[] ParkedMarkers =
    {
        "domain is for sale", "this domain is for sale", "buy this domain", "domænet er til salg", "dette domæne er til salg",
        "domain parking", "parked domain", "parkeret", "is parked free", "sedoparking", "under construction", "under opbygning",
        "coming soon", "kommer snart", "website coming soon", "default web site page", "welcome to nginx", "apache2 default page",
        "dette domæne er registreret", "this domain has been registered", "domænet er registreret hos", "website is under construction"
    };

    public WebsiteChecker(HttpClient http, ILogger<WebsiteChecker> log)
    {
        _http = http;
        _log = log;
        _http.Timeout = TimeSpan.FromSeconds(8);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; WebMakerCheck/1.0)");
    }

    public async Task<WebsiteCheckResult> CheckAsync(Business b, CancellationToken ct = default)
    {
        var hasSocial = !string.IsNullOrEmpty(b.FacebookUrl) || !string.IsNullOrEmpty(b.InstagramUrl);

        // 1) Kendt hjemmeside
        if (!string.IsNullOrWhiteSpace(b.Website) && !ContactNormalizer.IsSocial(b.Website))
        {
            var r = await ProbeAsync(b.Website, b.Name, ct);
            if (r.Ok && !r.Parked) return new(WebsiteStatus.HasWebsite, r.FinalUrl ?? b.Website, "Hjemmesiden svarer");
            if (r.Ok && r.Parked) return new(WebsiteStatus.BrokenWebsite, b.Website, "Domænet er parkeret/under opbygning");
            return new(WebsiteStatus.BrokenWebsite, b.Website, $"Hjemmesiden svarer ikke ({r.Error})");
        }
        if (!string.IsNullOrWhiteSpace(b.Website) && ContactNormalizer.IsSocial(b.Website)) hasSocial = true;

        // 2) E-mail-domæne
        var emailDomain = ContactNormalizer.EmailDomain(b.Email);
        if (emailDomain != null)
        {
            var r = await ProbeAsync("https://" + emailDomain, b.Name, ct);
            if (r.Ok && !r.Parked) return new(WebsiteStatus.HasWebsite, r.FinalUrl ?? "https://" + emailDomain, $"Fundet via e-mail-domænet {emailDomain}");
        }

        // 3) Gæt domæner
        foreach (var domain in GuessDomains(b.Name).Take(5))
        {
            if (!await ResolvesAsync(domain, ct)) continue;
            var r = await ProbeAsync("https://" + domain, b.Name, ct);
            if (!r.Ok) r = await ProbeAsync("http://" + domain, b.Name, ct);
            if (r.Ok && !r.Parked && r.MentionsName)
                return new(WebsiteStatus.PossibleWebsite, r.FinalUrl ?? "https://" + domain, $"Muligvis hjemmeside på {domain} – tjek manuelt");
        }

        return hasSocial
            ? new(WebsiteStatus.SocialOnly, null, "Kun sociale medier fundet")
            : new(WebsiteStatus.None, null, "Ingen hjemmeside fundet");
    }

    private record Probe(bool Ok, bool Parked, bool MentionsName, string? FinalUrl, string? Error);

    private async Task<Probe> ProbeAsync(string url, string name, CancellationToken ct)
    {
        try
        {
            using var res = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if ((int)res.StatusCode >= 400) return new(false, false, false, null, $"HTTP {(int)res.StatusCode}");
            var html = await ReadLimitedAsync(res, 200_000, ct);
            var lower = html.ToLowerInvariant();
            var text = Regex.Replace(lower, "<[^>]+>", " ");
            var parked = ParkedMarkers.Any(m => lower.Contains(m)) && text.Length < 6000;
            var tooSmall = Regex.Replace(text, @"\s+", " ").Trim().Length < 150;
            return new(true, parked || tooSmall, MentionsName(lower, name), res.RequestMessage?.RequestUri?.ToString(), null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return new(false, false, false, null, ex.GetType().Name);
        }
    }

    private static async Task<string> ReadLimitedAsync(HttpResponseMessage res, int max, CancellationToken ct)
    {
        await using var s = await res.Content.ReadAsStreamAsync(ct);
        var buf = new byte[max];
        var total = 0;
        int n;
        while (total < max && (n = await s.ReadAsync(buf.AsMemory(total, max - total), ct)) > 0) total += n;
        return System.Text.Encoding.UTF8.GetString(buf, 0, total);
    }

    private static async Task<bool> ResolvesAsync(string host, CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3));
            var addrs = await Dns.GetHostAddressesAsync(host, cts.Token);
            return addrs.Length > 0;
        }
        catch { return false; }
    }

    public static bool MentionsName(string htmlLower, string name)
    {
        var tokens = SignificantTokens(name);
        if (tokens.Count == 0) return false;
        var hits = tokens.Count(t => htmlLower.Contains(t));
        return hits >= Math.Min(2, tokens.Count);
    }

    private static readonly HashSet<string> StopWords = new() { "aps", "a/s", "ivs", "i/s", "v", "og", "the", "af", "i", "ved", "&", "holding", "service", "danmark", "dk" };

    public static List<string> SignificantTokens(string name)
        => CategoryCatalog.Normalize(name).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length >= 3 && !StopWords.Contains(t)).Distinct().ToList();

    /// <summary>"Frisør Carl ApS" -> frisoercarl.dk, frisorcarl.dk, frisoer-carl.dk, frisor-carl.dk, …</summary>
    public static IEnumerable<string> GuessDomains(string name)
    {
        var display = CategoryCatalog.DisplayName(name);
        var baseVariants = new List<string>();
        var aa = display.ToLowerInvariant().Replace("æ", "ae").Replace("ø", "oe").Replace("å", "aa");
        var simple = display.ToLowerInvariant().Replace("æ", "ae").Replace("ø", "o").Replace("å", "a");
        foreach (var v in new[] { aa, simple })
        {
            var words = Regex.Replace(v, "[^a-z0-9 ]", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(w => !StopWords.Contains(w)).ToArray();
            if (words.Length == 0) continue;
            baseVariants.Add(string.Concat(words));
            if (words.Length > 1) baseVariants.Add(string.Join('-', words));
        }
        return baseVariants.Where(b => b.Length is >= 3 and <= 63).Distinct().Select(b => b + ".dk");
    }
}
