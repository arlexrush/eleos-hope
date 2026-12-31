using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Application.Common;

/// <summary>
/// Route ETA estimate for a committed resource travelling to a case
/// (Arlex, 2026-12-20): straight-line haversine distance over an assumed
/// urban speed. It is an estimate, never a promise — streets, traffic
/// and stops are not modelled — so every surface must label it as such
/// («llega en unos X min»). Speeds are prudent city averages per mode;
/// without a known transport mode the default urban speed applies.
/// No position, no ETA: callers must not invent one.
/// </summary>
public static class RouteEta
{
    /// <summary>Prudent urban average when the mode is unknown (km/h).</summary>
    public const double DefaultUrbanSpeedKmh = 25.0;

    /// <summary>Nearby radius that triggers the one-time monitor alert (km).</summary>
    public const double NearbyRadiusKm = 0.5;

    /// <summary>ETA threshold that also triggers the nearby alert (minutes).</summary>
    public const int NearbyEtaMinutes = 10;

    public static double SpeedKmh(TransportMode? mode) => mode switch
    {
        TransportMode.OnFoot => 5.0,
        TransportMode.Bicycle => 15.0,
        TransportMode.Scooter => 15.0,
        TransportMode.Motorcycle => 30.0,
        TransportMode.Car => 25.0,
        TransportMode.Van => 25.0,
        _ => DefaultUrbanSpeedKmh
    };

    /// <summary>Estimated minutes, rounded up, minimum 1. Null distance stays null.</summary>
    public static int? EtaMinutes(double? distanceKm, TransportMode? mode = null)
    {
        if (distanceKm is not { } km || double.IsNaN(km) || km < 0)
            return null;
        var minutes = km / SpeedKmh(mode) * 60.0;
        return Math.Max(1, (int)Math.Ceiling(minutes));
    }

    public static (double DistanceKm, int EtaMinutes) Between(
        GeoPoint from, GeoPoint to, TransportMode? mode = null)
    {
        var distance = GeoDistance.KilometresBetween(from, to);
        return (distance, EtaMinutes(distance, mode)!.Value);
    }

    /// <summary>True when the resource counts as nearby: inside the radius or under the ETA threshold.</summary>
    public static bool IsNearby(double distanceKm, int etaMinutes) =>
        distanceKm < NearbyRadiusKm || etaMinutes < NearbyEtaMinutes;
}
