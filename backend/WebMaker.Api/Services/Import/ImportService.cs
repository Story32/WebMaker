using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using WebMaker.Api.Data;
using WebMaker.Api.Services.Geocoding;
using WebMaker.Api.Services.Regions;
using WebMaker.Api.Services.Sources;
using WebMaker.Api.Services.WebsiteCheck;

namespace WebMaker.Api.Services.Import;

public class ImportRequest
{
    /// <summary>"cvr" | "osm" | "check" | "financials" | "geocode" | "enrich"</summary>
    public string Source { get; set; } = "osm";
    public CvrSearchRequest? Cvr { get; set; }
    public OsmSearchRequest? Osm { get; set; }
    public bool CheckWebsites { get; set; } = true;
    public bool FetchFinancials { get; set; } = false;
    /// <summary>For "check"/"financials": max antal virksomheder der behandles.</summary>
    public int Limit { get; set; } = 200;
    public List<int>? BusinessIds { get; set; }
    /// <summary>Kører i baggrundskøen (ingen venter på det). For "osm": flere forsøg med længere tidsgrænse.</summary>
    public bool Background { get; set; }
}

/// <summary>
/// To køer: søgninger, som brugeren venter på, og baggrundsarbejde (hjemmesidetjek, adresser, placering).
/// Så et langt hjemmesidetjek aldrig får en ny søgning til at vente.
/// </summary>
public class ImportQueue
{
    private readonly Channel<int> _fast = Channel.CreateUnbounded<int>();
    private readonly Channel<int> _background = Channel.CreateUnbounded<int>();

    public ValueTask EnqueueAsync(int jobId, bool background = false) =>
        (background ? _background : _fast).Writer.WriteAsync(jobId);
    public IAsyncEnumerable<int> ReadAllAsync(CancellationToken ct) => _fast.Reader.ReadAllAsync(ct);
    public IAsyncEnumerable<int> ReadBackgroundAsync(CancellationToken ct) => _background.Reader.ReadAllAsync(ct);

    /// <summary>Hvilken kø et job hører til.</summary>
    public static bool IsBackground(string source, ImportRequest? req) =>
        source is "check" or "financials" or "geocode" or "enrich" || req?.Background == true;

    /// <summary>Sætter et baggrundsjob i kø, der tjekker hjemmesider og finder adresse og placering for nye virksomheder.</summary>
    public async Task EnqueueEnrichAsync(AppDbContext db, List<int> businessIds, bool fetchFinancials = false, CancellationToken ct = default)
    {
        if (businessIds.Count == 0) return;
        var job = new ImportJob
        {
            Source = "enrich",
            Status = "Queued",
            Query = JsonSerializer.Serialize(new ImportRequest { Source = "enrich", BusinessIds = businessIds, Limit = businessIds.Count, Background = true, FetchFinancials = fetchFinancials }, ImportWorker.Json)
        };
        db.ImportJobs.Add(job);
        await db.SaveChangesAsync(ct);
        await EnqueueAsync(job.Id, background: true);
    }

    /// <summary>Prøver en OSM-søgning igen i baggrunden med længere tidsgrænse.</summary>
    public async Task EnqueueOsmRetryAsync(AppDbContext db, ImportRequest req, CancellationToken ct = default)
    {
        var retry = JsonSerializer.Deserialize<ImportRequest>(JsonSerializer.Serialize(req, ImportWorker.Json), ImportWorker.Json)!;
        retry.Background = true;
        var job = new ImportJob { Source = "osm", Status = "Queued", Query = JsonSerializer.Serialize(retry, ImportWorker.Json) };
        db.ImportJobs.Add(job);
        await db.SaveChangesAsync(ct);
        await EnqueueAsync(job.Id, background: true);
    }

    /// <summary>Sætter et job i kø, der finder placering (koordinater) for de angivne virksomheder.</summary>
    public async Task EnqueueGeocodeAsync(AppDbContext db, List<int> businessIds)
    {
        if (businessIds.Count == 0) return;
        var job = new ImportJob
        {
            Source = "geocode",
            Status = "Queued",
            Query = JsonSerializer.Serialize(new ImportRequest { Source = "geocode", BusinessIds = businessIds, Limit = businessIds.Count }, ImportWorker.Json)
        };
        db.ImportJobs.Add(job);
        await db.SaveChangesAsync();
        await EnqueueAsync(job.Id, background: true);
    }
}

/// <summary>Kører import-, hjemmesidetjek- og regnskabsjobs i baggrunden, så UI'et ikke venter.</summary>
public class ImportWorker : BackgroundService
{
    private readonly ImportQueue _queue;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ImportWorker> _log;
    private readonly ImportProgress _progress;
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public ImportWorker(ImportQueue queue, IServiceScopeFactory scopes, ILogger<ImportWorker> log, ImportProgress progress)
    {
        _progress = progress;
        _queue = queue;
        _scopes = scopes;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Genoptag jobs der stod i kø ved genstart
        try
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var pending = await db.ImportJobs.Where(j => j.Status == "Queued" || j.Status == "Running").Select(j => new { j.Id, j.Source, j.Query }).ToListAsync(stoppingToken);
            foreach (var j in pending)
            {
                ImportRequest? r = null;
                try { r = JsonSerializer.Deserialize<ImportRequest>(j.Query, Json); } catch (JsonException) { }
                await _queue.EnqueueAsync(j.Id, ImportQueue.IsBackground(j.Source, r));
            }
        }
        catch (Exception ex) { _log.LogWarning(ex, "Kunne ikke genoptage jobs"); }

        await Task.WhenAll(
            ProcessAsync(_queue.ReadAllAsync(stoppingToken), stoppingToken),
            ProcessAsync(_queue.ReadBackgroundAsync(stoppingToken), stoppingToken));
    }

    private async Task ProcessAsync(IAsyncEnumerable<int> jobs, CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var jobId in jobs)
            {
                try { await RunAsync(jobId, stoppingToken); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex) { _log.LogError(ex, "Job {Id} fejlede", jobId); }
                finally { _progress.Remove(jobId); }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task RunAsync(int jobId, CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var svc = sp.GetRequiredService<BusinessService>();
        var job = await db.ImportJobs.FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job == null || job.Status is "Done" or "Failed") return;

        job.Status = "Running";
        await db.SaveChangesAsync(ct);
        _progress.Set(jobId, "Starter");
        var req = JsonSerializer.Deserialize<ImportRequest>(job.Query, Json) ?? new ImportRequest();
        var touched = new List<Business>();

        try
        {
            switch (req.Source)
            {
                case "cvr":
                    var cvr = sp.GetRequiredService<CvrClient>();
                    _progress.Set(jobId, "Henter fra CVR");
                    await foreach (var raw in cvr.SearchAsync(req.Cvr ?? new CvrSearchRequest(), ct))
                    {
                        job.Found++;
                        var (b, created) = await svc.UpsertAsync(raw, ct);
                        if (created) job.Created++; else job.Updated++;
                        touched.Add(b);
                        if (job.Found % 50 == 0) await db.SaveChangesAsync(ct);
                    }
                    await db.SaveChangesAsync(ct);
                    break;

                case "osm":
                    var osm = sp.GetRequiredService<OverpassClient>();
                    _progress.Set(jobId, "Henter fra OpenStreetMap");
                    var osmReq = req.Osm ?? new OsmSearchRequest();
                    List<RawBusiness> list;
                    try { list = await osm.SearchAsync(osmReq, ct, interactive: !req.Background); }
                    catch (OverpassUnavailableException ex) when (!req.Background)
                    {
                        // Brugeren skal ikke vente på overbelastede servere: prøv igen i baggrunden
                        await sp.GetRequiredService<ImportQueue>().EnqueueOsmRetryAsync(db, req, ct);
                        throw new OverpassUnavailableException(ex.Message.Split(" (")[0] + ". Prøver igen i baggrunden – nye virksomheder dukker op i listen af sig selv.");
                    }
                    var areas = osmReq.AllAreas();
                    var areaMunicipality = areas.Count == 1 ? AreaMunicipality(areas[0]) : null;
                    _progress.Set(jobId, "Gemmer", 0, list.Count);
                    foreach (var raw in list)
                    {
                        job.Found++;
                        FillApproximatePlace(raw, areaMunicipality);
                        var (b, created) = await svc.UpsertAsync(raw, ct);
                        if (created) job.Created++; else job.Updated++;
                        touched.Add(b);
                        if (job.Found % 100 == 0) _progress.Set(jobId, "Gemmer", job.Found, list.Count);
                    }
                    await db.SaveChangesAsync(ct);
                    break;

                case "check":
                case "financials":
                    var q = db.Businesses.AsQueryable();
                    if (req.BusinessIds is { Count: > 0 }) q = q.Where(b => req.BusinessIds.Contains(b.Id));
                    else if (req.Source == "check") q = q.Where(b => b.ExcludedReason == null && (b.WebsiteStatus == WebsiteStatus.NotChecked || b.WebsiteStatus == WebsiteStatus.CheckFailed));
                    else q = q.Where(b => b.Cvr != null && b.FinancialsCheckedAt == null);
                    touched = await q.OrderByDescending(b => b.LeadScore).Take(Math.Clamp(req.Limit, 1, 2000)).ToListAsync(ct);
                    job.Found = touched.Count;
                    req.CheckWebsites = req.Source == "check";
                    req.FetchFinancials = req.Source == "financials";
                    break;

                case "geocode":
                    await GeocodeAsync(job, req, db, sp.GetRequiredService<Geocoder>(), ct);
                    job.Status = "Done";
                    job.FinishedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync(CancellationToken.None);
                    return;

                case "enrich":
                    touched = req.BusinessIds is { Count: > 0 }
                        ? await db.Businesses.Where(b => req.BusinessIds.Contains(b.Id)).OrderByDescending(b => b.LeadScore).ToListAsync(ct)
                        : new();
                    job.Found = touched.Count;
                    req.CheckWebsites = true;
                    // Adressen først: den giver en ekstra websøgning og et adressematch – kræves for et sikkert svar
                    await AddressesAsync(jobId, touched, db, svc, sp.GetRequiredService<Geocoder>(), ct);
                    break;
            }

            // Søgninger venter ikke på hjemmesidetjek og adresseopslag – det klares af et baggrundsjob bagefter
            var deferEnrich = req.Source is "osm" or "cvr";
            if (deferEnrich)
            {
                job.Excluded = touched.Count(b => b.ExcludedReason != null);
                job.Status = "Done";
                job.FinishedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(CancellationToken.None);
                var queue = sp.GetRequiredService<ImportQueue>();
                var ids = touched.Where(b => NeedsEnrich(b, req.CheckWebsites) || (req.FetchFinancials && b.Cvr != null)).Select(b => b.Id).Distinct().ToList();
                await queue.EnqueueEnrichAsync(db, ids, req.FetchFinancials, CancellationToken.None);
                return;
            }

            if (req.CheckWebsites)
            {
                var checker = sp.GetRequiredService<WebsiteChecker>();
                // Frasorterede (foreninger o.l.) tjekkes ikke – det sparer søgebudget. Undtagen hvis de er valgt specifikt.
                var explicitIds = req.Source == "check" && req.BusinessIds is { Count: > 0 };
                var toCheck = touched.Where(b => (b.ExcludedReason == null || explicitIds)
                    && (b.WebsiteStatus is WebsiteStatus.NotChecked or WebsiteStatus.CheckFailed || req.Source == "check")).ToList();
                var results = new ConcurrentDictionary<Business, WebsiteCheckResult>();
                var checkedCount = 0;
                _progress.Set(jobId, "Tjekker hjemmesider", 0, toCheck.Count);
                await Parallel.ForEachAsync(toCheck, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct }, async (b, token) =>
                {
                    try { results[b] = await checker.CheckAsync(b, token); }
                    catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogDebug(ex, "Tjek fejlede for {Name}", b.Name); }
                    _progress.Set(jobId, "Tjekker hjemmesider", Interlocked.Increment(ref checkedCount), toCheck.Count);
                });
                foreach (var (b, r) in results) svc.ApplyWebsiteResult(b, r);
                await db.SaveChangesAsync(ct);
            }

            if (req.FetchFinancials)
            {
                foreach (var b in touched.Where(b => b.Cvr != null).Take(Math.Clamp(req.Limit, 1, 2000)))
                {
                    try { await svc.FetchFinancialsAsync(b, ct); }
                    catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogDebug(ex, "Regnskab fejlede for {Cvr}", b.Cvr); }
                    await db.SaveChangesAsync(ct);
                    if (req.Source == "financials") job.Updated++;
                }
            }

            job.WithoutWebsite = touched.Count(b => b.ExcludedReason == null && b.WebsiteStatus is WebsiteStatus.NoWebsiteFound or WebsiteStatus.SocialOnly or WebsiteStatus.BrokenWebsite);
            job.Excluded = touched.Count(b => b.ExcludedReason != null);
            if (req.Source is "check" or "enrich") job.Updated = touched.Count;
            job.Status = "Done";
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            job.Status = "Failed";
            job.Error = ex.Message.Length > 1900 ? ex.Message[..1900] : ex.Message;
            _log.LogWarning(ex, "Import {Id} fejlede", job.Id);
        }
        job.FinishedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>
    /// OSM har ofte kun koordinater. Kommune og by sættes straks ud fra søgeområdet eller nærmeste postdistrikt,
    /// så region- og byfiltrene passer med det samme. Den præcise adresse slås op i baggrunden bagefter.
    /// </summary>
    public static void FillApproximatePlace(RawBusiness raw, string? areaMunicipality)
    {
        if (raw.PostalCode != null) return;
        var near = raw.Latitude is { } la && raw.Longitude is { } lo ? PostalTowns.Nearest(la, lo) : null;
        raw.Municipality ??= areaMunicipality ?? near?.Municipality;
        if (raw.City == null && near != null && (areaMunicipality == null || near.Municipality.Equals(areaMunicipality, StringComparison.OrdinalIgnoreCase)))
            raw.City = near.Name;
    }

    /// <summary>Skal virksomheden have tjekket hjemmeside eller slået adresse/placering op i baggrunden?</summary>
    public static bool NeedsEnrich(Business b, bool checkWebsites) =>
        (checkWebsites && b.ExcludedReason == null && b.WebsiteStatus is WebsiteStatus.NotChecked or WebsiteStatus.CheckFailed)
        || (b.Latitude != null && b.PostalCode == null)
        || (b.Latitude == null && b.GeocodedAt == null && Geocoder.HasAddress(b));

    /// <summary>Adresse ud fra koordinater (OSM) eller koordinater ud fra adresse (CVR). Nominatim tillader 1 opslag/sek.</summary>
    private async Task AddressesAsync(int jobId, List<Business> list, AppDbContext db, BusinessService svc, Geocoder geocoder, CancellationToken ct)
    {
        var todo = list.Where(b => (b.Latitude != null && b.PostalCode == null) || (b.Latitude == null && b.GeocodedAt == null && Geocoder.HasAddress(b))).ToList();
        var done = 0;
        foreach (var b in todo)
        {
            _progress.Set(jobId, "Finder adresser", done, todo.Count);
            if (b.Latitude != null)
            {
                // Byen kan være et skøn ud fra nærmeste postdistrikt – den rigtige adresse vinder
                var guessedCity = b.City;
                b.City = null;
                if (await geocoder.ReverseAsync(b, ct)) svc.Recompute(b);
                else b.City = guessedCity;
            }
            else await geocoder.GeocodeAsync(b, ct);
            if (++done % 10 == 0) await db.SaveChangesAsync(ct);
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>"Svendborg Kommune" → "Svendborg", "Københavns Kommune" → "København". Regioner og andre områder → null.</summary>
    public static string? AreaMunicipality(string? area)
    {
        if (string.IsNullOrWhiteSpace(area)) return null;
        var a = area.Trim();
        if (a.Equals("Bornholms Regionskommune", StringComparison.OrdinalIgnoreCase)) return "Bornholm";
        if (!a.EndsWith(" Kommune", StringComparison.OrdinalIgnoreCase)) return null;
        var m = a[..^" Kommune".Length].Trim();
        return RegionCatalog.FromMunicipality(m) != null ? (m == "Københavns" ? "København" : m) : null;
    }

    /// <summary>Slår adresser op én ad gangen (Nominatim tillader 1/sek.). Found = antal forsøgt, Updated = antal placeret.</summary>
    private async Task GeocodeAsync(ImportJob job, ImportRequest req, AppDbContext db, Geocoder geocoder, CancellationToken ct)
    {
        // GeocodedAt == null: ikke forsøgt endnu (adresseændringer nulstiller den). Så et genoptaget job springer de færdige over.
        var q = db.Businesses.Where(b => b.Latitude == null && b.GeocodedAt == null);
        if (req.BusinessIds is { Count: > 0 }) q = q.Where(b => req.BusinessIds.Contains(b.Id));
        var list = await q.Where(b => b.PostalCode != null || (b.Street != null && b.City != null))
            .OrderByDescending(b => b.LeadScore)
            .Take(Math.Clamp(req.Limit, 1, 5000))
            .ToListAsync(ct);
        job.Found = list.Count;
        await db.SaveChangesAsync(ct);

        var done = 0;
        foreach (var b in list)
        {
            _progress.Set(job.Id, "Finder placering på kortet", done, list.Count);
            if (await geocoder.GeocodeAsync(b, ct)) job.Updated++;
            if (++done % 10 == 0) await db.SaveChangesAsync(ct);
        }
        await db.SaveChangesAsync(ct);
    }
}
