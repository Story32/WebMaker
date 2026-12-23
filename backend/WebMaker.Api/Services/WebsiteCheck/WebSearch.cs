using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WebMaker.Api.Data;

namespace WebMaker.Api.Services.WebsiteCheck;

public enum SearchStatus { Ok, NotConfigured, BudgetExhausted, Failed }

/// <summary>Ét søgeresultat. Titel og uddrag bruges kun under tjekket og gemmes aldrig (Brave's vilkår).</summary>
public record SearchHit(string Url, string Title, string Description);

public record SearchOutcome(SearchStatus Status, IReadOnlyList<SearchHit> Hits, bool FromCache = false, string? Error = null)
{
    public static SearchOutcome NotConfigured { get; } = new(SearchStatus.NotConfigured, Array.Empty<SearchHit>(), false, "BRAVE_SEARCH_API_KEY er ikke sat");
}

public interface IWebSearchClient
{
    bool IsConfigured { get; }
    Task<SearchOutcome> SearchAsync(string query, CancellationToken ct = default);
}

/// <summary>Tæller forbrug af begrænsede API'er i databasen (pr. måned/dag), så loftet holder på tværs af genstarter.</summary>
public interface IUsageBudget
{
    Task<bool> TryConsumeAsync(string provider, string period, int limit, CancellationToken ct = default);
    Task<int> UsedAsync(string provider, string period, CancellationToken ct = default);
}

public class DbUsageBudget : IUsageBudget
{
    private readonly IServiceScopeFactory _scopes;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public DbUsageBudget(IServiceScopeFactory scopes) => _scopes = scopes;

    public static string Month(DateTime? now = null) => (now ?? DateTime.UtcNow).ToString("yyyy-MM");
    public static string Day(DateTime? now = null) => (now ?? DateTime.UtcNow).ToString("yyyy-MM-dd");

    public async Task<bool> TryConsumeAsync(string provider, string period, int limit, CancellationToken ct = default)
    {
        if (limit <= 0) return false;
        await Gate.WaitAsync(ct);
        try
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var row = await db.ApiUsages.FirstOrDefaultAsync(u => u.Provider == provider && u.Period == period, ct);
            if (row == null) { row = new ApiUsage { Provider = provider, Period = period }; db.ApiUsages.Add(row); }
            if (row.Count >= limit) return false;
            row.Count++;
            await db.SaveChangesAsync(ct);
            return true;
        }
        finally { Gate.Release(); }
    }

    public async Task<int> UsedAsync(string provider, string period, CancellationToken ct = default)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.ApiUsages.Where(u => u.Provider == provider && u.Period == period).Select(u => u.Count).FirstOrDefaultAsync(ct);
    }
}

/// <summary>
/// Brave Search API (web search). Nøglen læses fra miljøvariablen BRAVE_SEARCH_API_KEY.
/// Rate limiting (fast minimumsinterval), timeout, månedligt søgebudget og kortvarig cache i hukommelsen.
/// </summary>
public class BraveSearchClient : IWebSearchClient
{
    public const string Provider = "brave";
    public const string ApiKeyVariable = "BRAVE_SEARCH_API_KEY";

    private readonly HttpClient _http;
    private readonly BraveSearchOptions _opt;
    private readonly IUsageBudget _budget;
    private readonly ILogger<BraveSearchClient> _log;
    private readonly string? _apiKey;

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static DateTime _lastCall = DateTime.MinValue;
    private static readonly ConcurrentDictionary<string, (DateTime Expires, IReadOnlyList<SearchHit> Hits)> Cache = new();

    public BraveSearchClient(HttpClient http, IOptions<WebMakerOptions> opt, IConfiguration config, IUsageBudget budget, ILogger<BraveSearchClient> log)
    {
        _http = http;
        _opt = opt.Value.Verification.Brave;
        _budget = budget;
        _log = log;
        _apiKey = config[ApiKeyVariable] ?? Environment.GetEnvironmentVariable(ApiKeyVariable);
        _http.Timeout = TimeSpan.FromSeconds(Math.Clamp(_opt.TimeoutSeconds, 2, 60));
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_apiKey);

    public async Task<SearchOutcome> SearchAsync(string query, CancellationToken ct = default)
    {
        if (!IsConfigured) return SearchOutcome.NotConfigured;
        var key = query.Trim().ToLowerInvariant();
        PruneCache();
        if (Cache.TryGetValue(key, out var hit) && hit.Expires > DateTime.UtcNow) return new(SearchStatus.Ok, hit.Hits, FromCache: true);

        if (!await _budget.TryConsumeAsync(Provider, DbUsageBudget.Month(), _opt.MonthlyBudget, ct))
            return new(SearchStatus.BudgetExhausted, Array.Empty<SearchHit>(), false, $"Månedens søgebudget ({_opt.MonthlyBudget}) er brugt");

        try
        {
            var result = await SendAsync(query, withLocale: true, ct);
            if (result.Status == SearchStatus.Failed && result.Error?.Contains("422") == true) result = await SendAsync(query, withLocale: false, ct);
            if (result.Status == SearchStatus.Ok && _opt.CacheMinutes > 0)
                Cache[key] = (DateTime.UtcNow.AddMinutes(_opt.CacheMinutes), result.Hits);
            return result;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(SearchStatus.Failed, Array.Empty<SearchHit>(), false, "Websøgningen svarede ikke i tide");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            _log.LogWarning(ex, "Brave-søgning fejlede");
            return new(SearchStatus.Failed, Array.Empty<SearchHit>(), false, ex.Message);
        }
    }

    private async Task<SearchOutcome> SendAsync(string query, bool withLocale, CancellationToken ct)
    {
        var url = $"{_opt.Endpoint}?q={Uri.EscapeDataString(query)}&count={Math.Clamp(_opt.ResultsPerQuery, 1, 20)}&result_filter=web&safesearch=moderate";
        if (withLocale) url += "&country=DK&search_lang=da";
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await WaitTurnAsync(ct);
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Add("X-Subscription-Token", _apiKey);
            req.Headers.Accept.ParseAdd("application/json");
            using var res = await _http.SendAsync(req, ct);
            if (res.StatusCode == HttpStatusCode.TooManyRequests && attempt == 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
                continue;
            }
            var body = await res.Content.ReadAsStringAsync(ct);
            if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return new(SearchStatus.Failed, Array.Empty<SearchHit>(), false, "Brave afviste API-nøglen (401/403)");
            if (!res.IsSuccessStatusCode)
                return new(SearchStatus.Failed, Array.Empty<SearchHit>(), false, $"Brave svarede HTTP {(int)res.StatusCode}");
            return new(SearchStatus.Ok, Parse(body));
        }
        return new(SearchStatus.Failed, Array.Empty<SearchHit>(), false, "Brave: for mange forespørgsler (429)");
    }

    private async Task WaitTurnAsync(CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            var wait = _lastCall.AddMilliseconds(Math.Max(0, _opt.MinIntervalMs)) - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            _lastCall = DateTime.UtcNow;
        }
        finally { Gate.Release(); }
    }

    private static void PruneCache()
    {
        if (Cache.Count < 500) return;
        var now = DateTime.UtcNow;
        foreach (var kv in Cache.Where(kv => kv.Value.Expires <= now).ToList()) Cache.TryRemove(kv.Key, out _);
    }

    public static IReadOnlyList<SearchHit> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var hits = new List<SearchHit>();
        if (doc.RootElement.TryGetProperty("web", out var web) && web.TryGetProperty("results", out var results) && results.ValueKind == JsonValueKind.Array)
            foreach (var r in results.EnumerateArray())
            {
                var url = r.TryGetProperty("url", out var u) ? u.GetString() : null;
                if (string.IsNullOrWhiteSpace(url)) continue;
                var title = r.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
                var desc = r.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "";
                hits.Add(new SearchHit(url, StripTags(title), StripTags(desc)));
            }
        return hits;
    }

    private static string StripTags(string s) => WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(s, "<[^>]+>", ""));
}
