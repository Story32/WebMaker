using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using WebMaker.Api.Services.Categories;

namespace WebMaker.Api.Services.Sources;

public class CvrSearchRequest
{
    /// <summary>DB07 branchekoder eller præfikser, fx ["960210"] eller ["4321"]. Tom = brug kategori.</summary>
    public List<string> IndustryCodes { get; set; } = new();
    public string? Category { get; set; }
    public int? PostalCodeFrom { get; set; }
    public int? PostalCodeTo { get; set; }
    /// <summary>En eller flere kommuner, kommasepareret (fx "Odense, Svendborg").</summary>
    public string? Municipality { get; set; }
    /// <summary>Regioner, fx ["Syddanmark"]. Oversættes til regionens kommuner.</summary>
    public List<string> Regions { get; set; } = new();
    public bool OnlyWithoutWebsite { get; set; } = true;
    public bool ExcludeAdProtected { get; set; } = true;
    public int MaxResults { get; set; } = 500;
}

/// <summary>
/// Erhvervsstyrelsens CVR-data via "System-til-system" (Elasticsearch).
/// Adgang er gratis, men kræver brugernavn/adgangskode: https://datacvr.virk.dk/artikel/system-til-system-adgang-til-cvr-data
/// </summary>
public class CvrClient
{
    private readonly HttpClient _http;
    private readonly CvrOptions _opt;
    private readonly ILogger<CvrClient> _log;

    public CvrClient(HttpClient http, IOptions<WebMakerOptions> opt, ILogger<CvrClient> log)
    {
        _http = http;
        _opt = opt.Value.Cvr;
        _log = log;
        _http.Timeout = TimeSpan.FromSeconds(60);
        if (_opt.HasSystemToSystem)
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_opt.Username}:{_opt.Password}")));
    }

    public bool IsConfigured => _opt.HasSystemToSystem;

    public static JsonObject BuildQuery(CvrSearchRequest r, int from, int size)
    {
        const string meta = "Vrvirksomhed.virksomhedMetadata";
        var must = new JsonArray();
        var mustNot = new JsonArray();

        var codes = r.IndustryCodes.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).ToList();
        if (codes.Count == 0 && !string.IsNullOrEmpty(r.Category))
            codes = CategoryCatalog.Get(r.Category).CvrPrefixes.ToList();
        if (codes.Count > 0)
        {
            var should = new JsonArray();
            foreach (var c in codes)
                should.Add(c.Length >= 6
                    ? new JsonObject { ["term"] = new JsonObject { [$"{meta}.nyesteHovedbranche.branchekode"] = c } }
                    : new JsonObject { ["prefix"] = new JsonObject { [$"{meta}.nyesteHovedbranche.branchekode"] = c } });
            must.Add(new JsonObject { ["bool"] = new JsonObject { ["should"] = should, ["minimum_should_match"] = 1 } });
        }

        if (r.PostalCodeFrom.HasValue || r.PostalCodeTo.HasValue)
        {
            var range = new JsonObject();
            if (r.PostalCodeFrom.HasValue) range["gte"] = r.PostalCodeFrom.Value;
            if (r.PostalCodeTo.HasValue) range["lte"] = r.PostalCodeTo.Value;
            must.Add(new JsonObject { ["range"] = new JsonObject { [$"{meta}.nyesteBeliggenhedsadresse.postnummer"] = range } });
        }

        var municipalities = (r.Municipality ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        foreach (var region in r.Regions)
            if (Regions.RegionCatalog.Get(region) is { } def) municipalities.AddRange(def.Municipalities);
        if (municipalities.Count > 0)
        {
            var should = new JsonArray();
            foreach (var m in municipalities.Distinct(StringComparer.OrdinalIgnoreCase))
                should.Add(new JsonObject { ["match_phrase"] = new JsonObject { [$"{meta}.nyesteBeliggenhedsadresse.kommune.kommuneNavn"] = m.ToUpperInvariant() } });
            must.Add(new JsonObject { ["bool"] = new JsonObject { ["should"] = should, ["minimum_should_match"] = 1 } });
        }

        // Kun aktive virksomheder
        must.Add(new JsonObject { ["terms"] = new JsonObject { [$"{meta}.sammensatStatus"] = new JsonArray("Aktiv", "NORMAL") } });

        if (r.OnlyWithoutWebsite)
            mustNot.Add(new JsonObject { ["exists"] = new JsonObject { ["field"] = "Vrvirksomhed.hjemmeside.kontaktoplysning" } });
        if (r.ExcludeAdProtected)
            mustNot.Add(new JsonObject { ["term"] = new JsonObject { ["Vrvirksomhed.reklamebeskyttet"] = true } });

        return new JsonObject
        {
            ["from"] = from,
            ["size"] = size,
            ["_source"] = new JsonArray(
                "Vrvirksomhed.cvrNummer", "Vrvirksomhed.reklamebeskyttet",
                "Vrvirksomhed.telefonNummer", "Vrvirksomhed.elektroniskPost", "Vrvirksomhed.hjemmeside",
                "Vrvirksomhed.penheder", $"{meta}"),
            ["query"] = new JsonObject { ["bool"] = new JsonObject { ["must"] = must, ["must_not"] = mustNot } }
        };
    }

    public async IAsyncEnumerable<RawBusiness> SearchAsync(CvrSearchRequest r, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        if (!IsConfigured) throw new InvalidOperationException("CVR System-til-system er ikke konfigureret (WebMaker:Cvr:Username/Password).");
        const int pageSize = 100;
        var max = Math.Clamp(r.MaxResults, 1, 3000);
        for (var from = 0; from < max; from += pageSize)
        {
            var body = BuildQuery(r, from, Math.Min(pageSize, max - from));
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{_opt.BaseUrl.TrimEnd('/')}/cvr-permanent/virksomhed/_search")
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
            };
            using var res = await _http.SendAsync(req, ct);
            var json = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode)
                throw new HttpRequestException($"CVR svarede {(int)res.StatusCode}: {Truncate(json, 300)}");

            using var doc = JsonDocument.Parse(json);
            var hits = doc.RootElement.GetProperty("hits").GetProperty("hits");
            var count = 0;
            foreach (var hit in hits.EnumerateArray())
            {
                count++;
                if (hit.TryGetProperty("_source", out var src) && src.TryGetProperty("Vrvirksomhed", out var v))
                {
                    var rb = Map(v);
                    if (rb != null) yield return rb;
                }
            }
            if (count < pageSize) yield break;
        }
    }

    public async Task<RawBusiness?> GetByCvrAsync(string cvr, CancellationToken ct = default)
    {
        if (!IsConfigured) return null;
        var body = new JsonObject
        {
            ["size"] = 1,
            ["query"] = new JsonObject { ["term"] = new JsonObject { ["Vrvirksomhed.cvrNummer"] = long.Parse(cvr) } }
        };
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{_opt.BaseUrl.TrimEnd('/')}/cvr-permanent/virksomhed/_search")
        { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
        using var res = await _http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        foreach (var hit in doc.RootElement.GetProperty("hits").GetProperty("hits").EnumerateArray())
            if (hit.GetProperty("_source").TryGetProperty("Vrvirksomhed", out var v)) return Map(v);
        return null;
    }

    public static RawBusiness? Map(JsonElement v)
    {
        var meta = v.Prop("virksomhedMetadata");
        var name = meta.Prop("nyesteNavn").Str("navn");
        if (string.IsNullOrWhiteSpace(name)) return null;

        var addr = meta.Prop("nyesteBeliggenhedsadresse");
        var street = string.Join(" ", new[]
        {
            addr.Str("vejnavn"),
            JoinNumber(addr.Str("husnummerFra"), addr.Str("bogstavFra")),
            string.IsNullOrEmpty(addr.Str("etage")) ? null : addr.Str("etage") + "."
        }.Where(s => !string.IsNullOrWhiteSpace(s)));

        var branch = meta.Prop("nyesteHovedbranche");
        var code = branch.Str("branchekode");

        var rb = new RawBusiness
        {
            Source = "cvr",
            Cvr = v.Str("cvrNummer"),
            SourceId = v.Str("cvrNummer"),
            Name = Titleize(name),
            CompanyForm = meta.Prop("nyesteVirksomhedsform").Str("kortBeskrivelse") ?? meta.Prop("nyesteVirksomhedsform").Str("langBeskrivelse"),
            StartDate = DateTime.TryParse(meta.Str("stiftelsesDato"), out var sd) ? sd : null,
            IsActive = true,
            IndustryCode = code,
            IndustryText = branch.Str("branchetekst"),
            Category = CategoryCatalog.FromIndustryCode(code).Key,
            Street = string.IsNullOrWhiteSpace(street) ? null : Titleize(street),
            PostalCode = addr.Str("postnummer"),
            City = addr.Str("postdistrikt") is { } pd ? Titleize(pd) : null,
            Municipality = addr.Prop("kommune").Str("kommuneNavn") is { } kn ? Titleize(kn) : null,
            AdProtected = v.TryGetProperty("reklamebeskyttet", out var rk) && rk.ValueKind == JsonValueKind.True,
            Phone = ContactNormalizer.Phone(LatestContact(v, "telefonNummer")),
            Email = LatestContact(v, "elektroniskPost"),
            Website = ContactNormalizer.Url(LatestContact(v, "hjemmeside")),
        };

        var aar = meta.Prop("nyesteAarsbeskaeftigelse");
        var kvt = meta.Prop("nyesteKvartalsbeskaeftigelse");
        var mdr = meta.Prop("nyesteErstMaanedsbeskaeftigelse");
        foreach (var e in new[] { mdr, kvt, aar })
        {
            var n = e.Num("antalAnsatte") ?? e.Num("antalAarsvaerk");
            if (n.HasValue) { rb.Employees = (int)Math.Round(n.Value); }
            var interval = e.Str("intervalKodeAntalAnsatte");
            if (!string.IsNullOrEmpty(interval)) rb.EmployeesInterval = PrettyInterval(interval);
            if (rb.Employees.HasValue || rb.EmployeesInterval != null) break;
        }
        rb.Employees ??= EmployeesFromInterval(rb.EmployeesInterval);

        if (v.TryGetProperty("penheder", out var pen) && pen.ValueKind == JsonValueKind.Array)
            foreach (var p in pen.EnumerateArray())
            {
                var pn = p.Str("pNummer");
                if (pn != null) { rb.PNumber = pn; if (p.TryGetProperty("periode", out var per) && per.Str("gyldigTil") == null) break; }
            }

        if (rb.Website != null && ContactNormalizer.IsSocial(rb.Website))
        {
            if (rb.Website.Contains("facebook", StringComparison.OrdinalIgnoreCase)) rb.FacebookUrl = rb.Website;
            else if (rb.Website.Contains("instagram", StringComparison.OrdinalIgnoreCase)) rb.InstagramUrl = rb.Website;
        }
        return rb;
    }

    private static string? LatestContact(JsonElement v, string field)
    {
        if (!v.TryGetProperty(field, out var arr) || arr.ValueKind != JsonValueKind.Array) return null;
        string? result = null;
        foreach (var item in arr.EnumerateArray())
        {
            if (item.TryGetProperty("hemmelig", out var h) && h.ValueKind == JsonValueKind.True) continue;
            var value = item.Str("kontaktoplysning");
            var open = !item.TryGetProperty("periode", out var per) || per.Str("gyldigTil") == null;
            if (value != null) { result = value; if (open) break; }
        }
        return result;
    }

    private static string? JoinNumber(string? n, string? letter) => n == null ? null : n + (letter ?? "");

    public static string PrettyInterval(string code)
    {
        // CVR koder som "ANTAL_5_9", "ANTAL_1_1", "ANTAL_0_0"
        var parts = code.Replace("ANTAL_", "").Split('_');
        if (parts.Length == 2) return parts[0] == parts[1] ? parts[0] : $"{parts[0]}-{parts[1]}";
        return code;
    }

    public static int? EmployeesFromInterval(string? interval)
    {
        if (string.IsNullOrEmpty(interval)) return null;
        var parts = interval.Split('-');
        if (int.TryParse(parts[0], out var lo))
        {
            if (parts.Length == 2 && int.TryParse(parts[1], out var hi)) return (lo + hi) / 2;
            return lo;
        }
        return null;
    }

    public static string Titleize(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return s;
        // CVR leverer ofte navne/adresser i VERSALER. Bevar blandet case.
        if (s.Any(char.IsLower)) return s.Trim();
        var keepUpper = new HashSet<string> { "APS", "A/S", "IVS", "I/S", "P/S", "K/S", "VVS", "TV", "IT", "DK" };
        return string.Join(' ', s.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w =>
        {
            if (keepUpper.Contains(w)) return w == "APS" ? "ApS" : w;
            return w.Length <= 1 ? w : char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant();
        }));
    }

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n] + "…";
}

internal static class JsonElementExt
{
    public static JsonElement Prop(this JsonElement e, string name)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v : default;

    public static string? Str(this JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v)) return null;
        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
    }

    public static double? Num(this JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number) return v.GetDouble();
        if (v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var d)) return d;
        return null;
    }
}
