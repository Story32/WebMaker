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
    public bool OnlyWithoutWebsite { get; set; } = true;
    public int MaxResults { get; set; } = 1000;
}

/// <summary>OpenStreetMap via Overpass API – gratis, ingen nøgle. God til butikker, frisører, restauranter og håndværkere.</summary>
public class OverpassClient
{
    private readonly HttpClient _http;
    private static readonly string[] Endpoints = { "https://overpass-api.de/api/interpreter", "https://overpass.kumi.systems/api/interpreter" };

    public OverpassClient(HttpClient http)
    {
        _http = http;
        _http.Timeout = TimeSpan.FromSeconds(120);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("WebMaker/1.0");
    }

    public static string BuildQuery(OsmSearchRequest r)
    {
        var area = r.Area.Replace("\"", "");
        var sb = new StringBuilder();
        sb.Append("[out:json][timeout:90];\n");
        sb.Append($"area[\"name\"=\"{area}\"][\"boundary\"=\"administrative\"]->.a;\n(\n");
        var tags = string.IsNullOrEmpty(r.Category)
            ? new[] { "shop", "craft", "healthcare" }.Select(k => $"[\"{k}\"]")
                .Concat(new[]
                {
                    "[\"amenity\"~\"^(restaurant|cafe|fast_food|bar|pub|dentist|veterinary|clinic|ice_cream)$\"]",
                    "[\"office\"~\"^(accountant|lawyer|estate_agent|consulting|tax_advisor)$\"]",
                    "[\"leisure\"~\"^(fitness_centre|sports_centre|spa)$\"]"
                })
            : CategoryCatalog.Get(r.Category).OsmTags.Select(t => { var i = t.IndexOf('='); return $"[\"{t[..i]}\"=\"{t[(i + 1)..]}\"]"; });
        var noWeb = r.OnlyWithoutWebsite ? "[!\"website\"][!\"contact:website\"]" : "";
        foreach (var t in tags)
            sb.Append($"  nwr{t}[\"name\"]{noWeb}(area.a);\n");
        sb.Append(");\nout center tags;");
        return sb.ToString();
    }

    public async Task<List<RawBusiness>> SearchAsync(OsmSearchRequest r, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(r.Area)) throw new ArgumentException("Område skal angives (fx \"Odense Kommune\").");
        var query = BuildQuery(r);
        Exception? last = null;
        foreach (var ep in Endpoints)
        {
            try
            {
                using var res = await _http.PostAsync(ep, new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("data", query) }), ct);
                var json = await res.Content.ReadAsStringAsync(ct);
                if (!res.IsSuccessStatusCode) { last = new HttpRequestException($"Overpass {(int)res.StatusCode}"); continue; }
                return Parse(json).Take(r.MaxResults).ToList();
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { last = ex; }
        }
        throw last ?? new Exception("Overpass fejlede");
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
                IndustryText = T("shop", "craft", "amenity", "healthcare", "office", "leisure"),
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
