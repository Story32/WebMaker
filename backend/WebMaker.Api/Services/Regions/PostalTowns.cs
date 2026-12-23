using System.Text.Json;

namespace WebMaker.Api.Services.Regions;

public record PostalTown(string Name, string[] PostalCodes, string Municipality, string? Region, double Lat, double Lon);

/// <summary>
/// Alle danske postdistrikter ("byer" som CVR og adresser bruger dem, fx "Odense C", "Aarhus C").
/// Data: GeoNames postnumre for Danmark (https://www.geonames.org, CC BY 4.0), indlejret i Data/postnumre.json.
/// </summary>
public static class PostalTowns
{
    private record Row(string Name, string[] PostalCodes, string Municipality, double Lat, double Lon);

    public static readonly IReadOnlyList<PostalTown> All = Load();

    private static readonly Dictionary<string, PostalTown> ByName =
        All.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, PostalTown> ByCode = All
        .SelectMany(t => t.PostalCodes.Select(c => (Code: c, Town: t)))
        .GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.First().Town);

    public static PostalTown? Get(string name) => ByName.GetValueOrDefault(name.Trim());

    public static PostalTown? ByPostalCode(string? code) =>
        string.IsNullOrWhiteSpace(code) ? null : ByCode.GetValueOrDefault(code.Trim());

    /// <summary>Nærmeste postdistrikt (målt til distriktets midtpunkt) inden for <paramref name="maxKm"/>.</summary>
    public static PostalTown? Nearest(double lat, double lon, double maxKm = 25)
    {
        PostalTown? best = null;
        var bestKm = double.MaxValue;
        foreach (var t in All)
        {
            // Ækvirektangulær tilnærmelse – rigeligt præcist på Danmarks størrelse
            var dx = (t.Lon - lon) * Math.Cos(lat * Math.PI / 180) * 111.32;
            var dy = (t.Lat - lat) * 110.57;
            var km = Math.Sqrt(dx * dx + dy * dy);
            if (km < bestKm) { bestKm = km; best = t; }
        }
        return bestKm <= maxKm ? best : null;
    }

    /// <summary>Byer i de valgte regioner (alle, hvis ingen er valgt), uden de fravalgte.</summary>
    public static IEnumerable<PostalTown> InRegions(IReadOnlyCollection<string> include, IReadOnlyCollection<string> exclude) =>
        All.Where(t => (include.Count == 0 || (t.Region != null && include.Contains(t.Region))) &&
                       (t.Region == null || !exclude.Contains(t.Region)));

    private static List<PostalTown> Load()
    {
        using var stream = typeof(PostalTowns).Assembly.GetManifestResourceStream("WebMaker.postnumre.json")
            ?? throw new InvalidOperationException("Data/postnumre.json mangler i programmet");
        var rows = JsonSerializer.Deserialize<List<Row>>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? new();
        return rows
            .Select(r => new PostalTown(r.Name, r.PostalCodes, r.Municipality,
                RegionCatalog.FromMunicipality(r.Municipality) ?? RegionCatalog.FromPostalCode(r.PostalCodes.FirstOrDefault()),
                r.Lat, r.Lon))
            .ToList();
    }
}
