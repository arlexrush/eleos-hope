using System.Text.Json;
using EleosHope.Domain.Providers.Enums;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Real map configuration (section "Map", values from .env; Arlex,
/// 2026-12-31: «hay que implementarlo, porque el flujo lo requiere»).
/// The console map is no longer schematic: OpenStreetMap tiles and a
/// real route per vehicle — bicycle/scooter over cycleways, foot over
/// pedestrian ways, motorcycle/car/van over the carriageway. Both
/// services are configurable so development runs free against public
/// OpenStreetMap infrastructure and production can point at its own
/// tile/routing servers without code changes. Defaults: OSM tiles and
/// the FOSSGIS OSRM instances (routed-foot/bike/car), which are free
/// and keyless; their usage policies require attribution (shown on
/// the map) and light traffic, so the Api caches tiles and routes
/// and never bulk-fetches. If a service does not answer, the console
/// degrades honestly to the orientative line: no invented streets,
/// turns, traffic or ETA.
/// </summary>
public sealed class MapSettings
{
    /// <summary>Tile URL template with {z}/{x}/{y} placeholders.</summary>
    public string TileUrlTemplate { get; set; } =
        "https://tile.openstreetmap.org/{z}/{x}/{y}.png";

    /// <summary>Attribution rendered on the map (OSM licence).</summary>
    public string Attribution { get; set; } = "© OpenStreetMap";

    /// <summary>OSRM-compatible base for the pedestrian profile.</summary>
    public string RoutingFootBaseUrl { get; set; } =
        "https://routing.openstreetmap.de/routed-foot";

    /// <summary>OSRM-compatible base for the bicycle profile
    /// (bicycle and scooter: cycleways).</summary>
    public string RoutingBikeBaseUrl { get; set; } =
        "https://routing.openstreetmap.de/routed-bike";

    /// <summary>OSRM-compatible base for the carriageway profile
    /// (motorcycle, car and van). OSRM's car profile has no
    /// motorcycle- or van-specific restrictions; that limit is
    /// stated, never hidden.</summary>
    public string RoutingCarBaseUrl { get; set; } =
        "https://routing.openstreetmap.de/routed-car";

    /// <summary>How long a fetched route stays cached (minutes).</summary>
    public int RouteCacheMinutes { get; set; } = 30;

    /// <summary>How long a fetched tile stays cached (hours).</summary>
    public int TileCacheHours { get; set; } = 24;

    /// <summary>Upstream timeout for tiles and routes (seconds).</summary>
    public int TimeoutSeconds { get; set; } = 8;
}

/// <summary>
/// Pure routing helpers: vehicle → profile, OSRM request URL and
/// response parsing. Kept separate from the endpoint so the mapping
/// and the honest-degradation parsing are unit-testable without
/// network. A route is only ever what the routing service returned;
/// anything else parses to null and the console says so.
/// </summary>
public static class MapRouting
{
    /// <summary>Routing profile name for a declared vehicle:
    /// foot = pedestrian ways, bike = cycleways (bicycle and
    /// scooter), car = carriageway (motorcycle, car, van).</summary>
    public static string ProfileFor(TransportMode vehicle) => vehicle switch
    {
        TransportMode.OnFoot => "foot",
        TransportMode.Bicycle or TransportMode.Scooter => "bike",
        _ => "car"
    };

    public static string BaseUrlFor(MapSettings settings, string profile) =>
        profile switch
        {
            "foot" => settings.RoutingFootBaseUrl,
            "bike" => settings.RoutingBikeBaseUrl,
            _ => settings.RoutingCarBaseUrl
        };

    /// <summary>OSRM route request: full GeoJSON geometry, no steps
    /// (the console draws the line; it does not navigate).</summary>
    public static string RouteUrl(
        MapSettings settings, TransportMode vehicle,
        double originLat, double originLon, double destLat, double destLon)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var coords = string.Create(inv,
            $"{originLon:F6},{originLat:F6};{destLon:F6},{destLat:F6}");
        return BaseUrlFor(settings, ProfileFor(vehicle)).TrimEnd('/')
            + "/route/v1/driving/" + coords
            + "?overview=full&geometries=geojson&steps=false";
    }

    /// <summary>One real route as returned by the routing service:
    /// geometry as [lat, lon] pairs, distance and duration from the
    /// service (an estimate without live traffic, labelled as such
    /// wherever it is shown).</summary>
    public sealed record Route(
        string Profile,
        IReadOnlyList<double[]> Geometry,
        double DistanceMeters,
        double DurationSeconds);

    /// <summary>Parses an OSRM response. Null when the service did
    /// not return a usable route — caller degrades honestly.</summary>
    public static Route? ParseOsrm(string profile, string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("code", out var code)
                || code.GetString() != "Ok"
                || !root.TryGetProperty("routes", out var routes)
                || routes.ValueKind != JsonValueKind.Array
                || routes.GetArrayLength() == 0)
                return null;
            var first = routes[0];
            if (!first.TryGetProperty("geometry", out var geometry)
                || !geometry.TryGetProperty("coordinates", out var coords)
                || coords.ValueKind != JsonValueKind.Array
                || coords.GetArrayLength() < 2)
                return null;
            var points = new List<double[]>(coords.GetArrayLength());
            foreach (var pair in coords.EnumerateArray())
            {
                if (pair.ValueKind != JsonValueKind.Array
                    || pair.GetArrayLength() < 2)
                    return null;
                // GeoJSON is [lon, lat]; the console draws [lat, lon].
                points.Add([pair[1].GetDouble(), pair[0].GetDouble()]);
            }
            var distance = first.TryGetProperty("distance", out var d)
                ? d.GetDouble() : 0;
            var duration = first.TryGetProperty("duration", out var t)
                ? t.GetDouble() : 0;
            return new Route(profile, points, distance, duration);
        }
        catch (Exception ex) when (ex is JsonException
            or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>Tile coordinates are only ever proxied inside the
    /// valid slippy-map range; anything else is a 404, never an
    /// open proxy.</summary>
    public static bool IsValidTile(int z, int x, int y)
    {
        if (z is < 0 or > 19) return false;
        var max = 1 << z;
        return x >= 0 && x < max && y >= 0 && y < max;
    }
}
