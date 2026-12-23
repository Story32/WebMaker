using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using WebMaker.Api.Data;

namespace WebMaker.Api.Services.Geocoding;

public record GeocodeResult(double Latitude, double Longitude, string Precision);

/// <summary>
/// Finder koordinater for en dansk adresse via OpenStreetMaps Nominatim (gratis, ingen nøgle).
/// Nominatims regler: højst ét opslag i sekundet og en User-Agent, der fortæller hvem vi er.
/// Det overholdes her for hele processen, uanset hvor mange der kalder samtidig.
/// </summary>
public partial class Geocoder
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static DateTime _lastRequest = DateTime.MinValue;
    private static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(1100);

    private readonly HttpClient _http;
    private readonly GeocodingOptions _opt;
    private readonly ILogger<Geocoder> _log;

    public Geocoder(HttpClient http, IOptions<WebMakerOptions> opt, ILogger<Geocoder> log)
    {
        _http = http;
        _opt = opt.Value.Geocoding;
        _log = log;
        _http.Timeout = TimeSpan.FromSeconds(20);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(_opt.UserAgent);
        _http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("da");
    }

    /// <summary>Kan virksomheden overhovedet slås op? Kræver mindst postnummer eller vej + by.</summary>
    public static bool HasAddress(Business b) =>
        !string.IsNullOrWhiteSpace(b.PostalCode) || (!string.IsNullOrWhiteSpace(b.Street) && !string.IsNullOrWhiteSpace(b.City));

    /// <summary>Slår virksomhedens adresse op og gemmer resultatet på virksomheden. Returnerer true hvis den fik en placering.</summary>
    public async Task<bool> GeocodeAsync(Business b, CancellationToken ct = default)
    {
        GeocodeResult? r = null;
        try { r = await LookupAsync(b.Street, b.PostalCode, b.City, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested)
        {
            // Netværksfejl: marker ikke som "ikke fundet", så vi prøver igen næste gang
            _log.LogWarning("Geokodning fejlede for {Name}: {Message}", b.Name, ex.Message);
            return false;
        }

        b.GeocodedAt = DateTime.UtcNow;
        if (r == null)
        {
            b.GeocodeNote = "Ikke fundet";
            return false;
        }
        b.Latitude = r.Latitude;
        b.Longitude = r.Longitude;
        b.GeocodeNote = r.Precision;
        return true;
    }

    /// <summary>
    /// Omvendt opslag: finder vej, husnummer, postnummer og by ud fra virksomhedens koordinater og udfylder de tomme felter.
    /// Bruges til virksomheder fra OpenStreetMap, som ofte kun har en placering. Returnerer true hvis der kom en adresse.
    /// </summary>
    public async Task<bool> ReverseAsync(Business b, CancellationToken ct = default)
    {
        if (b.Latitude == null || b.Longitude == null) return false;
        JsonElement? addr;
        try
        {
            addr = await RequestAsync($"reverse?lat={b.Latitude.Value.ToString(CultureInfo.InvariantCulture)}&lon={b.Longitude.Value.ToString(CultureInfo.InvariantCulture)}&format=jsonv2&addressdetails=1&zoom=18",
                root => root.TryGetProperty("address", out var a) ? a.Clone() : (JsonElement?)null, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested)
        {
            _log.LogWarning("Omvendt opslag fejlede for {Name}: {Message}", b.Name, ex.Message);
            return false;
        }
        if (addr is not { } a) return false;

        string? S(params string[] keys) { foreach (var k in keys) if (a.TryGetProperty(k, out var v) && v.GetString() is { Length: > 0 } s) return s; return null; }
        var postcode = S("postcode");
        var road = S("road", "pedestrian", "footway");
        var number = S("house_number");
        var town = Regions.PostalTowns.ByPostalCode(postcode);

        b.PostalCode ??= town != null || postcode?.Length == 4 ? postcode : null;
        b.City ??= town?.Name ?? S("city", "town", "village", "suburb");
        b.Street ??= road == null ? null : number == null ? road : $"{road} {number}";
        b.Municipality ??= town?.Municipality ?? S("municipality")?.Replace(" Kommune", "");
        return b.PostalCode != null || b.City != null;
    }

    public async Task<GeocodeResult?> LookupAsync(string? street, string? postalCode, string? city, CancellationToken ct = default)
    {
        street = CleanStreet(street);
        postalCode = string.IsNullOrWhiteSpace(postalCode) ? null : postalCode.Trim();
        city = string.IsNullOrWhiteSpace(city) ? null : city.Trim();

        // 1) Struktureret opslag på vej + husnummer
        if (street != null)
        {
            var r = await SearchAsync(new() { ["street"] = street, ["postalcode"] = postalCode, ["city"] = city }, ct);
            if (r != null) return r;
            // 2) Fritekst – fanger fx adresser hvor bynavnet ikke matcher OSM
            r = await SearchAsync(new() { ["q"] = string.Join(", ", new[] { street, $"{postalCode} {city}".Trim() }.Where(s => !string.IsNullOrWhiteSpace(s))) }, ct);
            if (r != null) return r;
        }
        // 3) Postnummerets område – bedre end ingenting, men markeret som upræcist
        if (postalCode != null)
        {
            var r = await SearchAsync(new() { ["postalcode"] = postalCode }, ct);
            if (r != null) return r with { Precision = "Postnummer" };
        }
        return null;
    }

    private async Task<GeocodeResult?> SearchAsync(Dictionary<string, string?> query, CancellationToken ct)
    {
        query["countrycodes"] = "dk";
        query["format"] = "jsonv2";
        query["addressdetails"] = "1";
        query["limit"] = "1";
        var qs = string.Join("&", query.Where(kv => !string.IsNullOrWhiteSpace(kv.Value)).Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value!)}"));
        return await RequestAsync($"search?{qs}", Parse, ct);
    }

    /// <summary>Ét kald til Nominatim – højst ét i sekundet for hele processen.</summary>
    private async Task<T?> RequestAsync<T>(string pathAndQuery, Func<JsonElement, T?> read, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(_opt.Email)) pathAndQuery += $"&email={Uri.EscapeDataString(_opt.Email)}";
        var url = $"{_opt.NominatimUrl.TrimEnd('/')}/{pathAndQuery}";

        await Gate.WaitAsync(ct);
        try
        {
            var wait = _lastRequest + MinInterval - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            using var res = await _http.GetAsync(url, ct);
            _lastRequest = DateTime.UtcNow;
            res.EnsureSuccessStatusCode();
            await using var stream = await res.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            return read(doc.RootElement);
        }
        finally
        {
            Gate.Release();
        }
    }

    public static GeocodeResult? Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0) return null;
        var hit = root[0];
        if (!double.TryParse(hit.GetProperty("lat").GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
            !double.TryParse(hit.GetProperty("lon").GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var lon))
            return null;
        // Kun Danmark (inkl. Bornholm) – beskytter mod mærkelige fund
        if (lat is < 54.4 or > 57.9 || lon is < 7.8 or > 15.3) return null;

        var hasHouseNumber = hit.TryGetProperty("address", out var addr) && addr.TryGetProperty("house_number", out _);
        var type = hit.TryGetProperty("addresstype", out var t) ? t.GetString() : null;
        var precision = hasHouseNumber || type is "building" or "house" or "amenity" or "shop" ? "Adresse"
            : type is "postcode" ? "Postnummer"
            : "Vej";
        return new GeocodeResult(lat, lon, precision);
    }

    /// <summary>"Vesterbrogade 12, 2. th." → "Vesterbrogade 12". Fjerner etage/dør og c/o-linjer, som forvirrer opslaget.</summary>
    public static string? CleanStreet(string? street)
    {
        if (string.IsNullOrWhiteSpace(street)) return null;
        var s = street.Trim();
        s = CoRegex().Replace(s, "");
        var comma = s.IndexOf(',');
        if (comma > 0) s = s[..comma];
        s = FloorRegex().Replace(s, "").Trim();
        return s.Length == 0 ? null : s;
    }

    [GeneratedRegex(@"^c/o[^,]*,\s*", RegexOptions.IgnoreCase)]
    private static partial Regex CoRegex();

    // "12 st. tv", "12 1. sal", "12 2 th" – behold kun vej + husnummer (+ evt. bogstav)
    [GeneratedRegex(@"(?<=\d[A-Za-zÆØÅæøå]?)\s+(st\.?|kl\.?|\d+\.?)(\s*(sal|th\.?|tv\.?|mf\.?|\d+))?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex FloorRegex();
}
