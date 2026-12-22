using System.Globalization;

namespace RouteNm.Core.Models;

/// <summary>
/// Represents the computed great-circle route metrics between two distinct airports.
/// </summary>
public sealed record RouteCalculationResult(
    Airport Origin,
    Airport Destination,
    double DistanceNm,
    double DistanceKm,
    double DistanceSm,
    double InitialTrueBearingDeg,
    double FinalTrueBearingDeg,
    double? GroundSpeedKnots,
    TimeSpan? EstimatedTimeEnroute,
    DateTimeOffset CalculatedAtUtc)
{
    public int RoundedInitialBearingDeg =>
        ((int)Math.Round(InitialTrueBearingDeg, MidpointRounding.AwayFromZero)) % 360;

    public string FormattedInitialBearing =>
        string.Create(CultureInfo.InvariantCulture, $"{RoundedInitialBearingDeg:000}°");
}
