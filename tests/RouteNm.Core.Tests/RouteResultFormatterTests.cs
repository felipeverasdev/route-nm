using RouteNm.Core.Models;
using RouteNm.Core.Services;

namespace RouteNm.Core.Tests;

public sealed class RouteResultFormatterTests
{
    private static readonly Airport Origin = new(
        "SBGR", "SBGR", "GRU", "Guarulhos International Airport", "São Paulo", "BR", "large_airport", -23.4356, -46.4731, 2461);

    private static readonly Airport Destination = new(
        "KJFK", "KJFK", "JFK", "John F Kennedy International Airport", "New York", "US", "large_airport", 40.6394, -73.7793, 13);

    [Fact]
    public void FormatAirportForScreenReader_RespectsSpellIcaoSetting()
    {
        var spelled = RouteResultFormatter.FormatAirportForScreenReader(Origin, spellIcao: true);
        var plain = RouteResultFormatter.FormatAirportForScreenReader(Origin, spellIcao: false);

        Assert.StartsWith("S B G R, IATA G R U,", spelled);
        Assert.Contains("B R", spelled);
        Assert.StartsWith("SBGR, IATA GRU,", plain);
        Assert.Contains("BR", plain);
    }

    [Fact]
    public void FormatEte_HandlesEdgeCasesAndMinuteRollover()
    {
        Assert.Equal("< 1 min", RouteResultFormatter.FormatEte(TimeSpan.FromSeconds(20)));
        Assert.Equal("01h 00m", RouteResultFormatter.FormatEte(TimeSpan.FromMinutes(59.6)));
        Assert.Equal("09h 12m", RouteResultFormatter.FormatEte(TimeSpan.FromHours(9) + TimeSpan.FromMinutes(12)));
    }

    [Fact]
    public void FormatClipboardText_IncludesEteOnlyWhenPresent()
    {
        var withoutEte = new RouteCalculationResult(
            Origin, Destination, 4142.3, 7671.5, 4766.9, 341.2, 338.1, null, null, DateTimeOffset.UtcNow);
        var withEte = withoutEte with
        {
            GroundSpeedKnots = 450,
            EstimatedTimeEnroute = TimeSpan.FromMinutes(552)
        };

        var textNoEte = RouteResultFormatter.FormatClipboardText(withoutEte);
        var textWithEte = RouteResultFormatter.FormatClipboardText(withEte);

        Assert.Contains("4,142.3 NM", textNoEte);
        Assert.Contains("341°", textNoEte);
        Assert.DoesNotContain("Estimated Time Enroute", textNoEte);

        Assert.Contains("Estimated Time Enroute (ETE): 09h 12m at 450 kt", textWithEte);
    }

    [Fact]
    public void FormatCalculationAnnouncement_UsesSpelledOrPlainIcao()
    {
        var result = new RouteCalculationResult(
            Origin, Destination, 4142.3, 7671.5, 4766.9, 341.2, 338.1, 450, TimeSpan.FromMinutes(552), DateTimeOffset.UtcNow);

        var spelled = RouteResultFormatter.FormatCalculationAnnouncement(result, spellIcao: true);
        var plain = RouteResultFormatter.FormatCalculationAnnouncement(result, spellIcao: false);

        Assert.Contains("S B G R to K J F K", spelled);
        Assert.Contains("9 hours 12 minutes", spelled);
        Assert.Contains("SBGR to KJFK", plain);
    }
}
