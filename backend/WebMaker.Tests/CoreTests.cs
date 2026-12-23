using System.Text.Json;
using WebMaker.Api;
using WebMaker.Api.Data;
using WebMaker.Api.Services.Categories;
using WebMaker.Api.Services.Commands;
using WebMaker.Api.Services.Financials;
using WebMaker.Api.Services.Pricing;
using WebMaker.Api.Services.Sites;
using WebMaker.Api.Services.Sources;
using WebMaker.Api.Services.WebsiteCheck;
using Xunit;

namespace WebMaker.Tests;

public class CommandParserTests
{
    [Theory]
    [InlineData("lav website til frisør carl", "frisør carl", "frisor", null)]
    [InlineData("Lav en hjemmeside til Pizzeria Roma i Odense", "Pizzeria Roma", "restaurant", "Odense")]
    [InlineData("frisør carl", "frisør carl", "frisor", null)]
    [InlineData("website til Elektriker Jensen ApS", "Elektriker Jensen ApS", "elektriker", null)]
    public void Parses(string text, string name, string category, string? city)
    {
        var p = CommandParser.Parse(text);
        Assert.Equal(name, p.NameQuery);
        Assert.Equal(category, p.CategoryKey);
        Assert.Equal(city, p.City);
    }

    [Fact]
    public void DetectsNewAndAi()
    {
        var p = CommandParser.Parse("lav ny website til tømrer hansen med ai");
        Assert.Equal("tømrer hansen", p.NameQuery);
        Assert.True(p.ForceNew);
        Assert.True(p.UseAi);
    }
}

public class CategoryTests
{
    [Theory]
    [InlineData("960210", "frisor")]
    [InlineData("432100", "elektriker")]
    [InlineData("477810", "butik")]
    [InlineData("999999", "generic")]
    public void MapsIndustryCodes(string code, string key) => Assert.Equal(key, CategoryCatalog.FromIndustryCode(code).Key);

    [Fact]
    public void NoFalsePositiveOnShortKeywords() => Assert.Equal("generic", CategoryCatalog.FromText("Jensens Elinstallation").Key);

    [Theory]
    [InlineData("Frisør Carl ApS", "frisoer-carl")]
    [InlineData("Café & Bar Ø", "cafe-og-bar-oe")]
    public void Slugifies(string name, string slug) => Assert.Equal(slug, CategoryCatalog.Slugify(name));

    [Fact]
    public void DisplayNameStripsLegalSuffix() => Assert.Equal("Frisør Carl", CategoryCatalog.DisplayName("Frisør Carl ApS"));
}

public class WebsiteCheckTests
{
    [Fact]
    public void GuessesDomains()
    {
        var d = WebsiteChecker.GuessDomains("Frisør Carl ApS").ToList();
        Assert.Contains("frisoercarl.dk", d);
        Assert.Contains("frisorcarl.dk", d);
        Assert.Contains("frisor-carl.dk", d);
    }

    [Fact]
    public void FreemailIsNotAWebsite()
    {
        Assert.Null(ContactNormalizer.EmailDomain("carl@gmail.com"));
        Assert.Equal("frisorcarl.dk", ContactNormalizer.EmailDomain("info@frisorcarl.dk"));
    }
}

public class PricingTests
{
    private readonly PriceEstimator _est = new(new PricingOptions());

    [Fact]
    public void SmallHairdresserAroundDefault()
    {
        var e = _est.Estimate(new Business { Name = "Frisør Carl", Category = "frisor", Phone = "12345678", Street = "Vej 1", Employees = 3, WebsiteStatus = WebsiteStatus.NoWebsiteFound, GrossProfit = 900_000, FinancialYear = 2025 });
        Assert.InRange(e.SetupRecommended, 4000, 6000);
        Assert.Equal(500m, e.Monthly);
        Assert.True(e.LeadScore >= 80);
    }

    [Fact]
    public void BiggerCompanyPaysMore()
        => Assert.True(_est.Estimate(new Business { Name = "Byg", Category = "tomrer", Employees = 25, GrossProfit = 8_000_000 }).SetupRecommended > 10000);

    [Fact]
    public void AdProtectedScoresZero()
        => Assert.Equal(0, _est.Estimate(new Business { Name = "X", AdProtected = true, WebsiteStatus = WebsiteStatus.NoWebsiteFound }).LeadScore);
}

public class ParserTests
{
    [Fact]
    public void ParsesXbrl()
    {
        var xml = """
        <xbrli:xbrl xmlns:xbrli="http://www.xbrl.org/2003/instance" xmlns:fsa="http://xbrl.dcca.dk/fsa">
         <xbrli:context id="c1"><xbrli:entity><xbrli:identifier scheme="x">1</xbrli:identifier></xbrli:entity><xbrli:period><xbrli:startDate>2024-01-01</xbrli:startDate><xbrli:endDate>2024-12-31</xbrli:endDate></xbrli:period></xbrli:context>
         <xbrli:context id="c0"><xbrli:entity><xbrli:identifier scheme="x">1</xbrli:identifier></xbrli:entity><xbrli:period><xbrli:startDate>2023-01-01</xbrli:startDate><xbrli:endDate>2023-12-31</xbrli:endDate></xbrli:period></xbrli:context>
         <xbrli:context id="i1"><xbrli:entity><xbrli:identifier scheme="x">1</xbrli:identifier></xbrli:entity><xbrli:period><xbrli:instant>2024-12-31</xbrli:instant></xbrli:period></xbrli:context>
         <fsa:GrossProfitLoss contextRef="c1" unitRef="DKK" decimals="0">1234567</fsa:GrossProfitLoss>
         <fsa:GrossProfitLoss contextRef="c0" unitRef="DKK" decimals="0">999</fsa:GrossProfitLoss>
         <fsa:ProfitLoss contextRef="c1" unitRef="DKK" decimals="0">-25000</fsa:ProfitLoss>
         <fsa:Equity contextRef="i1" unitRef="DKK" decimals="0">310000</fsa:Equity>
        </xbrli:xbrl>
        """;
        var f = XbrlParser.Parse(xml)!;
        Assert.Equal(2024, f.Year);
        Assert.Equal(1234567m, f.GrossProfit);
        Assert.Equal(-25000m, f.NetProfit);
        Assert.Equal(310000m, f.Equity);
    }

    [Fact]
    public void ParsesCsvWithDanishHeaders()
    {
        var rows = CsvImporter.Parse("navn;telefon;hjemmeside;postnr;by;branchekode\n\"Frisør Carl ApS\";12345678;;5000;Odense C;960210\nPizza Roma;+4587654321;https://facebook.com/pizzaroma;8000;Aarhus;561010\n");
        Assert.Equal(2, rows.Count);
        Assert.Equal("frisor", rows[0].Category);
        Assert.Equal("12 34 56 78", rows[0].Phone);
        Assert.NotNull(rows[1].FacebookUrl);
        Assert.Null(rows[1].Website);
    }

    [Fact]
    public void MapsCvrRecord()
    {
        var json = """{"cvrNummer":12345678,"telefonNummer":[{"kontaktoplysning":"12345678","hemmelig":false,"periode":{"gyldigTil":null}}],"virksomhedMetadata":{"nyesteNavn":{"navn":"FRISØR CARL APS"},"nyesteHovedbranche":{"branchekode":"960210","branchetekst":"Frisørsaloner"},"nyesteBeliggenhedsadresse":{"vejnavn":"VESTERGADE","husnummerFra":12,"postnummer":5000,"postdistrikt":"ODENSE C"},"nyesteKvartalsbeskaeftigelse":{"antalAnsatte":3}}}""";
        var r = CvrClient.Map(JsonDocument.Parse(json).RootElement)!;
        Assert.Equal("Frisør Carl ApS", r.Name);
        Assert.Equal("Vestergade 12", r.Street);
        Assert.Equal(3, r.Employees);
        Assert.Equal("frisor", r.Category);
    }

    [Fact]
    public void FormatsOpeningHours()
        => Assert.Equal(new[] { "Tirsdag–fredag: 09:00–17:30", "Lørdag: 09:00–13:00" }, OpeningHoursFormatter.Format("Tu-Fr 09:00-17:30; Sa 09:00-13:00"));
}

public class SiteTests
{
    [Fact]
    public void RendersCompletePage()
    {
        var b = new Business { Name = "Frisør Carl ApS", Category = "frisor", Phone = "12 34 56 78", Street = "Vestergade 12", PostalCode = "5000", City = "Odense C" };
        var c = SiteBuilder.BuildFromTemplate(b);
        var html = SiteRenderer.Render(c, new RenderContext("frisoer-carl", SiteStatus.Draft, "https://x.dk", "Sælger", "WebMaker", null));
        Assert.Contains("<h1>Klip, farve og styling i Odense C</h1>", html);
        Assert.Contains("tel:+4512345678", html);
        Assert.Contains("noindex", html);
        Assert.Contains("action=\"/s/frisoer-carl/contact\"", html);
    }

    [Fact]
    public void EscapesHtml()
    {
        var c = SiteBuilder.BuildFromTemplate(new Business { Name = "<script>alert(1)</script>", Category = "generic" });
        var html = SiteRenderer.Render(c, new RenderContext("x", SiteStatus.Live, "https://x.dk", "S", "", null));
        Assert.DoesNotContain("<script>alert", html);
    }
}
