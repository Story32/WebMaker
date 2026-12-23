using System.Net;
using Microsoft.Extensions.Options;
using WebMaker.Api;
using WebMaker.Api.Data;
using WebMaker.Api.Services.Sources;
using WebMaker.Api.Services.WebsiteCheck;
using Xunit;

namespace WebMaker.Tests;

public class NameNormalizerTests
{
    [Theory]
    [InlineData("Frisør Café", "frisoer cafe")]
    [InlineData("Bäckerei Müller", "baeckerei muller")]
    [InlineData("Tømrer & Snedker", "toemrer og snedker")]
    public void FoldsDanishAndForeignCharacters(string input, string expected) => Assert.Equal(expected, NameNormalizer.Fold(input));

    [Theory]
    [InlineData("A/B Parkalléen", "andelsboligforeningen Parkalléen")]
    [InlineData("E/F Strandvejen 12", "ejerforeningen Strandvejen 12")]
    [InlineData("Frisør Carl ApS", "Frisør Carl")]
    [InlineData("Tømrer Hansen v/ Hans Hansen", "Tømrer Hansen")]
    [InlineData("Skt. Clemens Bageri A/S", "sankt Clemens Bageri")]
    public void CleansAbbreviationsAndLegalForms(string input, string expected) => Assert.Equal(expected, NameNormalizer.Clean(input));

    [Fact]
    public void StoreIsNotExpandedToSankt() => Assert.Equal("St. Kongensgade Kaffebar", NameNormalizer.Clean("St. Kongensgade Kaffebar"));

    [Theory]
    [InlineData("paekalleen", "parkalleen", true)]   // stavefejl i OpenStreetMap
    [InlineData("koebenhavn", "kobenhavn", true)]    // ø skrevet som oe eller o
    [InlineData("aabenraa", "abenra", true)]         // å skrevet som aa eller a
    [InlineData("carl", "karl", false)]              // korte ord skal være ens
    [InlineData("bager", "maler", false)]
    public void ToleratesSpellingVariants(string a, string b, bool expected) => Assert.Equal(expected, NameNormalizer.TokenMatches(a, b));

    [Fact]
    public void SimilarityIgnoresLegalFormAndAbbreviations()
    {
        Assert.True(NameNormalizer.Similarity("A/B Paekalléen", "ANDELSBOLIGFORENINGEN PARKALLEEN") >= 0.85);
        Assert.True(NameNormalizer.Similarity("Frisør Carl ApS", "FRISOER CARL") >= 0.85);
        Assert.True(NameNormalizer.Similarity("Frisør Carl", "Pizzeria Roma") < 0.5);
    }

    [Fact]
    public void GuessesDomainsIncludingOrganisationPrefix()
    {
        var d = NameNormalizer.DomainGuesses("A/B Parkalléen");
        Assert.Contains("parkalleen.dk", d);
        Assert.Contains("abparkalleen.dk", d);
        Assert.DoesNotContain(d, x => x.Contains("andelsbolig"));
    }

    [Fact]
    public void GuessesDomainsWithAccentsTransliterated() => Assert.Contains("cafeboulevarden.dk", NameNormalizer.DomainGuesses("Café Boulevarden"));

    [Fact]
    public void SearchVariantsExpandAbbreviations()
    {
        var v = NameNormalizer.SearchVariants("A/B Paekalléen");
        Assert.Equal("A/B Paekalléen", v[0]);
        Assert.Contains("Andelsboligforeningen Paekalléen", v);
        Assert.Contains("paekalleen", v);
    }

    [Theory]
    [InlineData("Sifs Plads 7, 2. th", "sifs plads", "7")]
    [InlineData("Sifs Plads", "sifs plads", null)]
    [InlineData("Nørregade 12B", "noerregade", "12b")]
    public void SplitsStreet(string input, string street, string? number)
    {
        var (s, n) = NameNormalizer.SplitStreet(input);
        Assert.Equal(street, s);
        Assert.Equal(number, n);
    }
}

public class LeadExclusionTests
{
    private readonly LeadExclusion _rules = new(new ExclusionOptions());

    [Theory]
    [InlineData("A/B Paekalléen")]
    [InlineData("A.B. Solgården")]
    [InlineData("E/F Strandvejen 12")]
    [InlineData("Andelsboligforeningen Parkalleen")]
    [InlineData("Ejerforeningen Nørrebrogade 4")]
    [InlineData("Grundejerforeningen Solsikken")]
    [InlineData("Haveforeningen Fremtiden")]
    [InlineData("Svendborg Kommune")]
    public void ExcludesAssociationsAndAuthorities(string name) => Assert.NotNull(_rules.Evaluate(name, null, null, null));

    [Theory]
    [InlineData("Frisør Carl ApS")]
    [InlineData("AB Catering ApS")]       // "AB" uden skråstreg er ikke en andelsboligforening
    [InlineData("Kommunens Rengøring")]   // kun hele ordet "kommune"
    [InlineData("Elektriker Jensen")]
    public void KeepsRealBusinesses(string name) => Assert.Null(_rules.Evaluate(name, null, null, null));

    [Fact]
    public void ExcludesOnActualIndustryFromCvr()
    {
        // OSM kaldte den "elektriker", men CVR siger udlejning af andelsboliger
        Assert.Equal("Branche: udlejning af private andelsboliger", _rules.Evaluate("Parkalleen", "682020", "Udlejning af private andelsboliger", "Forening"));
        Assert.NotNull(_rules.Evaluate("Noget", null, null, "Kommune"));
    }

    [Fact]
    public void RulesAreConfigurable()
    {
        var custom = new LeadExclusion(new ExclusionOptions { NameRules = new() { new ExclusionRule("pizza", "Ingen pizzeriaer") }, IndustryCodes = new() });
        Assert.Equal("Ingen pizzeriaer", custom.Evaluate("Pizza Roma", null, null, null));
        Assert.Null(custom.Evaluate("A/B Parkalléen", null, null, null)); // standardreglerne er erstattet
        Assert.Null(custom.Evaluate("X", "682020", null, null));
        Assert.Null(new LeadExclusion(new ExclusionOptions { Enabled = false }).Evaluate("A/B Parkalléen", null, null, null));
    }

    [Fact]
    public void ManualIncludeOverrides()
        => Assert.Null(_rules.Evaluate(new Business { Name = "A/B Parkalléen", ManualInclude = true }));
}

public class DnsTests
{
    [Fact]
    public void ParsesNxDomain() => Assert.Equal(DnsOutcome.NxDomain, DohResolver.Parse("""{"Status":3,"Answer":[]}""").Outcome);

    [Fact]
    public void ParsesARecords()
    {
        var r = DohResolver.Parse("""{"Status":0,"Answer":[{"name":"parkalleen.dk","type":5,"data":"x.example."},{"name":"x.example","type":1,"data":"185.10.10.10"}]}""");
        Assert.Equal(DnsOutcome.Exists, r.Outcome);
        Assert.Equal(IPAddress.Parse("185.10.10.10"), r.Addresses.Single());
    }

    [Fact]
    public void ParsesNoRecords() => Assert.Equal(DnsOutcome.NoRecords, DohResolver.Parse("""{"Status":0}""").Outcome);

    [Fact]
    public void ParsesServFailAsError()
    {
        var r = DohResolver.Parse("""{"Status":2}""");
        Assert.Equal(DnsOutcome.Error, r.Outcome);
        Assert.True(r.IsFailure);
    }

    [Fact]
    public async Task TimeoutIsNotNxDomain()
    {
        var resolver = new DohResolver(new HandlerFactory(new SlowHandler()), Options.Create(new WebMakerOptions
        {
            Verification = { DohServers = new() { "https://doh.test/dns-query" } }
        }));
        var r = await resolver.ResolveAsync("timeout-test-" + Guid.NewGuid().ToString("N") + ".dk");
        Assert.Equal(DnsOutcome.Timeout, r.Outcome);
        Assert.True(r.IsFailure);
    }

    [Fact]
    public async Task HttpErrorFromDohIsError()
    {
        var resolver = new DohResolver(new HandlerFactory(new StatusHandler(HttpStatusCode.BadGateway)), Options.Create(new WebMakerOptions
        {
            Verification = { DohServers = new() { "https://doh.test/dns-query" } }
        }));
        var r = await resolver.ResolveAsync("error-test-" + Guid.NewGuid().ToString("N") + ".dk");
        Assert.Equal(DnsOutcome.Error, r.Outcome);
    }

    private sealed class HandlerFactory(HttpMessageHandler h) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(h, disposeHandler: false);
    }

    private sealed class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed class StatusHandler(HttpStatusCode code) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(new HttpResponseMessage(code));
    }
}

public class PageAnalyzerTests
{
    private const string ParkalleenHtml = """
        <html><head><title>A/B Parkalléen &#8211; Sifs Plads 7, 2100 København Ø</title><script>var x = "12 34 56 78";</script></head>
        <body><h1>Velkommen til A/B Parkalléen</h1><p>Foreningen består af 120 lejligheder.</p>
        <footer>A/B Parkalléen<br>Sifs Plads 7<br>2100 København Ø</footer></body></html>
        """;

    [Fact]
    public void ExtractsAddressTitleAndIgnoresScripts()
    {
        var f = PageAnalyzer.Analyze(ParkalleenHtml);
        Assert.Contains("A/B Parkalléen", f.Title);
        var a = Assert.Single(f.Addresses);
        Assert.Equal("Sifs Plads", a.Street);
        Assert.Equal("7", a.Number);
        Assert.Equal("2100", a.PostalCode);
        Assert.StartsWith("København", a.City);
        Assert.DoesNotContain("12345678", f.Phones); // stod kun i et script
        Assert.Null(f.ParkedReason);
    }

    [Fact]
    public void ExtractsPhoneCvrEmailAndSocialLinks()
    {
        var f = PageAnalyzer.Analyze("""
            <p>Ring på <a href="tel:+4535858374">35 85 83 74</a> · CVR-nr.: 20 43 18 30 · <a href="mailto:info@parkalleen.dk">skriv</a></p>
            <a href="https://www.facebook.com/parkalleen">Facebook</a>
            """);
        Assert.Contains("35858374", f.Phones);
        Assert.Contains("20431830", f.Cvrs);
        Assert.Contains("info@parkalleen.dk", f.Emails);
        Assert.Single(f.SocialLinks);
    }

    [Theory]
    [InlineData("<html><body><h1>This domain is for sale!</h1><p>Make an offer</p></body></html>", null)]
    [InlineData("<html><body><h1>Welcome to nginx!</h1></body></html>", null)]
    [InlineData("<html><body>Hej</body></html>", "www.sedo.com")]
    [InlineData("<html><body><p>Hjemmesiden er under opbygning</p></body></html>", null)]
    public void DetectsParkedAndDefaultPages(string html, string? host) => Assert.NotNull(PageAnalyzer.Analyze(html, host).ParkedReason);

    [Fact]
    public void RealPageMentioningComingSoonIsNotParked()
    {
        var html = "<html><body>" + string.Concat(Enumerable.Repeat("<p>Vi er en lokal frisør i Odense med mange års erfaring. </p>", 80)) + "<p>Ny butik kommer snart!</p></body></html>";
        Assert.Null(PageAnalyzer.Analyze(html).ParkedReason);
    }

    [Fact]
    public void TrimsLeadingTextFromStreet() => Assert.Equal("Sifs Plads", PageAnalyzer.TrimStreet("Kontakt os på Sifs Plads"));
}

public class UrlClassifierTests
{
    [Theory]
    [InlineData("https://www.facebook.com/parkalleen", UrlKind.Social)]
    [InlineData("https://instagram.com/frisorcarl", UrlKind.Social)]
    [InlineData("https://abparkalleen.probo.dk/", UrlKind.Platform)]
    [InlineData("https://www.planway.com/frisor-carl", UrlKind.Platform)]
    [InlineData("https://www.krak.dk/frisør-carl/123", UrlKind.Directory)]
    [InlineData("https://www.proff.dk/firma/x", UrlKind.Directory)]
    [InlineData("https://frisorcarl.wixsite.com/salon", UrlKind.HostedSite)]
    [InlineData("https://www.parkalleen.dk/", UrlKind.Official)]
    public void Classifies(string url, UrlKind kind) => Assert.Equal(kind, UrlClassifier.Classify(url));

    [Fact]
    public void RegistrableDomain() => Assert.Equal("probo.dk", UrlClassifier.RegistrableDomain("abparkalleen.probo.dk"));
}

public class MatchScorerTests
{
    private static Business Carl => new()
    {
        Name = "Frisør Carl ApS", Phone = "66 12 34 56", Street = "Vestergade 10", PostalCode = "5000", City = "Odense C",
        Latitude = 55.3959, Longitude = 10.3833,
    };

    [Fact]
    public void NameAloneIsNeverVerified()
    {
        var f = PageAnalyzer.Analyze("<title>Frisør Carl</title><h1>Frisør Carl</h1><p>Velkommen hos Frisør Carl – din frisør.</p>");
        var m = MatchScorer.Score(Carl, f, "frisorcarl.dk", null);
        Assert.NotEqual(MatchVerdict.Verified, m.Verdict);
        Assert.False(m.StrongMatch);
    }

    [Fact]
    public void PhoneAndNameVerify()
    {
        var f = PageAnalyzer.Analyze("<title>Frisør Carl</title><p>Ring 66 12 34 56</p>");
        var m = MatchScorer.Score(Carl, f, "frisorcarl.dk", null);
        Assert.Equal(MatchVerdict.Verified, m.Verdict);
        Assert.Contains(m.Signals, s => s.Contains("telefonnummer"));
    }

    [Fact]
    public void SameNameDifferentCityIsRejected()
    {
        // En anden "Frisør Carl" i Aalborg – andet telefonnummer og anden adresse
        var f = PageAnalyzer.Analyze("<title>Frisør Carl</title><p>Frisør Carl, Boulevarden 5, 9000 Aalborg. Tlf. 98 76 54 32</p>");
        var m = MatchScorer.Score(Carl, f, "frisorcarl.dk", 105);
        Assert.Equal(MatchVerdict.Rejected, m.Verdict);
        Assert.NotNull(m.Conflict);
    }

    [Fact]
    public void DifferentCvrIsConflict()
    {
        var b = Carl;
        b.Cvr = "11111111";
        var f = PageAnalyzer.Analyze("<title>Frisør Carl</title><p>CVR 22222222</p>");
        Assert.Equal(MatchVerdict.Rejected, MatchScorer.Score(b, f, "frisorcarl.dk", null).Verdict);
    }

    [Fact]
    public void Distance() => Assert.InRange(MatchScorer.DistanceKm(55.7030514, 12.558042, 55.7030610, 12.5580080), 0.001, 0.005);
}

public class CvrMatcherTests
{
    private static Business Osm => new() { Name = "Frisør Carl", PostalCode = "5000", Phone = "66 12 34 56", Street = "Vestergade 10" };

    [Fact]
    public void AcceptsWhenNameAndPostalCodeMatch()
    {
        var m = CvrMatcher.Evaluate(Osm, new RawBusiness { Name = "FRISØR CARL ApS", Cvr = "12345678", PostalCode = "5000" });
        Assert.True(m.Accepted);
    }

    [Fact]
    public void RejectsSameNameElsewhere()
    {
        var m = CvrMatcher.Evaluate(Osm, new RawBusiness { Name = "Frisør Carl", Cvr = "87654321", PostalCode = "9000", Street = "Boulevarden 5" });
        Assert.False(m.Accepted);
    }

    [Fact]
    public void RejectsDifferentName()
        => Assert.False(CvrMatcher.Evaluate(Osm, new RawBusiness { Name = "Carls Cykler", PostalCode = "5000" }).Accepted);
}

/// <summary>Hele motoren med falske DNS-, side-, søge- og geo-tjenester.</summary>
public class WebsiteCheckerTests
{
    private const string ParkalleenHtml = """
        <html><head><title>A/B Parkalléen &#8211; Sifs Plads 7, 2100 København Ø</title></head>
        <body><h1>A/B Parkalléen</h1><p>Velkommen til foreningens hjemmeside. Her finder du nyt fra bestyrelsen, vedtægter og referater.</p>
        <footer>A/B Parkalléen · Sifs Plads 7 · 2100 København Ø</footer></body></html>
        """;

    /// <summary>OSM-registreringen: stavefejl i navnet, ingen husnummer, postnummer 2200 (fra omvendt geokodning).</summary>
    private static Business Paekalleen(bool include) => new()
    {
        Id = 8, Name = "A/B Paekalléen", Street = "Sifs Plads", PostalCode = "2200", City = "København N", Phone = "35 85 83 74",
        Latitude = 55.7030514, Longitude = 12.558042, Category = "elektriker", Source = "osm", ManualInclude = include,
    };

    private static WebsiteChecker Checker(FakeWeb web, FakeSearch? search = null, FakeGeo? geo = null, Action<VerificationOptions>? configure = null)
    {
        var opt = new WebMakerOptions();
        opt.Verification.CvrMatch = false;
        configure?.Invoke(opt.Verification);
        return new WebsiteChecker(web, web, search ?? FakeSearch.None, geo, null, new LeadExclusion(opt.Verification.Exclusion), Options.Create(opt));
    }

    [Fact]
    public async Task ExcludedAssociationIsNotChecked()
    {
        var web = new FakeWeb().Site("parkalleen.dk", ParkalleenHtml);
        var r = await Checker(web).CheckAsync(Paekalleen(include: false));
        Assert.Equal(WebsiteStatus.NotChecked, r.Status);
        Assert.Equal("Andelsboligforening (A/B)", r.ExcludedReason);
        Assert.Empty(web.Requests); // ingen netværkskald
    }

    [Fact]
    public async Task FindsMisspelledBusinessViaSearchAndVerifiesByLocation()
    {
        var web = new FakeWeb().Site("parkalleen.dk", ParkalleenHtml);
        var search = new FakeSearch(q => q.Contains("35 85 83 74") || q.Contains("Sifs Plads")
            ? new[] { new SearchHit("https://www.parkalleen.dk/", "A/B Parkalléen", "Sifs Plads 7"), new SearchHit("https://abparkalleen.probo.dk/", "A/B Parkalléen – beboerportal", "") }
            : Array.Empty<SearchHit>());
        var geo = new FakeGeo((55.7030610, 12.5580080)); // Sifs Plads 7 ligger ~3 m fra OSM-punktet

        var r = await Checker(web, search, geo).CheckAsync(Paekalleen(include: true));

        Assert.Equal(WebsiteStatus.WebsiteFound, r.Status);
        Assert.Contains("parkalleen.dk", r.Url);
        Assert.True(r.Score >= 60);
        Assert.Equal("Done", r.Evidence.WebSearch);
        Assert.Contains(r.Evidence.Domains, d => d.Domain == "paekalleen.dk" && d.Dns.Contains("NXDOMAIN"));
        var c = Assert.Single(r.Evidence.Candidates, c => c.Verdict == "Verificeret");
        Assert.Contains(c.Signals, s => s.Contains("fra virksomhedens placering"));
        Assert.Contains(r.Evidence.SocialProfiles, p => p.Contains("probo.dk")); // beboerportalen er en platform, ikke hjemmesiden
    }

    [Fact]
    public async Task MisspelledNameWithoutLocationProofIsOnlyUncertain()
    {
        var web = new FakeWeb().Site("parkalleen.dk", ParkalleenHtml);
        var search = new FakeSearch(_ => new[] { new SearchHit("https://www.parkalleen.dk/", "A/B Parkalléen", "") });
        var r = await Checker(web, search, geo: null).CheckAsync(Paekalleen(include: true));
        Assert.Equal(WebsiteStatus.Uncertain, r.Status); // navn + vejnavn, men intet entydigt match
        Assert.Contains("parkalleen.dk", r.Url);
    }

    [Fact]
    public async Task KnownWebsiteThatRespondsIsFound()
    {
        var web = new FakeWeb().Site("frisorcarl.dk", "<title>Frisør Carl</title><p>Klip og farve i Odense. Ring 66 12 34 56.</p>");
        var b = new Business { Name = "Frisør Carl", Website = "https://frisorcarl.dk", Phone = "66 12 34 56", PostalCode = "5000" };
        var r = await Checker(web).CheckAsync(b);
        Assert.Equal(WebsiteStatus.WebsiteFound, r.Status);
    }

    [Fact]
    public async Task ParkedKnownDomainIsBroken()
    {
        var web = new FakeWeb().Site("frisorcarl.dk", "<html><body><h1>Dette domæne er til salg</h1></body></html>");
        var r = await Checker(web, FakeSearch.Empty).CheckAsync(new Business { Name = "Frisør Carl", Website = "https://frisorcarl.dk" });
        Assert.Equal(WebsiteStatus.BrokenWebsite, r.Status);
        Assert.Contains("til salg", r.Note);
    }

    [Fact]
    public async Task ParkedGuessedDomainIsNotAWebsite()
    {
        var web = new FakeWeb().Site("frisorcarl.dk", "<html><body><p>This domain is for sale</p></body></html>");
        var r = await Checker(web, FakeSearch.Empty).CheckAsync(new Business { Name = "Frisør Carl", Cvr = "12345678", Phone = "66 12 34 56", PostalCode = "5000", City = "Odense C" });
        Assert.Equal(WebsiteStatus.NoWebsiteFound, r.Status);
        Assert.Contains(r.Evidence.Candidates, c => c.Parked != null);
    }

    [Fact]
    public async Task ExistingDomainWithNameOnlyIsUncertain()
    {
        // Domænet findes og nævner navnet – men intet telefonnummer, CVR eller adresse der passer
        var web = new FakeWeb().Site("frisorcarl.dk", "<title>Frisør Carl</title><p>Velkommen hos Frisør Carl. Vi glæder os til at se dig i salonen.</p>");
        var r = await Checker(web, FakeSearch.Empty).CheckAsync(new Business { Name = "Frisør Carl", Phone = "66 12 34 56", PostalCode = "5000" });
        Assert.Equal(WebsiteStatus.Uncertain, r.Status);
    }

    [Fact]
    public async Task GuessedDomainWithMatchingPhoneIsFound()
    {
        var web = new FakeWeb().Site("frisorcarl.dk", "<title>Frisør Carl</title><p>Ring på 66 12 34 56</p>");
        var r = await Checker(web).CheckAsync(new Business { Name = "Frisør Carl ApS", Phone = "66 12 34 56" });
        Assert.Equal(WebsiteStatus.WebsiteFound, r.Status);
        Assert.Equal("NotNeeded", r.Evidence.WebSearch);
    }

    [Fact]
    public async Task SameNameInAnotherCityIsNotTheirWebsite()
    {
        var web = new FakeWeb().Site("frisorcarl.dk", "<title>Frisør Carl</title><p>Frisør Carl, Boulevarden 5, 9000 Aalborg. Tlf. 98 76 54 32</p>");
        var b = new Business { Name = "Frisør Carl", Cvr = "12345678", Phone = "66 12 34 56", Street = "Vestergade 10", PostalCode = "5000", City = "Odense C", Latitude = 55.3959, Longitude = 10.3833 };
        var r = await Checker(web, FakeSearch.Empty, new FakeGeo((57.048, 9.919))).CheckAsync(b);
        Assert.Equal(WebsiteStatus.NoWebsiteFound, r.Status);
        Assert.Contains(r.Evidence.Candidates, c => c.Verdict.Contains("anden virksomhed"));
    }

    [Fact]
    public async Task MissingApiKeyIsUncertainNotNoWebsite()
    {
        var r = await Checker(new FakeWeb(), FakeSearch.None).CheckAsync(new Business { Name = "Tømrer Hansen", City = "Svendborg" });
        Assert.Equal(WebsiteStatus.Uncertain, r.Status);
        Assert.Equal("NotConfigured", r.Evidence.WebSearch);
        Assert.Contains("Websøgning ikke udført", r.Note);
    }

    [Fact]
    public async Task MissingApiKeyCanBeAllowedByConfig()
    {
        var r = await Checker(new FakeWeb(), FakeSearch.None, configure: o => { o.RequireWebSearchForNoWebsite = false; o.StrictNoWebsite = false; })
            .CheckAsync(new Business { Name = "Tømrer Hansen", City = "Svendborg" });
        Assert.Equal(WebsiteStatus.NoWebsiteFound, r.Status);
    }

    [Fact]
    public async Task BudgetExhaustedIsUncertain()
    {
        var search = new FakeSearch(_ => Array.Empty<SearchHit>()) { Status = SearchStatus.BudgetExhausted };
        var r = await Checker(new FakeWeb(), search).CheckAsync(new Business { Name = "Tømrer Hansen" });
        Assert.Equal(WebsiteStatus.Uncertain, r.Status);
        Assert.Equal("BudgetExhausted", r.Evidence.WebSearch);
    }

    [Fact]
    public async Task SearchNetworkErrorIsCheckFailed()
    {
        var search = new FakeSearch(_ => Array.Empty<SearchHit>()) { Status = SearchStatus.Failed };
        var r = await Checker(new FakeWeb(), search).CheckAsync(new Business { Name = "Tømrer Hansen" });
        Assert.Equal(WebsiteStatus.CheckFailed, r.Status);
        Assert.Equal("Failed", r.Evidence.WebSearch);
    }

    [Fact]
    public async Task DnsFailuresWithoutSearchAreCheckFailed()
    {
        var web = new FakeWeb { DnsAlways = DnsOutcome.Timeout };
        var r = await Checker(web, FakeSearch.None).CheckAsync(new Business { Name = "Tømrer Hansen" });
        Assert.Equal(WebsiteStatus.CheckFailed, r.Status);
        Assert.All(r.Evidence.Domains, d => Assert.Equal("DNS-timeout", d.Dns));
    }

    [Fact]
    public async Task SocialProfileOnlyIsSocialOnly()
    {
        var search = new FakeSearch(_ => new[] { new SearchHit("https://www.facebook.com/tomrerhansen", "Tømrer Hansen | Facebook", "Tømrer i Svendborg") });
        var r = await Checker(new FakeWeb(), search).CheckAsync(new Business { Name = "Tømrer Hansen", Cvr = "12345678", Phone = "62 21 11 11", City = "Svendborg" });
        Assert.Equal(WebsiteStatus.SocialOnly, r.Status);
        Assert.Contains(r.Evidence.SocialProfiles, p => p.Contains("facebook.com"));
    }

    [Fact]
    public async Task DirectoryResultsAreIgnored()
    {
        var web = new FakeWeb().Site("krak.dk", "<title>Tømrer Hansen – Krak</title><p>Tømrer Hansen, tlf 62 21 11 11</p>");
        var search = new FakeSearch(_ => new[] { new SearchHit("https://www.krak.dk/tomrer-hansen", "Tømrer Hansen", "") });
        var r = await Checker(web, search).CheckAsync(new Business { Name = "Tømrer Hansen", Cvr = "12345678", Phone = "62 21 11 11", City = "Svendborg" });
        Assert.Equal(WebsiteStatus.NoWebsiteFound, r.Status);
        Assert.DoesNotContain(web.Requests, u => u.Contains("krak"));
    }

    [Fact]
    public async Task KnownDomainForwardingToFacebookIsSocialOnly()
    {
        var web = new FakeWeb().Redirect("tomrerhansen.dk", "https://www.facebook.com/tomrerhansen").Site("facebook.com", "<title>Facebook</title>");
        var r = await Checker(web, FakeSearch.Empty).CheckAsync(new Business { Name = "Tømrer Hansen", Cvr = "12345678", Phone = "62 21 11 11", Website = "https://tomrerhansen.dk" });
        Assert.Equal(WebsiteStatus.SocialOnly, r.Status);
    }

    // --- "Ingen hjemmeside" kun med fuld sikkerhed ---
    private static Business Sure => new() { Name = "Tømrer Hansen", Cvr = "12345678", Phone = "62 21 11 11", Street = "Toldbodvej 3", PostalCode = "5700", City = "Svendborg" };

    [Fact]
    public async Task FullyCheckedIsNoWebsite()
    {
        var search = FakeSearch.Empty;
        var r = await Checker(new FakeWeb(), search).CheckAsync(Sure);
        Assert.Equal(WebsiteStatus.NoWebsiteFound, r.Status);
        Assert.True(search.Queries.Count >= 2);
    }

    [Fact]
    public async Task NotFoundInCvrIsUncertain()
    {
        var b = Sure; b.Cvr = null;
        var r = await Checker(new FakeWeb(), FakeSearch.Empty).CheckAsync(b);
        Assert.Equal(WebsiteStatus.Uncertain, r.Status);
        Assert.Contains("Ikke fundet i CVR", r.Note);
    }

    [Fact]
    public async Task OnlyOneSearchPossibleIsUncertain()
    {
        // Intet telefonnummer og ingen adresse: kun én søgning (navn + by) – ikke nok til et sikkert svar
        var r = await Checker(new FakeWeb(), FakeSearch.Empty).CheckAsync(new Business { Name = "Tømrer Hansen", Cvr = "12345678", City = "Svendborg" });
        Assert.Equal(WebsiteStatus.Uncertain, r.Status);
        Assert.Contains("Kun 1 websøgning mulig", r.Note);
    }

    [Fact]
    public async Task OneFailedSearchIsUncertain()
    {
        var search = new FakeSearch(_ => Array.Empty<SearchHit>()) { FailWhen = q => q.StartsWith('"') }; // telefonsøgningen fejler
        var r = await Checker(new FakeWeb(), search).CheckAsync(Sure);
        Assert.Equal(WebsiteStatus.Uncertain, r.Status);
        Assert.Contains("websøgninger blev gennemført", r.Note);
    }

    [Fact]
    public async Task FailedDnsLookupIsUncertain()
    {
        var web = new FakeWeb { DnsAlways = DnsOutcome.Timeout };
        var r = await Checker(web, FakeSearch.Empty).CheckAsync(Sure);
        Assert.Equal(WebsiteStatus.Uncertain, r.Status);
        Assert.Contains("DNS-opslag fejlede", r.Note);
    }

    [Fact]
    public async Task OfficialSitePreferredOverPlatform()
    {
        var web = new FakeWeb().Site("hansenbyg.dk", "<title>Hansen Byg</title><p>Tømrer Hansen · Ring 62 21 11 11</p>");
        var search = new FakeSearch(_ => new[]
        {
            new SearchHit("https://www.planway.com/tomrer-hansen", "Tømrer Hansen – book tid", ""),
            new SearchHit("https://hansenbyg.dk/", "Hansen Byg", ""),
        });
        var r = await Checker(web, search).CheckAsync(new Business { Name = "Tømrer Hansen", Phone = "62 21 11 11" });
        Assert.Equal(WebsiteStatus.WebsiteFound, r.Status);
        Assert.Contains("hansenbyg.dk", r.Url);
    }

    // ---------- Falske tjenester ----------

    private sealed class FakeWeb : IDnsResolver, IPageFetcher
    {
        private readonly Dictionary<string, string> _sites = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _redirects = new(StringComparer.OrdinalIgnoreCase);
        public DnsOutcome? DnsAlways { get; init; }
        public List<string> Requests { get; } = new();

        public FakeWeb Site(string host, string html) { _sites[host] = html; return this; }
        public FakeWeb Redirect(string host, string to) { _redirects[host] = to; return this; }

        private static string Host(string url) => UrlClassifier.Host(url)!;
        private bool Known(string host) => _sites.ContainsKey(host) || _redirects.ContainsKey(host);

        public Task<DnsResult> ResolveAsync(string host, CancellationToken ct = default)
        {
            Requests.Add("dns:" + host);
            if (DnsAlways is { } o) return Task.FromResult(new DnsResult(o, Array.Empty<IPAddress>()));
            var h = host.StartsWith("www.") ? host[4..] : host;
            return Task.FromResult(Known(h)
                ? new DnsResult(DnsOutcome.Exists, new[] { IPAddress.Parse("10.0.0.1") })
                : new DnsResult(DnsOutcome.NxDomain, Array.Empty<IPAddress>()));
        }

        public Task<FetchedPage> FetchAsync(string url, CancellationToken ct = default)
        {
            Requests.Add(url);
            var host = Host(url);
            if (_redirects.TryGetValue(host, out var to))
                return Task.FromResult(new FetchedPage(url, to, 200, new[] { to }, FetchError.None, null, _sites.GetValueOrDefault(Host(to)) ?? ""));
            if (_sites.TryGetValue(host, out var html))
                return Task.FromResult(new FetchedPage(url, url, 200, Array.Empty<string>(), FetchError.None, null, html));
            return Task.FromResult(new FetchedPage(url, null, null, Array.Empty<string>(), FetchError.DnsNotFound, null, ""));
        }
    }

    private sealed class FakeSearch(Func<string, SearchHit[]> results) : IWebSearchClient
    {
        public static FakeSearch None => new(_ => Array.Empty<SearchHit>()) { Configured = false };
        public static FakeSearch Empty => new(_ => Array.Empty<SearchHit>());
        public bool Configured { get; init; } = true;
        public SearchStatus Status { get; init; } = SearchStatus.Ok;
        public Func<string, bool>? FailWhen { get; init; }
        public List<string> Queries { get; } = new();
        public bool IsConfigured => Configured;

        public Task<SearchOutcome> SearchAsync(string query, CancellationToken ct = default)
        {
            Queries.Add(query);
            if (!Configured) return Task.FromResult(SearchOutcome.NotConfigured);
            if (Status != SearchStatus.Ok) return Task.FromResult(new SearchOutcome(Status, Array.Empty<SearchHit>(), false, "testfejl"));
            if (FailWhen?.Invoke(query) == true) return Task.FromResult(new SearchOutcome(SearchStatus.Failed, Array.Empty<SearchHit>(), false, "testfejl"));
            return Task.FromResult(new SearchOutcome(SearchStatus.Ok, results(query)));
        }
    }

    private sealed class FakeGeo((double Lat, double Lon) at) : IGeoLocator
    {
        public Task<(double Lat, double Lon)?> LocateAsync(PageAddress address, CancellationToken ct = default) => Task.FromResult<(double, double)?>(at);
    }
}
