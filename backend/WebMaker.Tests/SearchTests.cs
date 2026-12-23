using System.Diagnostics;
using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using WebMaker.Api.Data;
using WebMaker.Api.Services.Import;
using WebMaker.Api.Services.Regions;
using WebMaker.Api.Services.Sources;
using Xunit;

namespace WebMaker.Tests;

public class PostalTownTests
{
    [Fact]
    public void LoadsAllDanishPostalTowns()
    {
        Assert.InRange(PostalTowns.All.Count, 550, 700);
        Assert.All(PostalTowns.All, t => Assert.NotNull(t.Region));   // hver by har en region
    }

    [Theory]
    [InlineData("Odense C", "Syddanmark", "Odense")]
    [InlineData("Aarhus C", "Midtjylland", "Aarhus")]
    [InlineData("København K", "Hovedstaden", null)]
    [InlineData("Rønne", "Hovedstaden", "Bornholm")]
    [InlineData("Greve", "Sjælland", "Greve")]
    [InlineData("Aalborg", "Nordjylland", "Aalborg")]
    [InlineData("svendborg", "Syddanmark", "Svendborg")]   // store/små bogstaver er ligegyldige
    public void KnowsTownRegionAndMunicipality(string town, string region, string? municipality)
    {
        var t = PostalTowns.Get(town);
        Assert.NotNull(t);
        Assert.Equal(region, t!.Region);
        if (municipality != null) Assert.Equal(municipality, t.Municipality);
    }

    [Fact]
    public void FiltersTownsByRegion()
    {
        var hovedstaden = PostalTowns.InRegions(new[] { "Hovedstaden" }, Array.Empty<string>()).ToList();
        Assert.Contains(hovedstaden, t => t.Name == "Hillerød");
        Assert.DoesNotContain(hovedstaden, t => t.Name == "Odense C");
        var notSyd = PostalTowns.InRegions(Array.Empty<string>(), new[] { "Syddanmark" }).ToList();
        Assert.DoesNotContain(notSyd, t => t.Name == "Odense C");
        Assert.Contains(notSyd, t => t.Name == "Aarhus C");
    }

    [Theory]
    [InlineData("5000", "Odense C")]
    [InlineData("2100", "København Ø")]
    [InlineData("9999", null)]
    [InlineData(null, null)]
    public void FindsTownByPostalCode(string? code, string? town) =>
        Assert.Equal(town, PostalTowns.ByPostalCode(code)?.Name);

    [Fact]
    public void FindsNearestTown()
    {
        Assert.Equal("Svendborg", PostalTowns.Nearest(55.0590, 10.6100)?.Municipality);   // Svendborg centrum
        Assert.Equal("Hovedstaden", PostalTowns.Nearest(55.6761, 12.5683)?.Region);       // Rådhuspladsen
        Assert.Null(PostalTowns.Nearest(52.52, 13.40));                                   // Berlin
    }

    [Theory]
    [InlineData("Svendborg Kommune", "Svendborg")]
    [InlineData("Københavns Kommune", "København")]
    [InlineData("Bornholms Regionskommune", "Bornholm")]
    [InlineData("Region Hovedstaden", null)]
    [InlineData("Odense", null)]
    [InlineData(null, null)]
    public void ReadsMunicipalityFromOsmArea(string? area, string? municipality) =>
        Assert.Equal(municipality, ImportWorker.AreaMunicipality(area));

    [Theory]
    [InlineData("Svendborg", "Svendborg Kommune")]
    [InlineData("København", "Københavns Kommune")]
    [InlineData("Københavns", "Københavns Kommune")]
    [InlineData("Bornholm", "Bornholms Regionskommune")]
    [InlineData("Lyngby-Taarbæk", "Lyngby-Taarbæk Kommune")]
    public void NamesMunicipalitiesLikeOpenStreetMap(string municipality, string expected) =>
        Assert.Equal(expected, RegionCatalog.OsmMunicipalityArea(municipality));
}

public class SearchFetchPlannerTests
{
    [Fact]
    public void RegionAndCategory()
    {
        var p = SearchFetchPlanner.Plan(new[] { "Hovedstaden" }, Array.Empty<string>(), new[] { "elektriker" }, cvrConfigured: false);
        Assert.Null(p.Error);
        var r = Assert.Single(p.Requests);
        Assert.Equal("osm", r.Source);
        Assert.Equal("Region Hovedstaden", r.Osm!.Area);
        Assert.Equal("elektriker", r.Osm.Category);
        Assert.True(r.CheckWebsites);
    }

    [Fact]
    public void CitiesBecomeTheirMunicipalities()
    {
        var p = SearchFetchPlanner.Plan(new[] { "Syddanmark" }, new[] { "Odense C", "Odense M", "Svendborg" }, new[] { "frisor" }, false);
        var r = Assert.Single(p.Requests);
        Assert.Equal(new[] { "Odense Kommune", "Svendborg Kommune" }, r.Osm!.AllAreas().ToArray());
    }

    [Fact]
    public void ManyAreasAndCategoriesBecomeOneRequest()
    {
        // Før: 2 regioner × 4 brancher = 8 forespørgsler i træk (op til flere minutter). Nu: én.
        var p = SearchFetchPlanner.Plan(new[] { "Hovedstaden", "Sjælland" }, Array.Empty<string>(), new[] { "vvs", "tomrer", "maler", "elektriker" }, false);
        Assert.Null(p.Error);
        var r = Assert.Single(p.Requests);
        Assert.Equal(new[] { "Region Hovedstaden", "Region Sjælland" }, r.Osm!.AllAreas().ToArray());
        Assert.Equal(new[] { "vvs", "tomrer", "maler", "elektriker" }, r.Osm.AllCategories().ToArray());
    }

    [Fact]
    public void NeedsAnArea() =>
        Assert.NotNull(SearchFetchPlanner.Plan(Array.Empty<string>(), Array.Empty<string>(), new[] { "frisor" }, false).Error);

    [Fact]
    public void AllRegionsAndSeveralCategoriesIsOneSearch()
    {
        var p = SearchFetchPlanner.Plan(RegionCatalog.Keys, Array.Empty<string>(), new[] { "frisor", "elektriker" }, false);
        Assert.Null(p.Error);
        Assert.Single(p.Requests);
    }

    [Fact]
    public void RefusesTooManyAreas()
    {
        var towns = PostalTowns.All.Select(t => t.Municipality).Distinct().Take(SearchFetchPlanner.MaxAreas + 1)
            .Select(m => PostalTowns.All.First(t => t.Municipality == m).Name).ToList();
        var p = SearchFetchPlanner.Plan(Array.Empty<string>(), towns, new[] { "frisor" }, false);
        Assert.NotNull(p.Error);
        Assert.Empty(p.Requests);
    }

    [Fact]
    public void AddsCvrWhenConfigured()
    {
        var p = SearchFetchPlanner.Plan(Array.Empty<string>(), new[] { "Svendborg" }, new[] { "vvs" }, cvrConfigured: true);
        var cvr = Assert.Single(p.Requests, r => r.Source == "cvr");
        Assert.Equal("vvs", cvr.Cvr!.Category);
        Assert.Equal("Svendborg", cvr.Cvr.Municipality);
    }
}

public class OverpassProblemTests
{
    [Theory]
    [InlineData(200, """{"version":0.6,"elements":[]}""", null)]
    [InlineData(504, "Gateway Timeout", "HTTP 504")]
    [InlineData(200, "<?xml version=\"1.0\"?><html><body>Error: runtime error</body></html>", "svarede med en fejlside i stedet for data")]
    [InlineData(200, "# 502 Gateway Timeout\nThis Overpass API server is currently at capacity.", "svarede med en fejlside i stedet for data")]
    public void DetectsBrokenResponses(int status, string body, string? expected) =>
        Assert.Equal(expected, OverpassClient.Problem(status, body));

    [Fact]
    public void DetectsTimeoutRemark()
    {
        var p = OverpassClient.Problem(200, """{"elements":[],"remark":"runtime error: Query timed out in \"query\" at line 1 after 41 seconds."}""");
        Assert.NotNull(p);
        Assert.Contains("timed out", p);
    }
}

public class OverpassQueryTests
{
    [Fact]
    public void OneAreaKeepsTheSimpleForm()
    {
        var q = OverpassClient.BuildQuery(new OsmSearchRequest { Area = "Odense Kommune", Category = "frisor" });
        Assert.Contains("area[\"name\"=\"Odense Kommune\"][\"boundary\"=\"administrative\"]->.a;", q);
        Assert.Contains("nwr[\"shop\"=\"hairdresser\"][\"name\"][!\"website\"][!\"contact:website\"](area.a);", q);
    }

    [Fact]
    public void CombinesAreasAndCategoriesInOneQuery()
    {
        var q = OverpassClient.BuildQuery(new OsmSearchRequest
        {
            Areas = new() { "Region Hovedstaden", "Region Sjælland" },
            Categories = new() { "vvs", "elektriker" },
        }, 23);
        Assert.StartsWith("[out:json][timeout:23];", q);
        Assert.Contains("area[\"name\"=\"Region Hovedstaden\"]", q);
        Assert.Contains("area[\"name\"=\"Region Sjælland\"]", q);
        Assert.Contains(")->.a;", q);
        Assert.Contains("craft\"=\"plumber", q);
        Assert.Contains("craft\"=\"electrician", q);
    }

    [Fact]
    public void OldSingleJobsStillWork()
    {
        var r = new OsmSearchRequest { Area = "Region Sjælland", Category = "vvs" };
        Assert.Equal(new[] { "Region Sjælland" }, r.AllAreas());
        Assert.Equal(new[] { "vvs" }, r.AllCategories());
    }
}

/// <summary>Alle servere spørges samtidig – det hurtigste brugbare svar vinder, og Søg venter aldrig mere end tidsgrænsen.</summary>
public class OverpassRaceTests
{
    private const string Ok = """{"elements":[{"type":"node","id":1,"lat":55.4,"lon":10.4,"tags":{"name":"Frisør Hansen","shop":"hairdresser"}}]}""";

    private sealed class Servers : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            switch (request.RequestUri!.Host)
            {
                case "slow.test": await Task.Delay(Timeout.Infinite, ct); break;
                case "busy.test": return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("# 502 Gateway Timeout\nThis Overpass API server is currently at capacity.") };
                case "down.test": throw new HttpRequestException("fetch failed");
                case "good.test": await Task.Delay(150, ct); return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Ok, Encoding.UTF8, "application/json") };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    private static async Task<T> With<T>(string[] hosts, TimeSpan deadline, Func<OverpassClient, Task<T>> run)
    {
        var (eps, dl) = (OverpassClient.Endpoints, OverpassClient.InteractiveDeadline);
        OverpassClient.Endpoints = hosts.Select(h => $"https://{h}/api/interpreter").ToArray();
        OverpassClient.InteractiveDeadline = deadline;
        try { return await run(new OverpassClient(new HttpClient(new Servers()), NullLogger<OverpassClient>.Instance)); }
        finally { (OverpassClient.Endpoints, OverpassClient.InteractiveDeadline) = (eps, dl); }
    }

    [Fact]
    public async Task FirstGoodAnswerWinsWithoutWaitingForSlowServers()
    {
        var sw = Stopwatch.StartNew();
        var list = await With(new[] { "slow.test", "busy.test", "down.test", "good.test" }, TimeSpan.FromSeconds(20),
            c => c.SearchAsync(new OsmSearchRequest { Area = "Odense Kommune" }, interactive: true));
        Assert.Equal("Frisør Hansen", Assert.Single(list).Name);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"tog {sw.Elapsed}");
    }

    [Fact]
    public async Task GivesUpAtTheDeadlineWithAClearMessage()
    {
        var sw = Stopwatch.StartNew();
        var ex = await Assert.ThrowsAsync<OverpassUnavailableException>(() =>
            With(new[] { "slow.test", "busy.test" }, TimeSpan.FromMilliseconds(400),
                c => c.SearchAsync(new OsmSearchRequest { Area = "Odense Kommune" }, interactive: true)));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(3), $"tog {sw.Elapsed}");
        Assert.Contains("svarede ikke inden for", ex.Message);
        Assert.Contains("busy.test", ex.Message);
    }
}

public class EnrichTests
{
    [Fact]
    public void SearchesAndBackgroundWorkUseSeparateQueues()
    {
        Assert.False(ImportQueue.IsBackground("osm", new ImportRequest()));
        Assert.False(ImportQueue.IsBackground("cvr", new ImportRequest()));
        Assert.True(ImportQueue.IsBackground("osm", new ImportRequest { Background = true }));
        Assert.True(ImportQueue.IsBackground("enrich", null));
        Assert.True(ImportQueue.IsBackground("check", null));
        Assert.True(ImportQueue.IsBackground("geocode", null));
    }

    [Fact]
    public void OsmBusinessGetsTownAndMunicipalityRightAway()
    {
        // Koordinater midt i Svendborg, ingen adresse i OSM
        var svendborg = PostalTowns.Get("Svendborg")!;
        var raw = new RawBusiness { Name = "Frisør X", Latitude = svendborg.Lat, Longitude = svendborg.Lon };
        ImportWorker.FillApproximatePlace(raw, "Svendborg");
        Assert.Equal("Svendborg", raw.City);
        Assert.Equal("Svendborg", raw.Municipality);
        Assert.Null(raw.PostalCode); // den præcise adresse slås op i baggrunden
    }

    [Fact]
    public void KeepsRealAddressFromOsm()
    {
        var raw = new RawBusiness { Name = "Frisør X", PostalCode = "5700", City = "Svendborg", Latitude = 55.0, Longitude = 10.6 };
        ImportWorker.FillApproximatePlace(raw, null);
        Assert.Equal("Svendborg", raw.City);
        Assert.Null(raw.Municipality);
    }

    [Fact]
    public void DecidesWhatNeedsBackgroundWork()
    {
        Assert.True(ImportWorker.NeedsEnrich(new Business { Name = "a", PostalCode = "5700", WebsiteStatus = WebsiteStatus.NotChecked }, true));
        Assert.False(ImportWorker.NeedsEnrich(new Business { Name = "a", PostalCode = "5700", Latitude = 55, Longitude = 10, WebsiteStatus = WebsiteStatus.WebsiteFound }, true));
        Assert.True(ImportWorker.NeedsEnrich(new Business { Name = "a", Latitude = 55, Longitude = 10, WebsiteStatus = WebsiteStatus.WebsiteFound }, true)); // mangler adresse
        Assert.False(ImportWorker.NeedsEnrich(new Business { Name = "a", PostalCode = "5700", Latitude = 55, Longitude = 10, ExcludedReason = "Forening", WebsiteStatus = WebsiteStatus.NotChecked }, true));
    }
}
