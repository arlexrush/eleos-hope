using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using EleosHope.Gateway;

var builder = WebApplication.CreateBuilder(args);

// Detras del proxy de la VM + tunel WireGuard, sin esto todos los clientes
// compartirian la IP del proxy y el rate limiting seria global. Solo se
// acepta X-Forwarded-For de proxies conocidos (Security:KnownProxies).
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
        | ForwardedHeaders.XForwardedProto
        | ForwardedHeaders.XForwardedHost;
    options.ForwardLimit = 1;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    // Known proxies come from the environment file: either the array form
    // (Security__KnownProxies__0=...) or the CSV form
    // (Security__KnownProxiesCsv=10.77.0.1,127.0.0.1).
    var knownProxies = (builder.Configuration.GetSection("Security:KnownProxies").Get<string[]>() ?? [])
        .Concat((builder.Configuration["Security:KnownProxiesCsv"] ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    foreach (var proxy in knownProxies)
    {
        if (IPAddress.TryParse(proxy, out var address))
        {
            options.KnownProxies.Add(address);
        }
    }
});

// All gateway routes, cluster destination and limits come from the
// environment file (.env.dev / .env.prod) via Gateway__* variables.
var gateway = builder.Configuration.GetSection("Gateway").Get<GatewayOptions>() ?? new GatewayOptions();
builder.Services.Configure<GatewayOptions>(builder.Configuration.GetSection("Gateway"));

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = gateway.RateLimitPermitLimit,
                Window = TimeSpan.FromSeconds(gateway.RateLimitWindowSeconds),
                QueueLimit = 0
            }));
});

builder.Services
    .AddReverseProxy()
    .LoadFromMemory(gateway.BuildRoutes(), gateway.BuildClusters());

var app = builder.Build();

app.UseForwardedHeaders();

app.Use(async (context, next) =>
{
    var correlationId = context.Request.Headers["X-Correlation-Id"].FirstOrDefault()
        ?? Guid.NewGuid().ToString("N");
    context.Items["CorrelationId"] = correlationId;
    context.Response.Headers["X-Correlation-Id"] = correlationId;
    await next();
});

app.UseRateLimiter();
app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "EleosHope.Gateway" }));
app.MapReverseProxy();

app.Run();
