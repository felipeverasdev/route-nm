using System.Globalization;
using System.Text;
using RouteNm.Core.Models;

namespace RouteNm.Core.Services;

/// <summary>
/// Formats calculation results for clipboard export, UI display, and screen-reader announcements.
/// </summary>
public static class RouteResultFormatter
{
    public static string SpellCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return string.Empty;
        }

        return string.Join(' ', code.Trim().ToCharArray());
    }

    public static string FormatEte(TimeSpan ete)
    {
        if (ete.TotalMinutes < 1.0)
        {
            return "< 1 min";
        }

        var totalMinutes = (int)Math.Round(ete.TotalMinutes, MidpointRounding.AwayFromZero);
        var hours = totalMinutes / 60;
        var minutes = totalMinutes % 60;
        return string.Create(CultureInfo.InvariantCulture, $"{hours:00}h {minutes:00}m");
    }

    public static string FormatEteForScreenReader(TimeSpan ete)
    {
        if (ete.TotalMinutes < 1.0)
        {
            return "less than 1 minute";
        }

        var totalMinutes = (int)Math.Round(ete.TotalMinutes, MidpointRounding.AwayFromZero);
        var hours = totalMinutes / 60;
        var minutes = totalMinutes % 60;

        if (hours == 0)
        {
            return $"{minutes} {(minutes == 1 ? "minute" : "minutes")}";
        }

        if (minutes == 0)
        {
            return $"{hours} {(hours == 1 ? "hour" : "hours")}";
        }

        return $"{hours} {(hours == 1 ? "hour" : "hours")} {minutes} {(minutes == 1 ? "minute" : "minutes")}";
    }

    public static string FormatAirportForScreenReader(Airport airport, bool spellIcao)
    {
        ArgumentNullException.ThrowIfNull(airport);

        var primaryCode = spellIcao ? SpellCode(airport.Code) : airport.Code;
        var parts = new List<string> { primaryCode };

        if (!string.IsNullOrWhiteSpace(airport.IataCode) &&
            !string.Equals(airport.Code, airport.IataCode, StringComparison.OrdinalIgnoreCase))
        {
            var iata = spellIcao ? SpellCode(airport.IataCode) : airport.IataCode;
            parts.Add($"IATA {iata}");
        }

        parts.Add(airport.Name);

        if (!string.IsNullOrWhiteSpace(airport.Municipality))
        {
            parts.Add(airport.Municipality);
        }

        if (!string.IsNullOrWhiteSpace(airport.CountryCode))
        {
            parts.Add(spellIcao ? SpellCode(airport.CountryCode) : airport.CountryCode);
        }

        return string.Join(", ", parts);
    }

    public static string FormatClipboardText(RouteCalculationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine($"Route: {result.Origin.Code} -> {result.Destination.Code}");
        sb.AppendLine($"Origin: {result.Origin.DisplayLabel}");
        sb.AppendLine($"Destination: {result.Destination.DisplayLabel}");
        sb.AppendLine(string.Create(inv, $"Great-Circle Distance: {result.DistanceNm:N1} NM ({result.DistanceKm:N1} km | {result.DistanceSm:N1} sm)"));
        sb.AppendLine($"Initial True Bearing: {result.FormattedInitialBearing}");

        if (result.GroundSpeedKnots.HasValue && result.EstimatedTimeEnroute.HasValue)
        {
            sb.AppendLine(string.Create(
                inv,
                $"Estimated Time Enroute (ETE): {FormatEte(result.EstimatedTimeEnroute.Value)} at {result.GroundSpeedKnots.Value:N0} kt"));
        }

        return sb.ToString().TrimEnd();
    }

    public static string FormatCalculationAnnouncement(RouteCalculationResult result, bool spellIcao)
    {
        ArgumentNullException.ThrowIfNull(result);

        var inv = CultureInfo.InvariantCulture;
        var originCode = spellIcao ? SpellCode(result.Origin.Code) : result.Origin.Code;
        var destCode = spellIcao ? SpellCode(result.Destination.Code) : result.Destination.Code;

        var sb = new StringBuilder();
        sb.Append(string.Create(
            inv,
            $"Route from {originCode} to {destCode}: {result.DistanceNm:N1} nautical miles. "));
        sb.Append(string.Create(
            inv,
            $"Initial true bearing {result.RoundedInitialBearingDeg:000} degrees. "));

        if (result.GroundSpeedKnots.HasValue && result.EstimatedTimeEnroute.HasValue)
        {
            sb.Append(string.Create(
                inv,
                $"Estimated time enroute {FormatEteForScreenReader(result.EstimatedTimeEnroute.Value)} at {result.GroundSpeedKnots.Value:N0} knots. "));
        }

        sb.Append(string.Create(
            inv,
            $"Equivalent to {result.DistanceKm:N1} kilometers or {result.DistanceSm:N1} statute miles."));

        return sb.ToString();
    }

    public static string FormatHistoryItemLabel(RouteCalculationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var inv = CultureInfo.InvariantCulture;
        var baseText = string.Create(
            inv,
            $"{result.Origin.Code} → {result.Destination.Code} — {result.DistanceNm:N1} NM ({result.FormattedInitialBearing})");

        if (result.EstimatedTimeEnroute.HasValue)
        {
            return $"{baseText} · {FormatEte(result.EstimatedTimeEnroute.Value)}";
        }

        return baseText;
    }

    public static string FormatHistoryItemAccessibleName(RouteCalculationResult result, bool spellIcao)
    {
        ArgumentNullException.ThrowIfNull(result);

        var inv = CultureInfo.InvariantCulture;
        var originCode = spellIcao ? SpellCode(result.Origin.Code) : result.Origin.Code;
        var destCode = spellIcao ? SpellCode(result.Destination.Code) : result.Destination.Code;

        var baseText = string.Create(
            inv,
            $"{originCode} to {destCode}, {result.DistanceNm:N1} nautical miles, bearing {result.RoundedInitialBearingDeg:000} degrees");

        if (result.EstimatedTimeEnroute.HasValue && result.GroundSpeedKnots.HasValue)
        {
            return string.Create(
                inv,
                $"{baseText}, E T E {FormatEteForScreenReader(result.EstimatedTimeEnroute.Value)} at {result.GroundSpeedKnots.Value:N0} knots");
        }

        return baseText;
    }
}
