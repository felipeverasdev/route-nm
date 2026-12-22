using RouteNm.Core.Models;

namespace RouteNm.Core.Services;

public interface IGreatCircleCalculator
{
    RouteCalculationResult Calculate(Airport origin, Airport destination, double? groundSpeedKnots = null);
}

/// <summary>
/// Computes geodesic great-circle distance and true bearings on the WGS-84 ellipsoid
/// using Vincenty's inverse formula, with a spherical Haversine fallback for antipodal points.
/// </summary>
public sealed class GreatCircleCalculator : IGreatCircleCalculator
{
    private const double Wgs84SemiMajorMeters = 6378137.0;
    private const double Wgs84Flattening = 1.0 / 298.257223563;
    private const double Wgs84SemiMinorMeters = (1.0 - Wgs84Flattening) * Wgs84SemiMajorMeters;
    private const double MeanEarthRadiusMeters = 6371008.8;

    private const double MetersPerNauticalMile = 1852.0;
    private const double MetersPerKilometer = 1000.0;
    private const double MetersPerStatuteMile = 1609.344;

    private const int MaxVincentyIterations = 200;
    private const double VincentyTolerance = 1e-12;

    public RouteCalculationResult Calculate(Airport origin, Airport destination, double? groundSpeedKnots = null)
    {
        ArgumentNullException.ThrowIfNull(origin);
        ArgumentNullException.ThrowIfNull(destination);

        if (string.Equals(origin.Code, destination.Code, StringComparison.OrdinalIgnoreCase) ||
            (Math.Abs(origin.LatitudeDeg - destination.LatitudeDeg) < 1e-9 &&
             Math.Abs(origin.LongitudeDeg - destination.LongitudeDeg) < 1e-9))
        {
            throw new ArgumentException("Origin and destination must be two different airports.");
        }

        if (groundSpeedKnots.HasValue)
        {
            var speed = groundSpeedKnots.Value;
            if (double.IsNaN(speed) || double.IsInfinity(speed) || speed <= 0.0 || speed > 5000.0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(groundSpeedKnots),
                    "Cruise speed must be greater than 0 and at most 5,000 knots.");
            }
        }

        var (distanceMeters, initialBearingDeg, finalBearingDeg) = ComputeWgs84OrFallback(
            origin.LatitudeDeg,
            origin.LongitudeDeg,
            destination.LatitudeDeg,
            destination.LongitudeDeg);

        var distanceNm = distanceMeters / MetersPerNauticalMile;
        var distanceKm = distanceMeters / MetersPerKilometer;
        var distanceSm = distanceMeters / MetersPerStatuteMile;

        TimeSpan? ete = groundSpeedKnots.HasValue
            ? TimeSpan.FromHours(distanceNm / groundSpeedKnots.Value)
            : null;

        return new RouteCalculationResult(
            Origin: origin,
            Destination: destination,
            DistanceNm: distanceNm,
            DistanceKm: distanceKm,
            DistanceSm: distanceSm,
            InitialTrueBearingDeg: NormalizeBearing(initialBearingDeg),
            FinalTrueBearingDeg: NormalizeBearing(finalBearingDeg),
            GroundSpeedKnots: groundSpeedKnots,
            EstimatedTimeEnroute: ete,
            CalculatedAtUtc: DateTimeOffset.UtcNow);
    }

    private static (double DistanceMeters, double InitialBearingDeg, double FinalBearingDeg) ComputeWgs84OrFallback(
        double lat1Deg,
        double lon1Deg,
        double lat2Deg,
        double lon2Deg)
    {
        var phi1 = DegreesToRadians(lat1Deg);
        var phi2 = DegreesToRadians(lat2Deg);
        var lambda1 = DegreesToRadians(lon1Deg);
        var lambda2 = DegreesToRadians(lon2Deg);

        var u1 = Math.Atan((1.0 - Wgs84Flattening) * Math.Tan(phi1));
        var u2 = Math.Atan((1.0 - Wgs84Flattening) * Math.Tan(phi2));

        var sinU1 = Math.Sin(u1);
        var cosU1 = Math.Cos(u1);
        var sinU2 = Math.Sin(u2);
        var cosU2 = Math.Cos(u2);

        var l = lambda2 - lambda1;
        var lambda = l;
        double sinLambda, cosLambda;
        double sinSigma = 0, cosSigma = 0, sigma = 0;
        double sinAlpha, cosSqAlpha = 0, cos2SigmaM = 0;

        var converged = false;
        for (var i = 0; i < MaxVincentyIterations; i++)
        {
            sinLambda = Math.Sin(lambda);
            cosLambda = Math.Cos(lambda);

            var term1 = cosU2 * sinLambda;
            var term2 = (cosU1 * sinU2) - (sinU1 * cosU2 * cosLambda);
            sinSigma = Math.Sqrt((term1 * term1) + (term2 * term2));

            if (sinSigma == 0.0)
            {
                return (0.0, 0.0, 0.0);
            }

            cosSigma = (sinU1 * sinU2) + (cosU1 * cosU2 * cosLambda);
            sigma = Math.Atan2(sinSigma, cosSigma);

            sinAlpha = (cosU1 * cosU2 * sinLambda) / sinSigma;
            cosSqAlpha = 1.0 - (sinAlpha * sinAlpha);
            cos2SigmaM = cosSqAlpha != 0.0
                ? cosSigma - ((2.0 * sinU1 * sinU2) / cosSqAlpha)
                : 0.0;

            var c = (Wgs84Flattening / 16.0) * cosSqAlpha * (4.0 + (Wgs84Flattening * (4.0 - (3.0 * cosSqAlpha))));
            var prevLambda = lambda;
            lambda = l + ((1.0 - c) * Wgs84Flattening * sinAlpha *
                (sigma + (c * sinSigma * (cos2SigmaM + (c * cosSigma * (-1.0 + (2.0 * cos2SigmaM * cos2SigmaM)))))));

            if (Math.Abs(lambda - prevLambda) <= VincentyTolerance)
            {
                converged = true;
                break;
            }
        }

        if (!converged)
        {
            return ComputeSphericalHaversine(phi1, lambda1, phi2, lambda2);
        }

        var uSq = cosSqAlpha * ((Wgs84SemiMajorMeters * Wgs84SemiMajorMeters) - (Wgs84SemiMinorMeters * Wgs84SemiMinorMeters))
            / (Wgs84SemiMinorMeters * Wgs84SemiMinorMeters);

        var bigA = 1.0 + ((uSq / 16384.0) * (4096.0 + (uSq * (-768.0 + (uSq * (320.0 - (175.0 * uSq)))))));
        var bigB = (uSq / 1024.0) * (256.0 + (uSq * (-128.0 + (uSq * (74.0 - (47.0 * uSq))))));

        var deltaSigma = bigB * sinSigma * (cos2SigmaM + ((bigB / 4.0) * (
            (cosSigma * (-1.0 + (2.0 * cos2SigmaM * cos2SigmaM))) -
            ((bigB / 6.0) * cos2SigmaM * (-3.0 + (4.0 * sinSigma * sinSigma)) * (-3.0 + (4.0 * cos2SigmaM * cos2SigmaM))))));

        var distanceMeters = Wgs84SemiMinorMeters * bigA * (sigma - deltaSigma);

        sinLambda = Math.Sin(lambda);
        cosLambda = Math.Cos(lambda);

        var fwdAzimuthRad = Math.Atan2(cosU2 * sinLambda, (cosU1 * sinU2) - (sinU1 * cosU2 * cosLambda));
        var revAzimuthRad = Math.Atan2(cosU1 * sinLambda, (-sinU1 * cosU2) + (cosU1 * sinU2 * cosLambda));

        return (distanceMeters, RadiansToDegrees(fwdAzimuthRad), RadiansToDegrees(revAzimuthRad));
    }

    private static (double DistanceMeters, double InitialBearingDeg, double FinalBearingDeg) ComputeSphericalHaversine(
        double phi1,
        double lambda1,
        double phi2,
        double lambda2)
    {
        var dPhi = phi2 - phi1;
        var dLambda = lambda2 - lambda1;

        var sinHalfPhi = Math.Sin(dPhi / 2.0);
        var sinHalfLambda = Math.Sin(dLambda / 2.0);
        var a = (sinHalfPhi * sinHalfPhi) + (Math.Cos(phi1) * Math.Cos(phi2) * sinHalfLambda * sinHalfLambda);
        var c = 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(Math.Max(0.0, 1.0 - a)));
        var distanceMeters = MeanEarthRadiusMeters * c;

        var y = Math.Sin(dLambda) * Math.Cos(phi2);
        var x = (Math.Cos(phi1) * Math.Sin(phi2)) - (Math.Sin(phi1) * Math.Cos(phi2) * Math.Cos(dLambda));
        var initialBearing = RadiansToDegrees(Math.Atan2(y, x));

        var yRev = Math.Sin(-dLambda) * Math.Cos(phi1);
        var xRev = (Math.Cos(phi2) * Math.Sin(phi1)) - (Math.Sin(phi2) * Math.Cos(phi1) * Math.Cos(-dLambda));
        var finalBearing = RadiansToDegrees(Math.Atan2(yRev, xRev)) + 180.0;

        return (distanceMeters, initialBearing, finalBearing);
    }

    private static double DegreesToRadians(double degrees) => degrees * (Math.PI / 180.0);

    private static double RadiansToDegrees(double radians) => radians * (180.0 / Math.PI);

    private static double NormalizeBearing(double bearingDeg)
    {
        var normalized = bearingDeg % 360.0;
        return normalized < 0.0 ? normalized + 360.0 : normalized;
    }
}
