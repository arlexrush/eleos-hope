using EleosHope.Api.Endpoints;
using EleosHope.Domain.Providers.Enums;
using Xunit;

namespace EleosHope.Tests.Api;

/// <summary>
/// Real console map (Arlex, 2026-12-31 03:31: «hay que
/// implementarlo, porque el flujo lo requiere»): OpenStreetMap
/// tiles and a real route per vehicle — bicycle/scooter over
/// cycleways, motorcycle/car/van over the carriageway, foot over
/// pedestrian ways — from a configurable, free-for-development
/// OSRM-compatible service, cached by the Api. When the service
/// does not answer the route parses to null and the console
/// degrades honestly to the orientative line: no invented streets
/// or ETA.
/// </summary>
public sealed class MapRoutingTests
{
    [Theory]
    [InlineData(TransportMode.OnFoot, "foot")]
    [InlineData(TransportMode.Bicycle, "bike")]
    [InlineData(TransportMode.Scooter, "bike")]
    [InlineData(TransportMode.Motorcycle, "car")]
    [InlineData(TransportMode.Car, "car")]
    [InlineData(TransportMode.Van, "car")]
    public void ProfileFor_VehicleDecidesTheWay(
        TransportMode vehicle, string expected) =>
        Assert.Equal(expected, MapRouting.ProfileFor(vehicle));

    [Fact]
    public void RouteUrl_UsesProfileBaseAndLonLatOrder()
    {
        var settings = new MapSettings();
        var bike = MapRouting.RouteUrl(settings, TransportMode.Scooter,
            39.5027, -0.4186, 39.4699, -0.3763);
        Assert.StartsWith(
            "https://routing.openstreetmap.de/routed-bike/route/v1/driving/",
            bike);
        Assert.Contains("-0.418600,39.502700;-0.376300,39.469900", bike);
        Assert.Contains("geometries=geojson", bike);

        var car = MapRouting.RouteUrl(settings, TransportMode.Motorcycle,
            39.5027, -0.4186, 39.4699, -0.3763);
        Assert.StartsWith(
            "https://routing.openstreetmap.de/routed-car/route/v1/driving/",
            car);

        var foot = MapRouting.RouteUrl(settings, TransportMode.OnFoot,
            39.5027, -0.4186, 39.4699, -0.3763);
        Assert.StartsWith(
            "https://routing.openstreetmap.de/routed-foot/route/v1/driving/",
            foot);
    }

    [Fact]
    public void RouteUrl_HonoursConfiguredOwnInstance()
    {
        var settings = new MapSettings
        {
            RoutingBikeBaseUrl = "http://osrm-bike:5000/"
        };
        var url = MapRouting.RouteUrl(settings, TransportMode.Bicycle,
            39.5, -0.4, 39.47, -0.37);
        Assert.StartsWith("http://osrm-bike:5000/route/v1/driving/", url);
    }

    [Fact]
    public void ParseOsrm_RealRoute_GeometryFlippedToLatLon()
    {
        const string json = """
            {"code":"Ok","routes":[{
              "distance":2345.6,"duration":540.2,
              "geometry":{"type":"LineString","coordinates":[
                [-0.4186,39.5027],[-0.4100,39.4950],[-0.3763,39.4699]]}}]}
            """;
        var route = MapRouting.ParseOsrm("bike", json);
        Assert.NotNull(route);
        Assert.Equal("bike", route.Profile);
        Assert.Equal(3, route.Geometry.Count);
        Assert.Equal(39.5027, route.Geometry[0][0]);
        Assert.Equal(-0.4186, route.Geometry[0][1]);
        Assert.Equal(2345.6, route.DistanceMeters);
        Assert.Equal(540.2, route.DurationSeconds);
    }

    [Theory]
    [InlineData("""{"code":"NoRoute","routes":[]}""")]
    [InlineData("""{"code":"Ok","routes":[]}""")]
    [InlineData("""{"code":"Ok","routes":[{"geometry":{"coordinates":[[0,0]]}}]}""")]
    [InlineData("not json")]
    [InlineData("")]
    public void ParseOsrm_NoUsableRoute_NullForHonestDegradation(string json) =>
        Assert.Null(MapRouting.ParseOsrm("car", json));

    [Theory]
    [InlineData(15, 16383, 12000, true)]
    [InlineData(0, 0, 0, true)]
    [InlineData(19, 524287, 524287, true)]
    [InlineData(20, 0, 0, false)]
    [InlineData(-1, 0, 0, false)]
    [InlineData(15, 32768, 0, false)]
    [InlineData(15, 0, -1, false)]
    public void IsValidTile_OnlySlippyMapRange(
        int z, int x, int y, bool expected) =>
        Assert.Equal(expected, MapRouting.IsValidTile(z, x, y));

    [Fact]
    public void ConsolePage_BlazorHost_RealMapContractInSpec()
    {
        // The map now lives in the Blazor IncidentMap component:
        // tiles proxied+cached by Eleos, real route endpoint,
        // attribution and honest degradation stay specified, and
        // the host page boots the components under /consola.
        var page = ConsoleEndpoints.BuildConsolePage(
            true, "Arlex", null, "t");
        Assert.Contains("/consola/_framework/blazor.webassembly.js", page);
        Assert.DoesNotContain("innerHTML", page);

        var spec = OnboardingEndpoints.BuildConsoleSpec(
            "https://mcp.eleoshope.org/mcp", "https://auth.eleoshope.org");
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("teselas de OpenStreetMap", flat);
        Assert.Contains("© OpenStreetMap", flat);
        Assert.Contains("Ruta real", flat);
        Assert.Contains("sin tráfico en vivo", flat);
        Assert.Contains("Ruta orientativa", flat);
        Assert.Contains("patinete por ciclovías", flat);
    }
}
