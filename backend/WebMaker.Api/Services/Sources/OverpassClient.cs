using System.Text;
using System.Text.Json;
using WebMaker.Api.Services.Categories;

namespace WebMaker.Api.Services.Sources;

public class OsmSearchRequest
{
    /// <summary>Navn på by/kommune som i OpenStreetMap, fx "Odense Kommune", "Aarhus", "Frederiksberg Kommune".</summary>
    public string Area { get; set; } = "";
    /// <summary>Kategori-nøgle fra kataloget. Tom = alle relevante typer.</summary>
    public string? Category { get; set; }
    /// <summary>Flere områder i én forespørgsel (bruges af Søg). Lægges sammen med <see cref="Area"/>.</summary>
    public List<string>? Areas { get; set; }
    /// <summary>Flere brancher i én forespørgsel. Lægges sammen med <see cref="Category"/>.</summary>
    public List<string>? Categories { get; set; }
    public bool OnlyWithoutWebsite { get; set; } = true;
    public int MaxResults { get; set; } = 1000;

    public List<string> AllAreas() =>
        (Areas ?? new()).Prepend(Area).Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Tom liste = alle relevante typer.</summary>
    public List<string> AllCategories() =>
        (Categories ?? new()).Prepend(Category ?? "").Where(c => !string.IsNullOrWhiteSpace(c) && c != "generic")
            .Distinct().ToList();
}

/// <summary>OpenStreetMap via Overpass API – gratis, ingen nøgle. God til butikker, frisører, restauranter og håndværkere.</summary>
public class OverpassClient
{
    private readonly HttpClient _http;
    private readonly ILogger<OverpassClient> _log;

    // Offentlige Overpass-servere. De er gratis, men ofte overbelastede – derfor spørges de alle på én gang.
    public static string[] Endpoints { get; set; } =
    {
        "https://overpass-api.de/api/interpreter",
        "https://maps.mail.ru/osm/tools/overpass/api/interpreter",
        "https://overpass.private.coffee/api/interpreter",
        "https://overpass.kumi.systems/api/interpreter",
    };
    /// <summary>Når brugeren venter (Søg): hele forespørgslen skal være besvaret inden for denne tid.</summary>
    public static TimeSpan InteractiveDeadline { get; set; } = TimeSpan.FromSeconds(25);
    /// <summary>I baggrunden: tid pr. runde.</summary>
    public static TimeSpan BackgroundDeadline { get; set; } = TimeSpan.FromSeconds(100);
    /// <summary>I baggrunden: pause før hver ny runde.</summary>
    public static TimeSpan[] RetryDelays { get; set; } = { TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(45) };

    public OverpassClient(HttpClient http, ILogger<OverpassClient> log)
    {
        _http = http;
        _log = log;
        _http.Timeout = Timeout.InfiniteTimeSpan; // styres pr. forespørgsel nedenfor
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("WebMaker/1.0");
    }

    /// <summary>OSM-tags for en branche som Overpass-filtre, fx ["craft"="electrician"].</summary>
    private static IEnumerable<string> TagFilters(IReadOnlyList<string> categories) =>
        categories.Count == 0
            ? new[] { "shop", "craft", "healthcare" }.Select(k => $"[\"{k}\"]")
                .Concat(new[]
                {
                    "[\"amenity\"~\"^(restaurant|cafe|fast_food|bar|pub|dentist|veterinary|clinic|ice_cream)$\"]",
                    "[\"office\"~\"^(accountant|lawyer|estate_agent|consulting|tax_advisor)$\"]",
                    "[\"leisure\"~\"^(fitness_centre|sports_centre|spa)$\"]"
                })
            : categories.SelectMany(c => CategoryCatalog.Get(c).OsmTags)
                .Distinct()
                .Select(t => { var i = t.IndexOf('='); return $"[\"{t[..i]}\"=\"{t[(i + 1)..]}\"]"; });

    /// <summary>Én forespørgsel for alle områder og brancher – én tur til serveren i stedet for én pr. kombination.</summary>
    public static string BuildQuery(OsmSearchRequest r, int serverTimeoutSeconds = 90)
    {
        var areas = r.AllAreas().Select(a => a.Replace("\"", "")).ToList();
        var sb = new StringBuilder();
        sb.Append($"[out:json][timeout:{serverTimeoutSeconds}];\n");
        if (areas.Count == 1)
            sb.Append($"area[\"name\"=\"{areas[0]}\"][\"boundary\"=\"administrative\"]->.a;\n");
        else
        {
            sb.Append("(\n");
            foreach (var a in areas) sb.Append($"  area[\"name\"=\"{a}\"][\"boundary\"=\"administrative\"];\n");
            sb.Append(")->.a;\n");
        }
        sb.Append("(\n");
        var noWeb = r.OnlyWithoutWebsite ? "[!\"website\"][!\"contact:website\"]" : "";
        foreach (var t in TagFilters(r.AllCategories()))
            sb.Append($"  nwr{t}[\"name\"]{noWeb}(area.a);\n");
        sb.Append(");\nout center tags;");
        return sb.ToString();
    }

    /// <summary>
    /// Spørger alle servere samtidig og bruger det første brugbare svar.
    /// Interaktivt: én runde med en hård tidsgrænse. I baggrunden: flere runder med pauser imellem.
    /// </summary>
    public async Task<List<RawBusiness>> SearchAsync(OsmSearchRequest r, CancellationToken ct = default, bool interactive = false)
    {
        if (r.AllAreas().Count == 0) throw new ArgumentException("Område skal angives (fx \"Odense Kommune\").");
        var deadline = interactive ? InteractiveDeadline : BackgroundDeadline;
        var query = BuildQuery(r, (int)Math.Max(10, deadline.TotalSeconds - 2));
        var rounds = interactive ? 0 : RetryDelays.Length;
        var errors = new List<string>();
        for (var round = 0; round <= rounds; round++)
        {
            if (round > 0) await Task.Delay(RetryDelays[round - 1], ct);
            var (body, roundErrors) = await RaceAsync(query, deadline, ct);
            if (body != null) return Parse(body).Take(r.MaxResults).ToList();
            errors = roundErrors;
        }
        throw new OverpassUnavailableException(
            (interactive
                ? $"OpenStreetMap svarede ikke inden for {deadline.TotalSeconds:0} sek. – de gratis servere er overbelastede"
                : "OpenStreetMaps gratis servere er overbelastede lige nu")
            + " (" + string.Join("; ", errors) + ")");
    }

    private async Task<(string? Body, List<string> Errors)> RaceAsync(string query, TimeSpan deadline, CancellationToken ct)
    {
        using var all = CancellationTokenSource.CreateLinkedTokenSource(ct);
        all.CancelAfter(deadline);
        var errors = new List<string>();
        var pending = Endpoints.Select(ep => AskAsync(ep, query, all.Token)).ToList();
        try
        {
            while (pending.Count > 0)
            {
                var finished = await Task.WhenAny(pending);
                pending.Remove(finished);
                var (host, body, error) = await finished;
                if (body != null) return (body, errors);
                errors.Add($"{host}: {error}");
                _log.LogInformation("Overpass {Host} fejlede: {Error}", host, error);
            }
        }
        finally { all.Cancel(); } // stop de langsomme, når én har svaret
        ct.ThrowIfCancellationRequested();
        return (null, errors);
    }

    private async Task<(string Host, string? Body, string? Error)> AskAsync(string endpoint, string query, CancellationToken token)
    {
        var host = new Uri(endpoint).Host;
        try
        {
            using var res = await _http.PostAsync(endpoint, new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("data", query) }), token);
            var body = await res.Content.ReadAsStringAsync(token);
            var problem = Problem((int)res.StatusCode, body);
            return problem == null ? (host, body, null) : (host, null, problem);
        }
        catch (OperationCanceledException) { return (host, null, "svarede ikke i tide"); }
        catch (HttpRequestException ex) { return (host, null, ex.Message); }
    }

    /// <summary>Overpass svarer ofte 200 med en HTML-fejlside eller en JSON "remark" om timeout. Null = brugbart svar.</summary>
    public static string? Problem(int status, string body)
    {
        var start = body.AsSpan().TrimStart();
        if (status is < 200 or > 299) return $"HTTP {status}";
        if (start.Length == 0 || start[0] != '{') return "svarede med en fejlside i stedet for data";
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("remark", out var remark) && remark.GetString() is { } text &&
                (text.Contains("error", StringComparison.OrdinalIgnoreCase) || text.Contains("timed out", StringComparison.OrdinalIgnoreCase)))
                return text.Length > 120 ? text[..120] : text;
            if (!doc.RootElement.TryGetProperty("elements", out _)) return "svar uden data";
        }
        catch (JsonException) { return "ugyldigt svar"; }
        return null;
    }

    public static IEnumerable<RawBusiness> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<RawBusiness>();
        foreach (var el in doc.RootElement.GetProperty("elements").EnumerateArray())
        {
            if (!el.TryGetProperty("tags", out var tagsEl)) continue;
            var tags = new Dictionary<string, string>();
            foreach (var p in tagsEl.EnumerateObject()) tags[p.Name] = p.Value.GetString() ?? "";
            if (!tags.TryGetValue("name", out var name) || string.IsNullOrWhiteSpace(name)) continue;

            double? lat = el.Num("lat"), lon = el.Num("lon");
            if (lat == null && el.TryGetProperty("center", out var c)) { lat = c.Num("lat"); lon = c.Num("lon"); }

            string? T(params string[] keys) { foreach (var k in keys) if (tags.TryGetValue(k, out var v) && !string.IsNullOrWhiteSpace(v)) return v.Trim(); return null; }

            var website = ContactNormalizer.Url(T("website", "contact:website", "url"));
            var fb = ContactNormalizer.Url(T("contact:facebook", "facebook"));
            var ig = ContactNormalizer.Url(T("contact:instagram", "instagram"));
            if (website != null && ContactNormalizer.IsSocial(website))
            {
                if (website.Contains("facebook", StringComparison.OrdinalIgnoreCase)) fb ??= website;
                if (website.Contains("instagram", StringComparison.OrdinalIgnoreCase)) ig ??= website;
            }

            var cvr = T("ref:DK:cvr", "ref:vatin", "ref:CVR");
            if (cvr != null) { cvr = new string(cvr.Where(char.IsDigit).ToArray()); if (cvr.Length != 8) cvr = null; }

            var street = T("addr:street");
            var hn = T("addr:housenumber");
            list.Add(new RawBusiness
            {
                Source = "osm",
                SourceId = $"{el.Str("type")}/{el.Str("id")}",
                Name = name.Trim(),
                Cvr = cvr,
                Category = CategoryCatalog.FromOsmTags(tags).Key,
                // Dansk branchenavn, når den kendes – OSM's egne tags er engelske ("electrician", "hairdresser")
                IndustryText = CategoryCatalog.FromOsmTags(tags) is { Key: not "generic" } cat
                    ? cat.Label
                    : T("shop", "craft", "amenity", "healthcare", "office", "leisure"),
                Street = street == null ? null : (hn == null ? street : $"{street} {hn}"),
                PostalCode = T("addr:postcode"),
                City = T("addr:city"),
                Latitude = lat,
                Longitude = lon,
                Phone = ContactNormalizer.Phone(T("phone", "contact:phone", "contact:mobile")),
                Email = T("email", "contact:email"),
                Website = website,
                FacebookUrl = fb,
                InstagramUrl = ig,
                OpeningHours = T("opening_hours"),
            });
        }
        return list;
    }
}

/// <summary>Ingen Overpass-server gav et brugbart svar.</summary>
public class OverpassUnavailableException : HttpRequestException
{
    public OverpassUnavailableException(string message) : base(message) { }
}
