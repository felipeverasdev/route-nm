using System.Globalization;

namespace RouteNm.Core.Models;

/// <summary>
/// Represents an airport or heliport loaded from the embedded OurAirports catalog.
/// </summary>
public sealed record Airport(
    string Code,
    string IcaoCode,
    string IataCode,
    string Name,
    string Municipality,
    string CountryCode,
    string Type,
    double LatitudeDeg,
    double LongitudeDeg,
    int? ElevationFt)
{
    public string DisplayCode =>
        !string.IsNullOrWhiteSpace(IataCode) && !string.Equals(Code, IataCode, StringComparison.OrdinalIgnoreCase)
            ? $"{Code} ({IataCode})"
            : Code;

    public string LocationSummary
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Municipality) && !string.IsNullOrWhiteSpace(CountryCode))
            {
                return $"{Municipality}, {CountryCode}";
            }

            if (!string.IsNullOrWhiteSpace(Municipality))
            {
                return Municipality;
            }

            return CountryCode;
        }
    }

    public string DisplayLabel =>
        string.IsNullOrWhiteSpace(LocationSummary)
            ? $"{DisplayCode} — {Name}"
            : $"{DisplayCode} — {Name}, {LocationSummary}";

    public string CoordinatesLabel
    {
        get
        {
            var latHem = LatitudeDeg >= 0 ? "N" : "S";
            var lonHem = LongitudeDeg >= 0 ? "E" : "W";
            return string.Create(
                CultureInfo.InvariantCulture,
                $"{Math.Abs(LatitudeDeg):F4}° {latHem}, {Math.Abs(LongitudeDeg):F4}° {lonHem}");
        }
    }
}
