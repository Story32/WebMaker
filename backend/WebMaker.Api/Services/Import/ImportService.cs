using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using WebMaker.Api.Data;
using WebMaker.Api.Services.Geocoding;
using WebMaker.Api.Services.Sources;
using WebMaker.Api.Services.WebsiteCheck;

namespace WebMaker.Api.Services.Import;

public class ImportRequest
{
    /// <summary>"cvr" | "osm" | "check" | "financials" | "geocode"</summary>
    public string Source { get; set; } = "osm";
    public CvrSearchRequest? Cvr { get; set; }
    public OsmSearchRequest? Osm { get; set; }
    public bool CheckWebsites { get; set; } = true;
    public bool FetchFinancials { get; set; } = false;
    /// <summary>For "check"/"financials": max antal virksomheder der behandles.</summary>
    public int Limit { get; set; } = 200;
    public List<int>? BusinessIds { get; set; }
}

public class ImportQueue
{
    private readonly Channel<int> _channel = Channel.CreateUnbounded<int>();
    public ValueTask EnqueueAsync(int jobId) => _channel.Writer.WriteAsync(jobId);
    public IAsyncEnumerable<int> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);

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
        await EnqueueAsync(job.Id);
    }
}

/// <summary>Kører import-, hjemmesidetjek- og regnskabsjobs i baggrunden, så UI'et ikke venter.</summary>
public class ImportWorker : BackgroundService
{
    private readonly ImportQueue _queue;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ImportWorker> _log;
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public ImportWorker(ImportQueue queue, IServiceScopeFactory scopes, ILogger<ImportWorker> log)
    {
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
            var pending = await db.ImportJobs.Where(j => j.Status == "Queued" || j.Status == "Running").Select(j => j.Id).ToListAsync(stoppingToken);
            foreach (var id in pending) await _queue.EnqueueAsync(id);
        }
        catch (Exception ex) { _log.LogWarning(ex, "Kunne ikke genoptage jobs"); }

        await foreach (var jobId in _queue.ReadAllAsync(stoppingToken))
        {
            try { await RunAsync(jobId, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { _log.LogError(ex, "Job {Id} fejlede", jobId); }
        }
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
        var req = JsonSerializer.Deserialize<ImportRequest>(job.Query, Json) ?? new ImportRequest();
        var touched = new List<Business>();

        try
        {
            switch (req.Source)
            {
                case "cvr":
                    var cvr = sp.GetRequiredService<CvrClient>();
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
                    var list = await osm.SearchAsync(req.Osm ?? new OsmSearchRequest(), ct);
                    foreach (var raw in list)
                    {
                        job.Found++;
                        var (b, created) = await svc.UpsertAsync(raw, ct);
                        if (created) job.Created++; else job.Updated++;
                        touched.Add(b);
                    }
                    await db.SaveChangesAsync(ct);
                    break;

                case "check":
                case "financials":
                    var q = db.Businesses.AsQueryable();
                    if (req.BusinessIds is { Count: > 0 }) q = q.Where(b => req.BusinessIds.Contains(b.Id));
                    else if (req.Source == "check") q = q.Where(b => b.WebsiteStatus == WebsiteStatus.Unknown);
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
            }

            if (req.CheckWebsites)
            {
                var checker = sp.GetRequiredService<WebsiteChecker>();
                var toCheck = touched.Where(b => b.WebsiteStatus == WebsiteStatus.Unknown || req.Source == "check").ToList();
                var results = new ConcurrentDictionary<Business, WebsiteCheckResult>();
                await Parallel.ForEachAsync(toCheck, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct }, async (b, token) =>
                {
                    try { results[b] = await checker.CheckAsync(b, token); }
                    catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogDebug(ex, "Tjek fejlede for {Name}", b.Name); }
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

            job.WithoutWebsite = touched.Count(b => b.WebsiteStatus is WebsiteStatus.None or WebsiteStatus.SocialOnly or WebsiteStatus.BrokenWebsite);
            if (req.Source == "check") job.Updated = touched.Count;
            job.Status = "Done";

            // CVR har kun adresser – find koordinater bagefter i et separat job, så importen ikke venter på det
            if (req.Source == "cvr")
            {
                var needPlace = touched.Where(b => b.Latitude == null && Geocoder.HasAddress(b)).Select(b => b.Id).ToList();
                await db.SaveChangesAsync(ct);
                await sp.GetRequiredService<ImportQueue>().EnqueueGeocodeAsync(db, needPlace);
            }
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
            if (await geocoder.GeocodeAsync(b, ct)) job.Updated++;
            if (++done % 10 == 0) await db.SaveChangesAsync(ct);
        }
        await db.SaveChangesAsync(ct);
    }
}
