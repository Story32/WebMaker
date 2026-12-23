using System.Diagnostics;
using Microsoft.Extensions.Options;
using WebMaker.Api.Data;
using WebMaker.Api.Services.Geocoding;
using WebMaker.Api.Services.Sources;

namespace WebMaker.Api.Services.WebsiteCheck;

// ---------- Dokumentation (gemmes som JSON i WebsiteCheckRun.EvidenceJson) ----------

public class WebsiteEvidence
{
    /// <summary>Anvendte datakilder, i rækkefølge.</summary>
    public List<string> Sources { get; set; } = new();
    /// <summary>"Done", "NotConfigured", "BudgetExhausted", "Failed" eller "NotNeeded".</summary>
    public string WebSearch { get; set; } = "NotNeeded";
    public string? WebSearchNote { get; set; }
    public List<DomainLog> Domains { get; set; } = new();
    public List<QueryLog> Searches { get; set; } = new();
    public List<CandidateLog> Candidates { get; set; } = new();
    public CvrLog? Cvr { get; set; }
    public List<string> SocialProfiles { get; set; } = new();
    public List<string> Notes { get; set; } = new();
}

public record DomainLog(string Domain, string Origin, string Dns, string? Detail);
/// <summary>Kun vores egen forespørgsel og antal – ikke søgemaskinens titler/uddrag.</summary>
public record QueryLog(string Query, string Status, int Results, int Evaluated, bool Cached, string? Error);
public record CvrLog(bool Accepted, string? Cvr, string? Name, string? IndustryCode, string? IndustryText, string? CompanyForm, double Similarity, string Reason);

public class CandidateLog
{
    public string Url { get; set; } = "";
    public string? FinalUrl { get; set; }
    public string Origin { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Http { get; set; } = "";
    public List<string> Redirects { get; set; } = new();
    public string? Parked { get; set; }
    public int Score { get; set; }
    public string Verdict { get; set; } = "";
    public List<string> Signals { get; set; } = new();
    public string? Conflict { get; set; }
}

public record WebsiteCheckResult(WebsiteStatus Status, string? Url, string Note)
{
    public int? Score { get; init; }
    public WebsiteEvidence Evidence { get; init; } = new();
    /// <summary>Godkendt CVR-match (branche, selskabsform …), der skal gemmes på virksomheden.</summary>
    public RawBusiness? CvrRecord { get; init; }
    public string? ExcludedReason { get; init; }
    public int DurationMs { get; init; }
}

/// <summary>Slår en adresse fra en hjemmeside op, så den kan sammenlignes med virksomhedens placering.</summary>
public interface IGeoLocator
{
    Task<(double Lat, double Lon)?> LocateAsync(PageAddress address, CancellationToken ct = default);
}

public class GeocoderLocator : IGeoLocator
{
    private readonly Geocoder _geocoder;
    public GeocoderLocator(Geocoder geocoder) => _geocoder = geocoder;

    public async Task<(double Lat, double Lon)?> LocateAsync(PageAddress a, CancellationToken ct = default)
    {
        var r = await _geocoder.LookupAsync($"{a.Street} {a.Number}", a.PostalCode, a.City, ct);
        return r == null || r.Precision == "Postnummer" ? null : (r.Latitude, r.Longitude);
    }
}

/// <summary>
/// Afgør om en virksomhed har en hjemmeside – med dokumentation for hvert skridt:
/// 0) CVR-match (faktisk branche) og frasortering, 1) kendt hjemmeside, 2) e-mail-domæne,
/// 3) gættede domæner (DNS via DoH), 4) websøgning (Brave), 5) verifikation mod stamdata med matchscore.
/// Netværksfejl og manglende websøgning giver aldrig "Ingen hjemmeside fundet".
/// </summary>
public class WebsiteChecker
{
    private readonly IDnsResolver _dns;
    private readonly IPageFetcher _pages;
    private readonly IWebSearchClient _search;
    private readonly IGeoLocator? _geo;
    private readonly CvrMatcher? _cvr;
    private readonly LeadExclusion _exclusion;
    private readonly VerificationOptions _opt;
    private readonly ILogger<WebsiteChecker>? _log;

    public WebsiteChecker(IDnsResolver dns, IPageFetcher pages, IWebSearchClient search, IGeoLocator? geo, CvrMatcher? cvr,
        LeadExclusion exclusion, IOptions<WebMakerOptions> opt, ILogger<WebsiteChecker>? log = null)
    {
        _dns = dns;
        _pages = pages;
        _search = search;
        _geo = geo;
        _cvr = cvr;
        _exclusion = exclusion;
        _opt = opt.Value.Verification;
        _log = log;
    }

    public bool WebSearchConfigured => _search.IsConfigured;

    /// <summary>Bagudkompatibel: domænegæt ud fra navnet.</summary>
    public static IEnumerable<string> GuessDomains(string name) => NameNormalizer.DomainGuesses(name);

    private sealed class Candidate
    {
        public required string Url { get; init; }
        public required string Host { get; init; }
        public required UrlKind Kind { get; init; }
        public required FetchedPage Page { get; init; }
        public PageFacts? Facts { get; init; }
        public MatchResult? Match { get; set; }
        public required CandidateLog Log { get; init; }
        public bool Usable => Page.Ok && Facts?.ParkedReason == null && Kind is UrlKind.Official or UrlKind.HostedSite;
    }

    private sealed class Run
    {
        public required Business Subject { get; init; }
        public WebsiteEvidence Ev { get; } = new();
        public List<Candidate> Candidates { get; } = new();
        public HashSet<string> SeenHosts { get; } = new(StringComparer.OrdinalIgnoreCase);
        public int DnsOk, DnsFailed, GeoLookups, PagesEvaluated, SearchesDone, SearchesFailed, SearchesPlanned, IndependentSearchesDone;
        public string? SearchError;
    }

    public async Task<WebsiteCheckResult> CheckAsync(Business b, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        RawBusiness? cvrRecord = null;
        var runEv = new WebsiteEvidence();

        // Allerede frasorteret på de kendte data: spar CVR-opslag og netværkskald
        var known = b.ManualInclude ? null : _exclusion.Evaluate(b.Name, b.IndustryCode, b.IndustryText, b.CompanyForm);
        if (known != null)
        {
            runEv.Notes.Add($"Frasorteret: {known}. Hjemmesiden er ikke tjekket.");
            return new WebsiteCheckResult(WebsiteStatus.NotChecked, null, $"Frasorteret ({known}) – ikke tjekket")
            { Evidence = runEv, ExcludedReason = known, DurationMs = (int)sw.ElapsedMilliseconds };
        }

        // 0) CVR: faktisk branche og selskabsform
        if (_opt.CvrMatch && _cvr != null && (string.IsNullOrEmpty(b.Cvr) || string.IsNullOrEmpty(b.IndustryCode)))
        {
            runEv.Sources.Add("CVR (cvrapi.dk)");
            var m = await _cvr.MatchAsync(b, ct);
            if (m != null)
            {
                runEv.Cvr = new CvrLog(m.Accepted, m.Record?.Cvr, m.Record?.Name, m.Record?.IndustryCode, m.Record?.IndustryText, m.Record?.CompanyForm, m.Similarity, m.Reason);
                if (m.Accepted) cvrRecord = m.Record;
            }
        }

        var excluded = b.ManualInclude ? null : _exclusion.Evaluate(b.Name, cvrRecord?.IndustryCode ?? b.IndustryCode,
            cvrRecord?.IndustryText ?? b.IndustryText, cvrRecord?.CompanyForm ?? b.CompanyForm);
        if (excluded != null)
        {
            runEv.Notes.Add($"Frasorteret: {excluded}. Hjemmesiden er ikke tjekket.");
            return new WebsiteCheckResult(WebsiteStatus.NotChecked, null, $"Frasorteret ({excluded}) – ikke tjekket")
            { Evidence = runEv, CvrRecord = cvrRecord, ExcludedReason = excluded, DurationMs = (int)sw.ElapsedMilliseconds };
        }

        var run = new Run { Subject = Subject(b, cvrRecord) };
        run.Ev.Sources.AddRange(runEv.Sources);
        run.Ev.Cvr = runEv.Cvr;
        foreach (var s in new[] { b.FacebookUrl, b.InstagramUrl, b.Website }.Where(u => !string.IsNullOrWhiteSpace(u)))
            if (UrlClassifier.Classify(s!) is UrlKind.Social or UrlKind.Platform && !run.Ev.SocialProfiles.Contains(s!)) run.Ev.SocialProfiles.Add(s!);

        var result = await DecideAsync(b, run, ct);
        return result with { Evidence = run.Ev, CvrRecord = cvrRecord, DurationMs = (int)sw.ElapsedMilliseconds };
    }

    private async Task<WebsiteCheckResult> DecideAsync(Business b, Run run, CancellationToken ct)
    {
        Candidate? known = null;

        // 1) Kendt hjemmeside fra datakilden
        if (!string.IsNullOrWhiteSpace(b.Website) && UrlClassifier.Classify(b.Website) is UrlKind.Official or UrlKind.HostedSite)
        {
            run.Ev.Sources.Add("Kendt hjemmeside fra datakilden");
            var url = b.Website.Contains("://") ? b.Website : "https://" + b.Website;
            known = await EvaluateAsync(run, url, "Kendt hjemmeside", ct);
            if (known.Usable && known.Match!.Conflict == null)
            {
                known.Log.Verdict = "Verificeret (virksomhedens egen hjemmeside svarer)";
                return Found(known, $"Den kendte hjemmeside svarer ({known.Log.Http})");
            }
            if (known.Usable)
            {
                known.Log.Verdict = "Usikker (svarer, men passer ikke med stamdata)";
                return Uncertain(known, $"Den kendte hjemmeside svarer, men {known.Match!.Conflict} – domænet kan være overtaget af en anden");
            }
            if (known.Page.Error == FetchError.DnsFailed) run.DnsFailed++;
            // Domænet viderestiller til en social profil/platform: ikke "virker ikke", men "kun sociale medier"
            if (known.Page.Ok && known.Kind is UrlKind.Social or UrlKind.Platform) known = null;
        }

        // 2) Virksomhedens e-mail-domæne
        var emailDomain = ContactNormalizer.EmailDomain(b.Email);
        if (emailDomain != null && run.SeenHosts.Add(emailDomain))
        {
            run.Ev.Sources.Add("E-mail-domæne");
            var dns = await ResolveAsync(run, emailDomain, "E-mail-domæne", ct);
            if (dns.Outcome == DnsOutcome.Exists)
            {
                var c = await EvaluateAsync(run, "https://" + emailDomain, "E-mail-domæne", ct);
                if (c.Usable && c.Match!.Conflict == null)
                {
                    c.Log.Verdict = "Verificeret (virksomhedens e-mail-domæne)";
                    return Found(c, $"Virksomhedens e-mail-domæne {emailDomain} har en hjemmeside");
                }
            }
        }

        // 3) Gættede domæner – DNS via DoH, så udbyderens DNS ikke giver falske fund
        var guesses = NameNormalizer.DomainGuesses(b.Name, _opt.MaxGuessedDomains).Where(d => !run.SeenHosts.Contains(d)).ToList();
        if (guesses.Count > 0) run.Ev.Sources.Add("Gættede domæner (DNS via DNS-over-HTTPS)");
        foreach (var domain in guesses)
        {
            run.SeenHosts.Add(domain);
            var dns = await ResolveAsync(run, domain, "Gættet ud fra navnet", ct);
            if (dns.Outcome != DnsOutcome.Exists || run.PagesEvaluated >= _opt.MaxCandidatePages) continue;
            await EvaluateAsync(run, "https://" + domain, "Gættet domæne", ct);
        }
        if (BestVerified(run) is { } g) return Found(g, $"Fundet og verificeret på {g.Host}");

        // 4) Websøgning
        await SearchAsync(b, run, ct);
        if (BestVerified(run) is { } s) return Found(s, $"Fundet via websøgning og verificeret på {s.Host}");

        // 5) Konklusion – fejl og manglende søgning giver aldrig "Ingen hjemmeside fundet"
        if (known != null)
            return Final(WebsiteStatus.BrokenWebsite, b.Website, known.Match?.Score,
                $"Den kendte hjemmeside virker ikke: {known.Log.Parked ?? known.Log.Http}");

        var possible = run.Candidates.Where(c => c.Match?.Verdict == MatchVerdict.Possible)
            .OrderBy(c => UrlClassifier.Priority(c.Kind)).ThenByDescending(c => c.Match!.Score).FirstOrDefault();
        if (possible != null)
            return Uncertain(possible, $"Muligt website {possible.Host} (score {possible.Match!.Score}), men intet entydigt match på CVR, telefon, adresse eller placering");

        if (run.SearchesDone == 0 && run.SearchesFailed > 0)
            return Final(WebsiteStatus.CheckFailed, null, null, $"Websøgningen fejlede ({run.SearchError}) – kan ikke konkludere");
        if (run.DnsFailed > 0 && run.DnsOk == 0 && run.SearchesDone == 0)
            return Final(WebsiteStatus.CheckFailed, null, null, "DNS-opslagene fejlede (netværk/DoH) – kan ikke konkludere");

        if (run.SearchesDone == 0 && _opt.RequireWebSearchForNoWebsite)
        {
            var why = run.Ev.WebSearch == "BudgetExhausted" ? "søgebudgettet er brugt" : "BRAVE_SEARCH_API_KEY er ikke sat";
            var social = run.Ev.SocialProfiles.Count > 0 ? " Kun sociale profiler kendt." : "";
            return Final(WebsiteStatus.Uncertain, null, null,
                $"Websøgning ikke udført ({why}). {Summary(run)} – kan ikke udelukke en hjemmeside.{social}");
        }

        // 6) Kun fuld sikkerhed giver "Ingen hjemmeside" – den mindste tvivl giver "Usikker"
        if (_opt.StrictNoWebsite && StrictDoubt(run) is { } doubt)
            return Final(WebsiteStatus.Uncertain, null, null, $"{doubt}. {Summary(run)} – ikke sikkert nok til at sige, at der ingen hjemmeside er.");

        if (run.Ev.SocialProfiles.Count > 0)
            return Final(WebsiteStatus.SocialOnly, null, null, $"Kun profiler på sociale medier/platforme ({string.Join(", ", run.Ev.SocialProfiles.Select(p => UrlClassifier.Host(p)).Distinct().Take(3))}). {Summary(run)}");

        return Final(WebsiteStatus.NoWebsiteFound, null, null, $"Ingen hjemmeside fundet. {Summary(run)}");
    }

    private static string Summary(Run run)
    {
        var parts = new List<string> { $"{run.Ev.Domains.Count} domæner slået op" };
        if (run.SearchesDone > 0) parts.Add($"{run.SearchesDone} websøgninger");
        parts.Add($"{run.PagesEvaluated} sider vurderet");
        var rejected = run.Candidates.Count(c => c.Match?.Verdict == MatchVerdict.Rejected && c.Page.Ok);
        if (rejected > 0) parts.Add($"{rejected} afvist som anden virksomhed/irrelevant");
        return string.Join(", ", parts);
    }

    private static Candidate? BestVerified(Run run) => run.Candidates
        .Where(c => c.Usable && c.Match?.Verdict == MatchVerdict.Verified)
        .OrderBy(c => UrlClassifier.Priority(c.Kind)).ThenByDescending(c => c.Match!.Score).FirstOrDefault();

    private static WebsiteCheckResult Found(Candidate c, string why)
    {
        var url = c.Page.FinalUrl ?? c.Url;
        var hosted = c.Kind == UrlKind.HostedSite ? " (på et platform-domæne)" : "";
        return Final(WebsiteStatus.WebsiteFound, url, c.Match?.Score, $"{why}{hosted}. Match: {Signals(c)}");
    }

    private static WebsiteCheckResult Uncertain(Candidate c, string why)
        => Final(WebsiteStatus.Uncertain, c.Page.FinalUrl ?? c.Url, c.Match?.Score, $"{why}. Match: {Signals(c)}");

    private static string Signals(Candidate c)
        => c.Match == null ? "–" : string.Join(", ", c.Match.Signals.Take(5).Select(s => s.Split(' ', 2)[1]));

    private static WebsiteCheckResult Final(WebsiteStatus status, string? url, int? score, string note)
        => new(status, url, note.Length > 1000 ? note[..1000] : note) { Score = score };

    private static Business Subject(Business b, RawBusiness? cvr) => new()
    {
        Name = b.Name, Cvr = b.Cvr ?? cvr?.Cvr, Phone = b.Phone, Email = b.Email, Street = b.Street, PostalCode = b.PostalCode, City = b.City,
        FacebookUrl = b.FacebookUrl, InstagramUrl = b.InstagramUrl, Latitude = b.Latitude, Longitude = b.Longitude,
    };

    private async Task<DnsResult> ResolveAsync(Run run, string domain, string origin, CancellationToken ct)
    {
        var r = await _dns.ResolveAsync(domain, ct);
        run.Ev.Domains.Add(new DomainLog(domain, origin, DohResolver.Label(r.Outcome), r.Detail));
        if (r.IsFailure) run.DnsFailed++; else run.DnsOk++;
        return r;
    }

    /// <summary>Henter en side (https, ellers http), analyserer den og beregner matchscore – evt. med opslag af adressen på siden.</summary>
    private async Task<Candidate> EvaluateAsync(Run run, string url, string origin, CancellationToken ct)
    {
        run.PagesEvaluated++;
        var page = await _pages.FetchAsync(url, ct);
        if (!page.Ok && page.Error is FetchError.Tls or FetchError.ConnectFailed or FetchError.Timeout && url.StartsWith("https://"))
        {
            var http = await _pages.FetchAsync("http://" + url["https://".Length..], ct);
            if (http.Ok || http.Error == FetchError.HttpError) page = http;
        }
        if (page.Error == FetchError.DnsNotFound && origin == "Kendt hjemmeside")
            run.Ev.Domains.Add(new DomainLog(UrlClassifier.Host(url) ?? url, origin, DohResolver.Label(DnsOutcome.NxDomain), null));

        var finalUrl = page.FinalUrl ?? url;
        var host = UrlClassifier.Host(finalUrl) ?? UrlClassifier.Host(url) ?? url;
        var kind = UrlClassifier.Classify(finalUrl);
        run.SeenHosts.Add(host);
        var facts = page.Ok ? PageAnalyzer.Analyze(page.Html, host) : null;

        var log = new CandidateLog
        {
            Url = url, FinalUrl = finalUrl != url ? finalUrl : null, Origin = origin, Kind = UrlClassifier.Label(kind),
            Http = page.Describe() + (url.StartsWith("https://") && finalUrl.StartsWith("http://") ? " (kun http)" : ""),
            Redirects = page.Redirects.ToList(), Parked = facts?.ParkedReason,
        };
        var c = new Candidate { Url = url, Host = host, Kind = kind, Page = page, Facts = facts, Log = log };
        run.Candidates.Add(c);
        run.Ev.Candidates.Add(log);

        if (kind is UrlKind.Social or UrlKind.Platform && page.Ok)
        {
            // Domænet viderestiller til fx Facebook: virksomheden har reelt kun en social profil
            if (!run.Ev.SocialProfiles.Contains(finalUrl)) run.Ev.SocialProfiles.Add(finalUrl);
            log.Verdict = $"Viderestiller til {UrlClassifier.Label(kind).ToLowerInvariant()}";
            return c;
        }
        if (facts == null) { log.Verdict = "Utilgængelig"; return c; }
        if (facts.ParkedReason != null) { log.Verdict = "Parkeret/ikke i brug"; return c; }

        c.Match = MatchScorer.Score(run.Subject, facts, host, null, _opt.VerifiedScore, _opt.UncertainScore);

        // Geografisk kontrol: slå adressen på siden op og sammenlign med virksomhedens placering
        if (c.Match.Verdict != MatchVerdict.Verified && _geo != null && run.Subject.Latitude is { } lat && run.Subject.Longitude is { } lon
            && facts.Addresses.Count > 0 && run.GeoLookups < 2 && (c.Match.NameCoverage >= 0.5 || c.Match.Score >= _opt.UncertainScore))
        {
            run.GeoLookups++;
            var addr = facts.Addresses.FirstOrDefault(a => a.PostalCode == run.Subject.PostalCode) ?? facts.Addresses[0];
            try
            {
                if (await _geo.LocateAsync(addr, ct) is { } p)
                {
                    var km = MatchScorer.DistanceKm(lat, lon, p.Lat, p.Lon);
                    c.Match = MatchScorer.Score(run.Subject, facts, host, km, _opt.VerifiedScore, _opt.UncertainScore);
                    run.Ev.Notes.Add($"Adressen \"{addr}\" fra {host} ligger {(km < 1 ? $"{km * 1000:0} m" : $"{km:0.#} km")} fra virksomhedens placering");
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { _log?.LogDebug(ex, "Geo-opslag fejlede"); }
        }

        log.Score = c.Match.Score;
        log.Signals = c.Match.Signals;
        log.Conflict = c.Match.Conflict;
        log.Verdict = c.Match.Verdict switch
        {
            MatchVerdict.Verified => "Verificeret",
            MatchVerdict.Possible => "Muligt match (ikke entydigt)",
            _ => c.Match.Conflict != null ? "Afvist – anden virksomhed" : "Afvist – passer ikke"
        };
        return c;
    }

    /// <summary>Hvorfor et "ingen hjemmeside"-svar ikke er helt sikkert. Null = sikkert.</summary>
    private string? StrictDoubt(Run run)
    {
        if (run.SearchesFailed > 0 || run.SearchesDone < run.SearchesPlanned)
            return $"Kun {run.SearchesDone} af {run.SearchesPlanned} websøgninger blev gennemført";
        if (run.IndependentSearchesDone < _opt.MinSearchesForNoWebsite)
            return $"Kun {run.IndependentSearchesDone} websøgning mulig – telefonnummer eller adresse mangler til en ekstra, uafhængig søgning";
        if (run.DnsFailed > 0)
            return $"{run.DnsFailed} DNS-opslag fejlede";
        if (_opt.RequireCvrForNoWebsite && run.Subject.Cvr == null)
            return "Ikke fundet i CVR – kan ikke bekræfte, at virksomheden findes og er aktiv";
        return null;
    }

    /// <summary>
    /// Søgninger: navn + by, telefonnummer og navn + adresse er uafhængige (finder siden ad hver sin vej).
    /// Stavevarianter af navnet er ekstra, men tæller ikke som uafhængige.
    /// </summary>
    private List<(string Query, bool Independent)> BuildQueries(Business b)
    {
        var variants = NameNormalizer.SearchVariants(b.Name);
        var name = variants.FirstOrDefault() ?? b.Name;
        var place = b.City ?? b.Municipality ?? "";
        var queries = new List<(string, bool)> { ($"{name} {place}".Trim(), true) };
        if (NameNormalizer.PhoneDigits(b.Phone) is { } p) queries.Add(($"\"{p[..2]} {p[2..4]} {p[4..6]} {p[6..]}\"", true));
        if (!string.IsNullOrWhiteSpace(b.Street)) queries.Add(($"{name} {b.Street.Split(',')[0]} {b.PostalCode}".Trim(), true));
        foreach (var v in variants.Skip(1)) queries.Add(($"{v} {place}".Trim(), false));
        return queries.DistinctBy(q => q.Item1, StringComparer.OrdinalIgnoreCase).Take(Math.Max(0, _opt.Brave.MaxQueriesPerCheck)).ToList();
    }

    private async Task SearchAsync(Business b, Run run, CancellationToken ct)
    {
        if (!_search.IsConfigured)
        {
            run.Ev.WebSearch = "NotConfigured";
            run.Ev.WebSearchNote = $"Websøgning ikke udført: miljøvariablen {BraveSearchClient.ApiKeyVariable} er ikke sat";
            return;
        }
        run.Ev.Sources.Add("Websøgning (Brave Search API)");
        var queries = BuildQueries(b);
        run.SearchesPlanned = queries.Count;
        foreach (var (q, independent) in queries)
        {
            var outcome = await _search.SearchAsync(q, ct);
            if (outcome.Status == SearchStatus.NotConfigured) { run.Ev.WebSearch = "NotConfigured"; break; }
            if (outcome.Status == SearchStatus.BudgetExhausted)
            {
                run.Ev.Searches.Add(new QueryLog(q, "Ikke udført", 0, 0, false, outcome.Error));
                if (run.SearchesDone == 0) { run.Ev.WebSearch = "BudgetExhausted"; run.Ev.WebSearchNote = outcome.Error; }
                break;
            }
            if (outcome.Status == SearchStatus.Failed)
            {
                run.SearchesFailed++;
                run.SearchError = outcome.Error;
                run.Ev.Searches.Add(new QueryLog(q, "Fejl", 0, 0, false, outcome.Error));
                continue;
            }

            run.SearchesDone++;
            if (independent) run.IndependentSearchesDone++;
            var evaluated = 0;
            var ordered = outcome.Hits.Select((h, i) => (Hit: h, Index: i, Kind: UrlClassifier.Classify(h.Url)))
                .OrderBy(x => UrlClassifier.Priority(x.Kind)).ThenBy(x => x.Index).ToList();
            foreach (var (hit, _, kind) in ordered)
            {
                if (kind is UrlKind.Social or UrlKind.Platform)
                {
                    // Profil på socialt medie/platform: medtag kun, hvis navnet passer (titel/uddrag bruges kun her og gemmes ikke)
                    if (NameNormalizer.Coverage(b.Name, hit.Title + " " + hit.Url) >= 0.75 && !run.Ev.SocialProfiles.Contains(hit.Url))
                        run.Ev.SocialProfiles.Add(hit.Url);
                    continue;
                }
                if (kind == UrlKind.Directory) continue;
                var host = UrlClassifier.Host(hit.Url);
                if (host == null || !run.SeenHosts.Add(host)) continue;
                if (evaluated >= 3 || run.PagesEvaluated >= _opt.MaxCandidatePages + 2) break;
                evaluated++;
                // Forsiden giver typisk kontaktoplysninger; resultatets egen side (fx /kontakt) vurderes hvis forsiden ikke er nok
                var root = new Uri(hit.Url).GetLeftPart(UriPartial.Authority);
                var c = await EvaluateAsync(run, root, "Websøgning", ct);
                if (c.Match?.Verdict != MatchVerdict.Verified && c.Page.Ok && !string.Equals(root.TrimEnd('/'), hit.Url.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
                    await EvaluateAsync(run, hit.Url, "Websøgning (resultatets side)", ct);
            }
            run.Ev.Searches.Add(new QueryLog(q, "OK", outcome.Hits.Count, evaluated, outcome.FromCache, null));
            if (BestVerified(run) != null) break;
        }
        if (run.SearchesDone > 0)
        {
            run.Ev.WebSearch = "Done";
            if (run.SearchesFailed > 0) run.Ev.WebSearchNote = $"{run.SearchesFailed} søgning(er) fejlede: {run.SearchError}";
        }
        else if (run.SearchesFailed > 0) { run.Ev.WebSearch = "Failed"; run.Ev.WebSearchNote = run.SearchError; }
    }
}
