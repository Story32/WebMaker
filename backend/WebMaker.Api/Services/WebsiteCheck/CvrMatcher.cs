using Microsoft.Extensions.Options;
using WebMaker.Api.Data;
using WebMaker.Api.Services.Sources;

namespace WebMaker.Api.Services.WebsiteCheck;

public interface ICvrLookup
{
    /// <summary>Slår et CVR-nummer eller et navn op. Null hvis intet fundet, ikke konfigureret eller loftet er nået.</summary>
    Task<(RawBusiness? Record, string? Problem)> LookupAsync(string nameOrCvr, CancellationToken ct = default);
}

/// <summary>cvrapi.dk med dagligt loft (tælles i databasen).</summary>
public class CvrApiLookup : ICvrLookup
{
    private readonly CvrApiDkClient _client;
    private readonly IUsageBudget _budget;
    private readonly int _dailyBudget;

    public CvrApiLookup(CvrApiDkClient client, IUsageBudget budget, IOptions<WebMakerOptions> opt)
    {
        _client = client;
        _budget = budget;
        _dailyBudget = opt.Value.Verification.CvrDailyBudget;
    }

    public async Task<(RawBusiness?, string?)> LookupAsync(string nameOrCvr, CancellationToken ct = default)
    {
        if (!await _budget.TryConsumeAsync("cvrapi", DbUsageBudget.Day(), _dailyBudget, ct)) return (null, $"dagligt loft for CVR-opslag ({_dailyBudget}) er nået");
        try { return (await _client.SearchAsync(nameOrCvr, ct), null); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return (null, "CVR-opslaget fejlede: " + ex.Message);
        }
    }
}

public record CvrMatch(bool Accepted, RawBusiness? Record, double Similarity, string Reason);

/// <summary>
/// Finder virksomheden i CVR for at kende den faktiske branche og selskabsform. Et navnematch godkendes kun,
/// hvis navnet ligner (≥ 0,85) OG postnummer, telefon eller vejnavn passer – så en anden virksomhed med samme navn ikke forveksles.
/// </summary>
public class CvrMatcher
{
    private readonly ICvrLookup _lookup;
    public const double MinSimilarity = 0.85;

    public CvrMatcher(ICvrLookup lookup) => _lookup = lookup;

    public async Task<CvrMatch?> MatchAsync(Business b, CancellationToken ct = default)
    {
        if (!string.IsNullOrEmpty(b.Cvr))
        {
            if (!string.IsNullOrEmpty(b.IndustryCode)) return null; // allerede kendt
            var (r, problem) = await _lookup.LookupAsync(b.Cvr, ct);
            if (r == null) return new CvrMatch(false, null, 0, problem ?? $"CVR {b.Cvr} blev ikke fundet");
            return new CvrMatch(r.Cvr == b.Cvr, r, 1, r.Cvr == b.Cvr ? $"Slået op på CVR {b.Cvr}" : "CVR-svaret passede ikke");
        }

        string? lastReason = null;
        foreach (var variant in NameNormalizer.SearchVariants(b.Name).Take(2))
        {
            var (r, problem) = await _lookup.LookupAsync(variant, ct);
            if (problem != null) return new CvrMatch(false, null, 0, problem);
            if (r == null) { lastReason = $"Intet CVR-match på \"{variant}\""; continue; }
            var m = Evaluate(b, r);
            if (m.Accepted) return m;
            lastReason = m.Reason;
        }
        return new CvrMatch(false, null, 0, lastReason ?? "Intet CVR-match");
    }

    /// <summary>Godkender et navneopslag i CVR, hvis navn og mindst én stamdata passer.</summary>
    public static CvrMatch Evaluate(Business b, RawBusiness r)
    {
        var sim = NameNormalizer.Similarity(b.Name, r.Name);
        if (sim < MinSimilarity) return new CvrMatch(false, r, sim, $"CVR-fundet \"{r.Name}\" ligner ikke navnet nok ({sim:P0})");
        var reasons = new List<string>();
        if (!string.IsNullOrEmpty(b.PostalCode) && b.PostalCode == r.PostalCode) reasons.Add("postnummer");
        var phone = NameNormalizer.PhoneDigits(b.Phone);
        if (phone != null && phone == NameNormalizer.PhoneDigits(r.Phone)) reasons.Add("telefon");
        var (bs, _) = NameNormalizer.SplitStreet(b.Street);
        var (rs, _) = NameNormalizer.SplitStreet(r.Street);
        if (bs.Length >= 4 && bs == rs) reasons.Add("vejnavn");
        if (reasons.Count == 0)
            return new CvrMatch(false, r, sim, $"CVR-fundet \"{r.Name}\" ({r.PostalCode} {r.City}) har hverken samme postnummer, telefon eller vej – kan være en anden virksomhed");
        return new CvrMatch(true, r, sim, $"CVR {r.Cvr} \"{r.Name}\": navn {sim:P0} + {string.Join(", ", reasons)}");
    }
}
