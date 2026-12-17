using System.Text.Json;
using WebMaker.Api.Data;
using WebMaker.Api.Services.Geocoding;
using Xunit;

namespace WebMaker.Tests;

public class GeocoderTests
{
    [Theory]
    [InlineData("Vesterbrogade 12, 2. th.", "Vesterbrogade 12")]
    [InlineData("Vesterbrogade 12 2. th", "Vesterbrogade 12")]
    [InlineData("Algade 4A st. tv", "Algade 4A")]
    [InlineData("Søndergade 1 1. sal", "Søndergade 1")]
    [InlineData("Torvet 3 kl.", "Torvet 3")]
    [InlineData("c/o Hansen, Bredgade 7", "Bredgade 7")]
    [InlineData("Bredgade 7", "Bredgade 7")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void CleansStreet(string? input, string? expected) =>
        Assert.Equal(expected, Geocoder.CleanStreet(input));

    [Fact]
    public void ParsesHouseNumberAsAddress()
    {
        var r = Geocoder.Parse(Json("""[{"lat":"55.6751","lon":"12.5660","addresstype":"building","address":{"house_number":"1","road":"Vesterbrogade"}}]"""));
        Assert.NotNull(r);
        Assert.Equal(55.6751, r!.Latitude, 4);
        Assert.Equal(12.5660, r.Longitude, 4);
        Assert.Equal("Adresse", r.Precision);
    }

    [Fact]
    public void ParsesRoadAsStreetPrecision()
    {
        var r = Geocoder.Parse(Json("""[{"lat":"55.6751","lon":"12.5660","addresstype":"road","address":{"road":"Vesterbrogade"}}]"""));
        Assert.Equal("Vej", r!.Precision);
    }

    [Theory]
    [InlineData("""[]""")]
    [InlineData("""[{"lat":"52.52","lon":"13.40","addresstype":"road"}]""")] // Berlin – uden for Danmark
    public void RejectsEmptyOrOutsideDenmark(string json) =>
        Assert.Null(Geocoder.Parse(Json(json)));

    [Theory]
    [InlineData("Algade 1", "4000", null, true)]
    [InlineData(null, "4000", null, true)]
    [InlineData("Algade 1", null, "Roskilde", true)]
    [InlineData("Algade 1", null, null, false)]
    [InlineData(null, null, null, false)]
    public void KnowsWhenAddressIsUsable(string? street, string? postal, string? city, bool expected) =>
        Assert.Equal(expected, Geocoder.HasAddress(new Business { Street = street, PostalCode = postal, City = city }));

    private static JsonElement Json(string s) => JsonDocument.Parse(s).RootElement;
}
