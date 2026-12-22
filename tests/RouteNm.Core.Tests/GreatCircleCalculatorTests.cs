using RouteNm.Core.Models;
using RouteNm.Core.Services;

namespace RouteNm.Core.Tests;

public sealed class GreatCircleCalculatorTests
{
    private readonly GreatCircleCalculator _calculator = new();

    private static Airport MakeAirport(string code, double lat, double lon, string name = "Test Airport") =>
        new(code, code, string.Empty, name, "City", "XX", "large_airport", lat, lon, 100);

    [Fact]
    public void Calculate_KnownRoute_KjfkToEgll_ReturnsExpectedDistanceAndBearing()
    {
        var kjfk = MakeAirport("KJFK", 40.639447, -73.779317, "John F Kennedy");
        var egll = MakeAirport("EGLL", 51.4706, -0.461941, "London Heathrow");

        var result = _calculator.Calculate(kjfk, egll);

        Assert.InRange(result.DistanceNm, 2990.0, 3005.0);
        Assert.InRange(result.InitialTrueBearingDeg, 49.0, 54.0);
        Assert.Null(result.GroundSpeedKnots);
        Assert.Null(result.EstimatedTimeEnroute);
    }

    [Fact]
    public void Calculate_KnownRoute_SbgrToSbrj_ReturnsExpectedDistance()
    {
        var sbgr = MakeAirport("SBGR", -23.435556, -46.473056, "Guarulhos");
        var sbrj = MakeAirport("SBRJ", -22.910556, -43.163056, "Santos Dumont");

        var result = _calculator.Calculate(sbgr, sbrj);

        Assert.InRange(result.DistanceNm, 185.0, 192.0);
        Assert.InRange(result.InitialTrueBearingDeg, 78.0, 84.0);
    }

    [Fact]
    public void Calculate_AntimeridianRoute_PhnlToRjaa_HandlesDateLineCleanly()
    {
        var phnl = MakeAirport("PHNL", 21.32062, -157.924228, "Honolulu");
        var rjaa = MakeAirport("RJAA", 35.764722, 140.386389, "Narita");

        var result = _calculator.Calculate(phnl, rjaa);

        Assert.InRange(result.DistanceNm, 3300.0, 3360.0);
        Assert.InRange(result.InitialTrueBearingDeg, 295.0, 305.0);
    }

    [Theory]
    [InlineData(0.0, 0.0, 10.0, 0.0, 0.0)]
    [InlineData(10.0, 0.0, 0.0, 0.0, 180.0)]
    [InlineData(0.0, 0.0, 0.0, 10.0, 90.0)]
    [InlineData(0.0, 10.0, 0.0, 0.0, 270.0)]
    public void Calculate_CardinalDirections_ReturnsExactBearings(
        double lat1, double lon1, double lat2, double lon2, double expectedBearing)
    {
        var a = MakeAirport("AAAA", lat1, lon1);
        var b = MakeAirport("BBBB", lat2, lon2);

        var result = _calculator.Calculate(a, b);

        var diff = Math.Abs(result.InitialTrueBearingDeg - expectedBearing);
        if (diff > 180.0) diff = 360.0 - diff;
        Assert.True(diff < 0.01, $"Expected ~{expectedBearing}, got {result.InitialTrueBearingDeg}");
    }

    [Fact]
    public void Calculate_AntipodalPoints_UsesFallbackAndReturnsValidDistance()
    {
        var a = MakeAirport("ANTI1", 0.0, 0.0);
        var b = MakeAirport("ANTI2", 0.0, 180.0);

        var result = _calculator.Calculate(a, b);

        Assert.False(double.IsNaN(result.DistanceNm));
        Assert.InRange(result.DistanceNm, 10750.0, 10850.0);
    }

    [Fact]
    public void Calculate_SameAirport_ThrowsArgumentException()
    {
        var sbgr = MakeAirport("SBGR", -23.435556, -46.473056);

        var ex = Assert.Throws<ArgumentException>(() => _calculator.Calculate(sbgr, sbgr));
        Assert.Contains("different airports", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Calculate_WithCruiseSpeed_ComputesEteAndUnitConversions()
    {
        var a = MakeAirport("AAAA", 0.0, 0.0);
        var b = MakeAirport("BBBB", 0.0, 7.5); // ~450 NM along equator

        var result = _calculator.Calculate(a, b, groundSpeedKnots: 450.0);

        Assert.NotNull(result.EstimatedTimeEnroute);
        Assert.InRange(result.EstimatedTimeEnroute.Value.TotalHours, 0.98, 1.03);
        Assert.Equal(result.DistanceNm * 1.852, result.DistanceKm, precision: 6);
        Assert.Equal(result.DistanceKm / 1.609344, result.DistanceSm, precision: 6);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-100.0)]
    [InlineData(5001.0)]
    [InlineData(double.NaN)]
    public void Calculate_InvalidCruiseSpeed_ThrowsArgumentOutOfRangeException(double invalidSpeed)
    {
        var a = MakeAirport("AAAA", 0.0, 0.0);
        var b = MakeAirport("BBBB", 1.0, 1.0);

        Assert.Throws<ArgumentOutOfRangeException>(() => _calculator.Calculate(a, b, invalidSpeed));
    }
}
