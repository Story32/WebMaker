using WebMaker.Api.Services.Regions;
using WebMaker.Api.Services.Sources;

namespace WebMaker.Api.Services.Import;

/// <summary>Hvad "Søg" på Find kunder skal hente fra kilderne, ud fra de valgte regioner, byer og brancher.</summary>
public record FetchPlan(List<ImportRequest> Requests, List<string> Areas, string? Error);

public static class SearchFetchPlanner
{
    /// <summary>Højst så mange områder i én søgning – ellers bliver OSM-forespørgslen for tung til at nå at svare.</summary>
    public const int MaxAreas = 12;

    public static FetchPlan Plan(IReadOnlyList<string> regions, IReadOnlyList<string> cities, IReadOnlyList<string> categories, bool cvrConfigured)
    {
        // Byer → deres kommuner (OSM kender kommuner som områder). Ellers hele regioner.
        var municipalities = cities
            .Select(c => PostalTowns.Get(c)?.Municipality)
            .Where(m => m != null).Select(m => m!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var regionKeys = regions.Where(r => RegionCatalog.Get(r) != null).Select(r => RegionCatalog.Get(r)!.Key).Distinct().ToList();

        List<string> areas = municipalities.Count > 0
            ? municipalities.Select(RegionCatalog.OsmMunicipalityArea).ToList()
            : regionKeys.Select(r => $"Region {r}").ToList();
        if (areas.Count == 0)
            return new FetchPlan(new(), new(), "Vælg en region eller by, så ved jeg hvor der skal søges.");

        var cats = categories.Where(c => c != "generic").Distinct().ToList();
        var catOrAll = cats.Count > 0 ? cats.Cast<string?>().ToList() : new List<string?> { null };
        if (areas.Count > MaxAreas)
            return new FetchPlan(new(), areas, $"Det er {areas.Count} områder. Vælg færre – højst {MaxAreas} ad gangen.");

        // Alt i én OSM-forespørgsel: én tur til serveren i stedet for én pr. område × branche
        var requests = new List<ImportRequest>
        {
            new()
            {
                Source = "osm",
                Osm = areas.Count == 1 && cats.Count <= 1
                    ? new OsmSearchRequest { Area = areas[0], Category = cats.FirstOrDefault(), OnlyWithoutWebsite = true }
                    : new OsmSearchRequest { Areas = areas, Categories = cats, OnlyWithoutWebsite = true },
                CheckWebsites = true,
            }
        };

        if (cvrConfigured)
            foreach (var cat in catOrAll.Where(c => c != null))
                requests.Add(new ImportRequest
                {
                    Source = "cvr",
                    Cvr = new CvrSearchRequest
                    {
                        Category = cat,
                        Regions = municipalities.Count > 0 ? new() : regionKeys,
                        Municipality = municipalities.Count > 0 ? string.Join(", ", municipalities) : null,
                        OnlyWithoutWebsite = true,
                        ExcludeAdProtected = true,
                        MaxResults = 500,
                    },
                    CheckWebsites = true,
                });

        return new FetchPlan(requests, areas, null);
    }
}
