using System.Text;
using RouteNm.Core.Services;

namespace RouteNm.Core.Tests;

public sealed class AirportCatalogTests
{
    private static readonly Lazy<AirportCatalog> EmbeddedCatalog = new(AirportCatalog.LoadEmbedded);

    [Fact]
    public void LoadEmbedded_LoadsOverThirtyThousandAirports()
    {
        var catalog = EmbeddedCatalog.Value;
        Assert.True(catalog.Count > 30_000, $"Expected > 30,000 airports, got {catalog.Count}");
    }

    [Theory]
    [InlineData("SBGR", "Guarulhos")]
    [InlineData("KJFK", "Kennedy")]
    [InlineData("EGLL", "Heathrow")]
    [InlineData("LSZH", "Zürich")]
    [InlineData("RJTT", "Tokyo")]
    public void FindByCode_ExactIcao_ReturnsExpectedAirportWithUtf8Intact(string icao, string expectedNameSubstring)
    {
        var airport = EmbeddedCatalog.Value.FindByCode(icao);

        Assert.NotNull(airport);
        Assert.Equal(icao, airport.Code);
        Assert.Contains(expectedNameSubstring, airport.Name, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("GRU", "SBGR")]
    [InlineData("JFK", "KJFK")]
    [InlineData("LHR", "EGLL")]
    public void FindByCode_ExactIata_ReturnsExpectedMajorAirport(string iata, string expectedIcao)
    {
        var airport = EmbeddedCatalog.Value.FindByCode(iata);

        Assert.NotNull(airport);
        Assert.Equal(expectedIcao, airport.Code);
    }

    [Fact]
    public void Search_DiacriticInsensitiveCity_FindsSaoPauloAndZurich()
    {
        var spResults = EmbeddedCatalog.Value.Search("sao paulo", 15);
        Assert.Contains(spResults, a => a.Code == "SBGR" && a.Municipality.Contains("São Paulo", StringComparison.Ordinal));

        var zrhResults = EmbeddedCatalog.Value.Search("zurich", 15);
        Assert.Contains(zrhResults, a => a.Code == "LSZH" && a.Name.Contains("Zürich", StringComparison.Ordinal));
    }

    [Fact]
    public void Search_ExactCode_RanksFirst()
    {
        var sbgrResults = EmbeddedCatalog.Value.Search("SBGR", 10);
        Assert.NotEmpty(sbgrResults);
        Assert.Equal("SBGR", sbgrResults[0].Code);

        var gruResults = EmbeddedCatalog.Value.Search("GRU", 10);
        Assert.NotEmpty(gruResults);
        Assert.Equal("SBGR", gruResults[0].Code);
    }

    [Fact]
    public void LoadFromStream_SyntheticTsv_ParsesAndSearchesCorrectly()
    {
        const string tsv =
            "Code\tIcaoCode\tIataCode\tName\tMunicipality\tCountryCode\tType\tLatitudeDeg\tLongitudeDeg\tElevationFt\n" +
            "SBGR\tSBGR\tGRU\tGuarulhos International\tSão Paulo\tBR\tlarge_airport\t-23.435556\t-46.473056\t2461\n" +
            "SDCO\tSDCO\tSOD\tSorocaba Airport\tSorocaba\tBR\tmedium_airport\t-23.483\t-47.486\t2077\n";

        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(tsv));
        var catalog = AirportCatalog.LoadFromStream(ms, isGzipped: false);

        Assert.Equal(2, catalog.Count);
        var hits = catalog.Search("sorocaba");
        Assert.Single(hits);
        Assert.Equal("SDCO", hits[0].Code);
        Assert.Equal(2077, hits[0].ElevationFt);
    }
}
