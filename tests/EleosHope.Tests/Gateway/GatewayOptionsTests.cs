using EleosHope.Gateway;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EleosHope.Tests.Gateway;

/// <summary>
/// Gateway routes, cluster destination and limits bind from configuration
/// (the .env file via Gateway__* variables), never from appsettings.
/// </summary>
public sealed class GatewayOptionsTests
{
    [Fact]
    public void BindsRoutesClusterAndLimitsFromEnvironmentStyleKeys()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Gateway:ApiAddress"] = "http://api:5080/",
                ["Gateway:AuthHost"] = "auth.eleoshope.org",
                ["Gateway:McpPath"] = "/mcp/{**catch-all}",
                ["Gateway:JoinPath"] = "/unirse/{**catch-all}",
                ["Gateway:RateLimitPermitLimit"] = "60",
                ["Gateway:RateLimitWindowSeconds"] = "30",
                ["Gateway:ClusterActivityTimeoutSeconds"] = "120",
            })
            .Build();

        var options = configuration.GetSection("Gateway").Get<GatewayOptions>()!;

        Assert.Equal("http://api:5080/", options.ApiAddress);
        Assert.Equal(60, options.RateLimitPermitLimit);
        Assert.Equal(30, options.RateLimitWindowSeconds);

        var routes = options.BuildRoutes();
        Assert.Equal(14, routes.Count);
        // The root route serves the Api landing page: login redirects
        // to "/" by default and must never land on a Gateway 404.
        Assert.Equal("/", routes.Single(route => route.RouteId == "root").Match.Path);
        Assert.All(routes, route => Assert.Equal(GatewayOptions.ClusterId, route.ClusterId));
        // Auth routes are host-restricted in production...
        var connect = routes.Single(route => route.RouteId == "auth-connect");
        Assert.Equal(["auth.eleoshope.org"], connect.Match.Hosts);
        // ...while the public routes match any host.
        Assert.Null(routes.Single(route => route.RouteId == "mcp").Match.Hosts);
        // Telegram webhook is public on any host; the secret header gates it.
        Assert.Equal("/telegram/{**catch-all}",
            routes.Single(route => route.RouteId == "telegram").Match.Path);
        // Eleos-served Blazor console and its public static assets.
        Assert.Equal("/consola/{**catch-all}",
            routes.Single(route => route.RouteId == "consola").Match.Path);
        Assert.Equal("/_content/{**catch-all}",
            routes.Single(route => route.RouteId == "consola-content").Match.Path);
        // Human service-status page linked from the main page.
        Assert.Equal("/estado",
            routes.Single(route => route.RouteId == "estado").Match.Path);

        var cluster = Assert.Single(options.BuildClusters());
        Assert.Equal("http://api:5080/", cluster.Destinations!["primary"].Address);
        Assert.Equal(TimeSpan.FromSeconds(120), cluster.HttpRequest!.ActivityTimeout);
    }

    [Fact]
    public void DefaultsAreNeutralLocalShapeWithAnyAuthHost()
    {
        var options = new GatewayOptions();

        Assert.Equal(string.Empty, options.AuthHost);
        Assert.All(options.BuildRoutes(), route => Assert.Null(route.Match.Hosts));
    }
}
