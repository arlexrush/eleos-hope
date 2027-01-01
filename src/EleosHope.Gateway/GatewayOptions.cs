using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Forwarder;

namespace EleosHope.Gateway;

/// <summary>
/// Gateway configuration (section "Gateway"). Every environment-specific
/// value comes from the environment file (.env.dev / .env.prod) through
/// environment variables (Gateway__ApiAddress, Gateway__AuthHost, ...);
/// appsettings.json carries no environment values. Defaults here are the
/// neutral local-development shape only.
/// </summary>
public sealed class GatewayOptions
{
    /// <summary>Cluster destination: where the Api listens.</summary>
    public string ApiAddress { get; set; } = "http://localhost:5080/";

    /// <summary>
    /// Host that serves /connect and /account. Empty means any host, which
    /// is what local development and the quick tunnel need (single public
    /// URL); production sets auth.eleoshope.org.
    /// </summary>
    public string AuthHost { get; set; } = string.Empty;

    // Route paths. Centralised in .env so the public surface can change
    // without touching code or appsettings.
    // Exact root: the Api landing page. Login redirects here by default,
    // so without this route the browser lands on a Gateway 404.
    public string RootPath { get; set; } = "/";
    public string ApiPath { get; set; } = "/api/{**catch-all}";
    public string McpPath { get; set; } = "/mcp/{**catch-all}";
    public string OAuthMetadataPath { get; set; } = "/.well-known/{**catch-all}";
    public string JoinPath { get; set; } = "/unirse/{**catch-all}";
    // Eleos-served Blazor console: host page, data endpoints and
    // framework files all live under /consola; MudBlazor and the
    // console css/js are public static assets under /_content,
    // /css and /js.
    public string ConsolePath { get; set; } = "/consola/{**catch-all}";
    public string ConsoleContentPath { get; set; } = "/_content/{**catch-all}";
    public string ConsoleCssPath { get; set; } = "/css/{**catch-all}";
    public string ConsoleJsPath { get; set; } = "/js/{**catch-all}";
    public string SituationRoomPath { get; set; } = "/sala/{**catch-all}";
    public string ConnectPath { get; set; } = "/connect/{**catch-all}";
    public string AccountPath { get; set; } = "/account/{**catch-all}";
    public string TelegramPath { get; set; } = "/telegram/{**catch-all}";
    public string StatusPath { get; set; } = "/estado";

    /// <summary>Fixed-window rate limit per client IP.</summary>
    public int RateLimitPermitLimit { get; set; } = 120;
    public int RateLimitWindowSeconds { get; set; } = 60;

    /// <summary>YARP cluster activity timeout; MCP streaming needs headroom.</summary>
    public int ClusterActivityTimeoutSeconds { get; set; } = 300;

    public const string ClusterId = "eleos-api";

    public IReadOnlyList<RouteConfig> BuildRoutes()
    {
        string[]? authHosts = string.IsNullOrWhiteSpace(AuthHost) ? null : [AuthHost.Trim()];
        return
        [
            Route("root", RootPath),
            Route("api", ApiPath),
            Route("mcp", McpPath),
            Route("oauth-metadata", OAuthMetadataPath),
            Route("unirse", JoinPath),
            Route("consola", ConsolePath),
            Route("consola-content", ConsoleContentPath),
            Route("consola-css", ConsoleCssPath),
            Route("consola-js", ConsoleJsPath),
            Route("sala", SituationRoomPath),
            Route("auth-connect", ConnectPath, authHosts),
            Route("auth-account", AccountPath, authHosts),
            Route("telegram", TelegramPath),
            Route("estado", StatusPath),
        ];

        static RouteConfig Route(string id, string path, string[]? hosts = null) => new()
        {
            RouteId = id,
            ClusterId = ClusterId,
            Match = new RouteMatch { Path = path, Hosts = hosts }
        };
    }

    // YARP forwards X-Forwarded-For/Proto/Host to the Api by default, so
    // the Api sees the public host (tunnel or eleoshope.org) instead of
    // the internal destination address; the Api only honours that host
    // when it matches its configured public base.
    public IReadOnlyList<ClusterConfig> BuildClusters() =>
    [
        new ClusterConfig
        {
            ClusterId = ClusterId,
            Destinations = new Dictionary<string, DestinationConfig>
            {
                ["primary"] = new() { Address = ApiAddress }
            },
            HttpRequest = new ForwarderRequestConfig
            {
                ActivityTimeout = TimeSpan.FromSeconds(ClusterActivityTimeoutSeconds)
            }
        }
    ];
}
