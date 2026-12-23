using WebMaker.Api.Data;
using WebMaker.Api.Endpoints;
using WebMaker.Api.Services.Regions;
using Xunit;

namespace WebMaker.Tests;

public class RegionTests
{
    [Theory]
    [InlineData("2100", "Hovedstaden")]   // København Ø
    [InlineData("3700", "Hovedstaden")]   // Rønne
    [InlineData("2670", "Sjælland")]      // Greve
    [InlineData("4000", "Sjælland")]      // Roskilde
    [InlineData("4050", "Hovedstaden")]   // Skibby
    [InlineData("5000", "Syddanmark")]    // Odense
    [InlineData("7100", "Syddanmark")]    // Vejle
    [InlineData("6950", "Midtjylland")]   // Ringkøbing
    [InlineData("8000", "Midtjylland")]   // Aarhus
    [InlineData("7700", "Nordjylland")]   // Thisted
    [InlineData("7800", "Midtjylland")]   // Skive
    [InlineData("7900", "Nordjylland")]   // Nykøbing M
    [InlineData("9000", "Nordjylland")]   // Aalborg
    [InlineData("9632", "Midtjylland")]   // Møldrup
    public void PostalCodeToRegion(string postal, string region) => Assert.Equal(region, RegionCatalog.FromPostalCode(postal));

    [Theory]
    [InlineData("KØBENHAVN", "Hovedstaden")]
    [InlineData("Københavns Kommune", "Hovedstaden")]
    [InlineData("LYNGBY-TAARBÆK", "Hovedstaden")]
    [InlineData("Høje Taastrup Kommune", "Hovedstaden")]
    [InlineData("RINGKØBING-SKJERN", "Midtjylland")]
    [InlineData("Faaborg-Midtfyn", "Syddanmark")]
    [InlineData("AABENRAA", "Syddanmark")]
    [InlineData("Nordfyn", "Syddanmark")]
    [InlineData("Aalborg Kommune", "Nordjylland")]
    public void MunicipalityToRegion(string municipality, string region) => Assert.Equal(region, RegionCatalog.FromMunicipality(municipality));

    [Fact]
    public void HasAll98Municipalities() => Assert.Equal(98, RegionCatalog.All.Sum(r => r.Municipalities.Count(m => m != "Christiansø")));
}

public class FilterTests
{
    private static IQueryable<Business> Data() => new List<Business>
    {
        new() { Id = 1, Name = "Frisør Carl", Category = "frisor", City = "Odense C", Region = "Syddanmark", LeadScore = 90, WebsiteStatus = WebsiteStatus.NoWebsiteFound },
        new() { Id = 2, Name = "Salon Lis", Category = "frisor", City = "Odense M", Region = "Syddanmark", LeadScore = 70, WebsiteStatus = WebsiteStatus.NoWebsiteFound },
        new() { Id = 3, Name = "Pizza Roma", Category = "restaurant", City = "Aarhus C", Region = "Midtjylland", LeadScore = 80, WebsiteStatus = WebsiteStatus.NoWebsiteFound },
        new() { Id = 4, Name = "Jensens El", Category = "elektriker", City = "København K", Region = "Hovedstaden", LeadScore = 60, WebsiteStatus = WebsiteStatus.NoWebsiteFound },
        new() { Id = 5, Name = "Ukendt ApS", Category = "generic", City = null, Region = null, LeadScore = 10, WebsiteStatus = WebsiteStatus.NoWebsiteFound },
    }.AsQueryable();

    private static int[] Ids(BusinessFilter f) => f.Sorted(f.Apply(Data())).Select(b => b.Id).ToArray();

    [Fact] public void IncludeRegions() => Assert.Equal(new[] { 1, 3, 2 }, Ids(new BusinessFilter { Regions = "Syddanmark,Midtjylland" }));
    [Fact] public void ExcludeRegion() => Assert.Equal(new[] { 1, 3, 2, 5 }, Ids(new BusinessFilter { ExcludeRegions = "Hovedstaden" }));
    [Fact] public void IncludeUnknownRegion() => Assert.Equal(new[] { 5 }, Ids(new BusinessFilter { Regions = "Ukendt" }));
    [Fact] public void IncludeCities() => Assert.Equal(new[] { 1, 2 }, Ids(new BusinessFilter { Cities = "Odense C,Odense M" }));
    [Fact] public void ExcludeCities() => Assert.Equal(new[] { 3, 4, 5 }, Ids(new BusinessFilter { ExcludeCities = "Odense C,Odense M" }));
    [Fact] public void IncludeCategories() => Assert.Equal(new[] { 1, 3, 2 }, Ids(new BusinessFilter { Categories = "frisor,restaurant" }));
    [Fact] public void ExcludeCategories() => Assert.Equal(new[] { 3, 4, 5 }, Ids(new BusinessFilter { ExcludeCategories = "frisor" }));
    [Fact] public void Combined() => Assert.Equal(new[] { 1 }, Ids(new BusinessFilter { Regions = "Syddanmark", ExcludeCities = "Odense M", Categories = "frisor" }));
    [Fact] public void SkipDimensionForFacets() => Assert.Equal(4, new BusinessFilter { Regions = "Syddanmark", ExcludeCategories = "generic" }.Apply(Data(), skip: "region").Count());
    [Fact] public void SortByRegion() => Assert.Equal(new[] { 4, 3, 1, 2, 5 }, Ids(new BusinessFilter { Sort = "region" }));
}

/// <summary>Find kunder viser kun virksomheder, hvor det er bekræftet, at de ikke har en hjemmeside.</summary>
public class HideWebsiteFoundTests
{
    private static IQueryable<Business> Data() => new List<Business>
    {
        new() { Id = 1, Name = "Uden side", WebsiteStatus = WebsiteStatus.NoWebsiteFound },
        new() { Id = 2, Name = "Broernes VVS", WebsiteStatus = WebsiteStatus.WebsiteFound },
        new() { Id = 3, Name = "Usikker", WebsiteStatus = WebsiteStatus.Uncertain },
        new() { Id = 5, Name = "Kun Facebook", WebsiteStatus = WebsiteStatus.SocialOnly },
        new() { Id = 6, Name = "Ikke tjekket", WebsiteStatus = WebsiteStatus.NotChecked },
        new() { Id = 4, Name = "Min kunde", WebsiteStatus = WebsiteStatus.WebsiteFound, PipelineStatus = PipelineStatus.Won },
    }.AsQueryable();

    private static int[] Ids(BusinessFilter f) => f.Apply(Data()).Select(b => b.Id).OrderBy(i => i).ToArray();

    [Fact] public void OnlyWithoutWebsite() => Assert.Equal(new[] { 1, 5 }, Ids(new BusinessFilter()));
    [Fact] public void NoWebsiteAtAll() => Assert.Equal(new[] { 1 }, Ids(new BusinessFilter { WebsiteStatus = "NoWebsiteFound" }));
    [Fact] public void WebsiteFoundCanNeverBeShown() => Assert.Equal(new[] { 1, 5 }, Ids(new BusinessFilter { WebsiteStatus = "WebsiteFound,Uncertain" }));
    [Fact] public void NotEvenThroughPipeline() => Assert.Empty(Ids(new BusinessFilter { Pipeline = "Won" }));
}
