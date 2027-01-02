using System.Net;
using System.Security.Claims;
using System.Security.Cryptography.X509Certificates;
using EleosHope.Api.Endpoints;
using EleosHope.Api.Security;
using EleosHope.Application;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Coordination;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Infrastructure;
using EleosHope.Infrastructure.Persistence.Auth;
using EleosHope.McpTools;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using OpenIddict.Validation.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

var builder = WebApplication.CreateBuilder(args);
var authSettings = builder.Configuration.GetSection("Auth").Get<AuthSettings>() ?? new AuthSettings();
if (string.IsNullOrWhiteSpace(authSettings.Issuer) || string.IsNullOrWhiteSpace(authSettings.Resource))
    throw new InvalidOperationException(
        "Auth:Issuer and Auth:Resource are not configured. Set AUTH_ISSUER and " +
        "AUTH_RESOURCE in the environment file (.env.dev / .env.prod).");
builder.Services.Configure<AuthSettings>(builder.Configuration.GetSection("Auth"));
// Telegram notifications: values from the .env-fed "Telegram" section;
// disabled/unconfigured leaves the webhook unmapped in effect (404).
builder.Services.Configure<TelegramOptions>(builder.Configuration.GetSection("Telegram"));
// Geographic coverage waves: thresholds/response window from .env
// (Coverage__*); get_case_status reads them for the human state.
builder.Services.Configure<CoverageOptions>(builder.Configuration.GetSection("Coverage"));
// Flow videos in local SeaweedFS (S3); the Api serves them under
// /unirse/videos/ so the bucket and S3 port stay internal (.env Media__*).
builder.Services.Configure<MediaSettings>(builder.Configuration.GetSection("Media"));
builder.Services.AddHttpClient("media");
// Real console map (Arlex, 2026-12-31): OSM tiles + OSRM routes by
// vehicle, configurable (.env Map__*), cached in memory so public
// OpenStreetMap infrastructure sees light traffic. The identifying
// User-Agent is required by the OSM tile/routing usage policies.
builder.Services.Configure<MapSettings>(builder.Configuration.GetSection("Map"));
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient("map", client =>
{
    client.DefaultRequestHeaders.UserAgent.ParseAdd(
        "EleosHope/1.0 (+https://eleoshope.org; consola de ayuda vecinal)");
});

var connectionString = builder.Configuration.GetConnectionString("EleosHope")
    ?? throw new InvalidOperationException(
        "ConnectionStrings:EleosHope is not configured. Set it from the environment file (.env.dev / .env.prod).");

// Behind the Gateway (and the VM proxy + WireGuard tunnel in development):
// only trust X-Forwarded-* from explicitly configured known proxies, like
// the Gateway does. With no valid proxy configured the forwarded-headers
// middleware is not enabled at all, so spoofed X-Forwarded-* headers from
// direct clients are never honoured.
var knownProxies = (builder.Configuration.GetSection("Security:KnownProxies").Get<string[]>() ?? [])
    .Concat((builder.Configuration["Security:KnownProxiesCsv"] ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    .Select(proxy => IPAddress.TryParse(proxy, out var address) ? address : null)
    .OfType<IPAddress>()
    .ToList();
if (knownProxies.Count > 0)
{
    // The public base (tunnel URL in dev, auth/mcp.eleoshope.org in
    // production) comes from the .env file. X-Forwarded-Host from the
    // Gateway is trusted only when it is exactly one of those configured
    // hosts (AllowedHosts), so discovery announces the public base and
    // never the internal api:5080, and a spoofed host header is ignored.
    var publicBase = PublicBaseUrls.From(authSettings.Issuer, authSettings.Resource);
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
            | ForwardedHeaders.XForwardedProto
            | ForwardedHeaders.XForwardedHost;
        options.ForwardLimit = 1;
        options.AllowedHosts.Clear();
        foreach (var host in publicBase.AllowedHosts)
            options.AllowedHosts.Add(host);
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        foreach (var proxy in knownProxies)
            options.KnownProxies.Add(proxy);
    });
}

builder.Services.AddApplication();
builder.Services.AddInfrastructure(connectionString);
builder.Services.AddEleosMcpTools();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentActor, ClaimsCurrentActor>();
// Eleos-served console (2026-12-31): the web session confirmed at
// join/authorise carries actor + active-mandate scopes, like the
// agent token; no manual volunteer login is introduced.
builder.Services.AddScoped<Microsoft.AspNetCore.Authentication.IClaimsTransformation,
    ActorClaimsTransformation>();
// Persist DataProtection keys outside the container (volume via
// DATA_PROTECTION_KEYS_PATH in .env): without this, every api recreate
// invalidates antiforgery and auth cookies issued before it, which
// surfaced as antiforgery failures on login/join forms via the tunnel.
var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("EleosHope");
var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (string.IsNullOrWhiteSpace(keysPath))
{
    // Outside compose (local dotnet run) still persist under the
    // user profile instead of the ephemeral default, so cookies
    // survive restarts there too. Compose sets the volume path.
    keysPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "EleosHope", "DataProtection-Keys");
}
dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
// Console identity is bound to the agent owner who granted the
// OAuth mandate (Arlex, 2026-12-29): no password login inside the
// console and no cross-site console session, so session and
// antiforgery cookies always stay SameSite=Lax.
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = "eleoshope.antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
});

// Identity: accounts only. Roles/mandates live in the domain Actor.
builder.Services
    .AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 10;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<AuthDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "eleoshope.auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.LoginPath = "/account/login";
    // Persistent session (Arlex, 2026-12-17): once logged in, the person
    // should not have to log in again. 30-day sliding cookie; the agent
    // connection itself lives on the rotating refresh token below.
    options.ExpireTimeSpan = TimeSpan.FromDays(30);
    options.SlidingExpiration = true;
});

// OpenIddict: authorization server (auth.eleoshope.org) + local validation.
builder.Services.AddOpenIddict()
    .AddCore(options =>
    {
        options.UseEntityFrameworkCore()
            .UseDbContext<AuthDbContext>();
    })
    .AddServer(options =>
    {
        options.SetIssuer(new Uri(authSettings.Issuer));
        options.SetAuthorizationEndpointUris("/connect/authorize");
        options.SetTokenEndpointUris("/connect/token");

        // OAuth 2.1: authorization code + PKCE only, refresh with rotation.
        options.AllowAuthorizationCodeFlow();
        options.AllowRefreshTokenFlow();
        options.RequireProofKeyForCodeExchange();

        // RFC 8707: MCP clients send resource=<mcp url>; OpenIddict rejects
        // unknown resources with invalid_target unless registered here.
        options.RegisterResources(authSettings.Resource);

        options.RegisterScopes(
            global::OpenIddict.Abstractions.OpenIddictConstants.Scopes.OpenId,
            global::OpenIddict.Abstractions.OpenIddictConstants.Scopes.Profile,
            global::OpenIddict.Abstractions.OpenIddictConstants.Scopes.OfflineAccess,
            global::EleosHope.Application.Abstractions.Scopes.CasesReport,
            global::EleosHope.Application.Abstractions.Scopes.CasesReadOwn,
            global::EleosHope.Application.Abstractions.Scopes.CapacityPublish,
            global::EleosHope.Application.Abstractions.Scopes.CommitmentsRespond,
            global::EleosHope.Application.Abstractions.Scopes.CoordinationManage,
            global::EleosHope.Application.Abstractions.Scopes.SituationReadAggregate);

        options.SetAccessTokenLifetime(TimeSpan.FromMinutes(15));
        // Rotating refresh token (OpenIddict rotates on every use):
        // the console reuses its connection across sessions and only
        // asks for login again on real revocation/expiry (90 days
        // without use, suspension, or explicit sign-out).
        options.SetRefreshTokenLifetime(TimeSpan.FromDays(90));
        options.SetAuthorizationCodeLifetime(TimeSpan.FromMinutes(5));

        var hasSigning = !string.IsNullOrWhiteSpace(authSettings.SigningCertificatePath);
        var hasEncryption = !string.IsNullOrWhiteSpace(authSettings.EncryptionCertificatePath);
        if (hasSigning != hasEncryption)
            throw new InvalidOperationException(
                "Auth signing and encryption certificates must be configured together.");
        if (hasSigning)
        {
            // Configured certificates (mounted files / secrets), never
            // from the repository. Rotate by adding the new
            // certificate before removing the old one.
            options.AddSigningCertificate(LoadCertificate(
                authSettings.SigningCertificatePath, authSettings.SigningCertificatePassword, "signing"));
            options.AddEncryptionCertificate(LoadCertificate(
                authSettings.EncryptionCertificatePath, authSettings.EncryptionCertificatePassword, "encryption"));
        }
        else if (builder.Environment.IsDevelopment())
        {
            // Persisted development certificates, generated once in
            // a volume (AUTH_DEVELOPMENT_CERTIFICATE_DIRECTORY).
            // OpenIddict's AddDevelopment*Certificate kept them in
            // the container user store, off every volume, so each
            // Api recreate minted new keys and invalidated every
            // agent session (401) although tokens live in PostgreSQL.
            var certificateDirectory = string.IsNullOrWhiteSpace(authSettings.DevelopmentCertificateDirectory)
                ? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "EleosHope", "AuthCertificates")
                : authSettings.DevelopmentCertificateDirectory;
            options.AddSigningCertificate(
                PersistentDevelopmentCertificates.LoadOrCreate(certificateDirectory, "signing"));
            options.AddEncryptionCertificate(
                PersistentDevelopmentCertificates.LoadOrCreate(certificateDirectory, "encryption"));
        }
        else
        {
            throw new InvalidOperationException(
                "Auth signing/encryption certificate paths are not configured for production.");
        }

        // Advertise dynamic client registration in the AS metadata.
        options.AddEventHandler<OpenIddict.Server.OpenIddictServerEvents.HandleConfigurationRequestContext>(builder =>
            builder.UseInlineHandler(context =>
            {
                context.Metadata["registration_endpoint"] =
                    new Uri(new Uri(authSettings.Issuer), "connect/register").ToString();
                return default;
            }));

        var aspNetCore = options.UseAspNetCore()
            .EnableAuthorizationEndpointPassthrough()
            .EnableTokenEndpointPassthrough();
        if (builder.Environment.IsDevelopment())
            aspNetCore.DisableTransportSecurityRequirement();
    })
    .AddValidation(options =>
    {
        // Same host issues and validates; audience is the MCP resource.
        options.UseLocalServer();
        options.AddAudiences(authSettings.Resource);
        options.UseAspNetCore();
    });

// One policy per scope; handlers still enforce role + ownership.
builder.Services.AddAuthorization(options =>
{
    foreach (var scope in RoleScopes.All)
    {
        options.AddPolicy("scope:" + scope, policy => policy
            .AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .RequireAssertion(context => context.User
                .FindAll(EleosClaims.Scope)
                .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Contains(scope)));
    }
});

// Web auth forms (login/register): fixed window per IP on top
// of Identity lockout, so credential stuffing meets a wall first.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(ConsoleSession.RateLimitPolicy, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

builder.Services.AddHostedService<AuthSeeder>();

builder.Services.AddCors(options =>
{
    // MCP Inspector runs in the browser on another localhost origin
    // and fetches OAuth metadata directly; Development only, no
    // credentials. Origins from the environment file.
    var corsOrigins = builder.Environment.IsDevelopment()
        ? (builder.Configuration["Cors:AllowedOriginsCsv"] ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        : [];
    options.AddPolicy("mcp-inspector", policy => policy
        .WithOrigins(corsOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod());
});

var app = builder.Build();

if (knownProxies.Count > 0)
    app.UseForwardedHeaders();
// Endpoint metadata selects the policy: mcp-inspector
// (Development) on OAuth metadata. No CORS with credentials:
// the console never holds a cookie session.
app.UseCors();
app.UseRateLimiter();
// Unknown cached client_id (registered against another
// instance/database): answer invalid_client / human recovery
// page before OpenIddict's ID2052 dead end, so the agent
// re-registers instead of looping on reauthorization. This
// must run BEFORE UseAuthentication (Copilot PR #96):
// OpenIddict rejects an unknown client_id inside
// UseAuthentication, before endpoint passthrough, so a
// recovery middleware after it never sees the request. The
// middleware authenticates the Identity cookie explicitly
// when it paints the human recovery page.
app.UseMiddleware<UnknownClientRecovery>();
app.UseAuthentication();
// Embed session (Arlex, 2026-12-31): inside the agent's cross-site
// frame the Lax session cookie does not travel, so /consola also
// accepts the partitioned embed cookie redeemed from a one-time
// pass tied to the owner's mandate. Console paths only.
app.UseConsoleEmbedSession();
app.UseAuthorization();
// Blazor console frontend (Arlex, 2027-01-01): WebAssembly
// components + MudBlazor, served by Eleos itself. Framework files
// live under /consola so the embed cookie path and the Gateway
// route cover them; _content/css/js are public static assets with
// no session data. The console data itself still comes only from
// the authenticated /consola endpoints.
app.UseBlazorFrameworkFiles("/consola");
app.UseStaticFiles();

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "EleosHope.Api" }));
// Human service status behind «Estado del servicio» (Arlex,
// 2026-12-20): the link used to land on raw JSON and feel like it
// went nowhere. /health stays the machine probe.
app.MapGet("/estado", (HttpContext context, IAntiforgery antiforgery) =>
{
    var signedIn = context.User.Identity?.IsAuthenticated == true;
    var token = signedIn ? antiforgery.GetAndStoreTokens(context).RequestToken : null;
    return Results.Content(
        HomePage.StatusPage(signedIn, token, PageShell.SessionNav.FromUser(context.User).DisplayName, PageShell.SessionNav.FromUser(context.User).Email), "text/html; charset=utf-8");
});
// Session-aware root and volunteer main page: signed-in people land
// here after login/registration with real navigation; anonymous
// visitors see join/login. Also the post-login redirect target.
app.MapGet("/", async (HttpContext context, IAntiforgery antiforgery,
    IActorRepository actors, CancellationToken cancellationToken) =>
{
    var signedIn = context.User.Identity?.IsAuthenticated == true;
    string? displayName = null, role = null, token = null;
    if (signedIn)
    {
        token = antiforgery.GetAndStoreTokens(context).RequestToken;
        var subject = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var actor = subject is null
            ? null
            : await actors.GetBySubjectIdAsync(subject, cancellationToken);
        displayName = actor?.DisplayName ?? context.User.Identity?.Name;
        role = actor?.Role.ToPersistedName();
    }
    return Results.Content(
        HomePage.Build(signedIn, displayName, role, token, PageShell.SessionNav.FromUser(context.User).Email),
        "text/html; charset=utf-8");
});
app.MapAccountEndpoints();
app.MapConsoleEndpoints();
app.MapOnboardingEndpoints();
app.MapAuthorizationEndpoints();
app.MapClientRegistrationEndpoints();
app.MapTelegramEndpoints();
app.MapSituationRoomEndpoints();

// MCP over stateless Streamable HTTP, bearer token only (no cookies).
app.MapMcp("/mcp").RequireAuthorization(new AuthorizeAttribute
{
    AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme
});

app.Run();

static X509Certificate2 LoadCertificate(string? path, string? password, string purpose)
{
    if (string.IsNullOrWhiteSpace(path))
        throw new InvalidOperationException(
            $"Auth:{purpose} certificate path is not configured for production.");
    return X509CertificateLoader.LoadPkcs12FromFile(path, password);
}
