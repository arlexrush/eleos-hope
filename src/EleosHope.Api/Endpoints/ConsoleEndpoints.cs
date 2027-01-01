using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Coordination;
using EleosHope.Application.Features.Providers;
using EleosHope.Domain.Audit.Enums;
using EleosHope.Api.Security;
using EleosHope.Application.Features.Identity;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Providers.Enums;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// The Eleos console, served by Eleos itself (Arlex, 2026-12-31:
/// «este tipo de consola por especificaciones no funciona»). One
/// single console, identical for everyone, next to /unirse; the
/// personal agent no longer builds any interface — it presents this
/// page (link, or embedded where its environment allows) and stays
/// for chat: report, offer, proactive email/Telegram notices,
/// confirm. Frontend in Blazor components with MudBlazor styles
/// and reactive state (Arlex, 2027-01-01, spec v4.9), hosted by
/// this Api; the endpoints below are unchanged. Identity is the same account confirmed when joining /
/// authorising the agent (cookie session enriched with actor +
/// active mandate by ActorClaimsTransformation): no manual volunteer
/// login, no password, nobody acts as another account. App-minimal:
/// header with logo + authenticated user only, the report flow
/// advancing by real server states, map from the report with the
/// orientative route after departure, addresses and resources for
/// monitor/provider after acceptance, page &lt;-&gt; console
/// navigation, and silent datum-by-datum updates that never repaint
/// the page or interrupt reading. Anti-simulation: every state,
/// step, pin and button comes from real server data; buttons map to
/// real endpoints that re-check scope, role and ownership.
/// </summary>
public static class ConsoleEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static void MapConsoleEndpoints(this WebApplication app)
    {
        app.MapGet("/consola", PageAsync);
        app.MapGet("/consola/datos", DataAsync);
        // Real map (Arlex, 2026-12-31): OSM tiles proxied and cached
        // by the Api, and the real route by vehicle for one
        // commitment. The exact point only ever travels after
        // acceptance, to the reporting monitor and the accepting
        // provider; the route itself only after departure.
        app.MapGet("/consola/mapa/tesela/{z:int}/{x:int}/{y:int}.png", TileAsync);
        app.MapGet("/consola/compromisos/{commitmentId:guid}/ruta", RouteAsync);
        // Catalogue pages (Arlex, 2026-12-31): paginated available
        // resources and emitted reports, both ordered by distance,
        // in the footer navigation next to Consola and Página.
        app.MapGet("/consola/recursos", CatalogAsync);
        app.MapGet("/consola/reportes", ReportsAsync);
        app.MapGet("/consola/recursos/imagen/{key}", OfferImageAsync);
        app.MapPost("/consola/recursos/{offerId:guid}/imagen", UploadOfferImageAsync);
        app.MapPost("/consola/compromisos/{commitmentId:guid}/aceptar", AcceptAsync);
        app.MapPost("/consola/compromisos/{commitmentId:guid}/rechazar",
            (Guid commitmentId, HttpContext context, IAntiforgery antiforgery,
                DeclineInvitationHandler handler, CancellationToken cancellationToken) =>
                ActionAsync(context, antiforgery,
                    () => handler.HandleAsync(new DeclineInvitationCommand(commitmentId), cancellationToken)));
        app.MapPost("/consola/compromisos/{commitmentId:guid}/salida",
            (Guid commitmentId, HttpContext context, IAntiforgery antiforgery,
                ConfirmResourceDepartureHandler handler, CancellationToken cancellationToken) =>
                ActionAsync(context, antiforgery,
                    () => handler.HandleAsync(
                        new ConfirmResourceDepartureCommand(commitmentId, ConfirmationChannel.Console),
                        cancellationToken)));
        app.MapPost("/consola/compromisos/{commitmentId:guid}/llegada",
            (Guid commitmentId, HttpContext context, IAntiforgery antiforgery,
                ConfirmResourceArrivalHandler handler, CancellationToken cancellationToken) =>
                ActionAsync(context, antiforgery,
                    () => handler.HandleAsync(
                        new ConfirmResourceArrivalCommand(commitmentId, ConfirmationChannel.Console),
                        cancellationToken)));
    }

    private static async Task<IResult> PageAsync(
        HttpContext context, IAntiforgery antiforgery,
        IActorRepository actors, IConsoleEmbedPassRepository passes,
        IDataProtectionProvider dataProtection, IClock clock,
        ILoggerFactory loggerFactory, CancellationToken cancellationToken)
    {
        // Embeddable in the agent's environment where the host allows
        // framing a URL. Inside a cross-site frame the SameSite=Lax
        // session cookie does not travel, so the agent presents a
        // one-time pass tied to the owner's mandate
        // (/consola?pase=…, Arlex 2026-12-31): redeemed exactly once
        // here, inside the frame, for a partitioned embed session
        // cookie, then redirected to the clean /consola so the pass
        // leaves the URL. An invalid, expired or reused pass renders
        // the honest anonymous page with the top-level open — the
        // fallback when a platform cannot embed at all.
        context.Response.Headers.ContentSecurityPolicy = "frame-ancestors https:";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers.CacheControl = "no-store";

        var pass = context.Request.Query["pase"].ToString();
        var passRejected = false;
        if (!string.IsNullOrEmpty(pass))
        {
            var redeemed = await passes.TryRedeemByHashAsync(
                IssueConsoleEmbedPassHandler.Hash(pass),
                clock.UtcNow, cancellationToken);
            var actor = redeemed is null
                ? null
                : await actors.GetByIdAsync(redeemed.ActorId, cancellationToken);
            var mandateActive = actor?.Mandates.Any(
                m => m.Id == redeemed!.MandateId && m.IsActive) == true;
            if (redeemed is not null && actor is not null && mandateActive)
            {
                ConsoleEmbedSession.Issue(context, dataProtection,
                    actor.SubjectId, actor.Id, redeemed.MandateId, clock.UtcNow);
                loggerFactory.CreateLogger("EleosHope.ConsoleEmbed")
                    .LogInformation(
                        "Console embed pass redeemed for actor {ActorId} under mandate {MandateId}.",
                        actor.Id, redeemed.MandateId);
                return Results.Redirect("/consola");
            }
            // Audit the rejection without ever logging the pass.
            loggerFactory.CreateLogger("EleosHope.ConsoleEmbed")
                .LogWarning("Console embed pass rejected (unknown, expired, reused or mandate inactive).");
            passRejected = true;
        }

        var signedIn = context.User.Identity?.IsAuthenticated == true;
        string? displayName = null, email = null, token = null;
        if (signedIn)
        {
            token = antiforgery.GetAndStoreTokens(context).RequestToken;
            var subject = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            var actor = subject is null
                ? null
                : await actors.GetBySubjectIdAsync(subject, cancellationToken);
            displayName = actor?.DisplayName ?? context.User.Identity?.Name;
            var session = PageShell.SessionNav.FromUser(context.User);
            email = session.Email;
            if (email is not null && email.EndsWith("@eleos.local", StringComparison.OrdinalIgnoreCase))
                email = null; // internal filler, never the person's email
        }
        return Results.Content(
            BuildConsolePage(signedIn, displayName, email, token, passRejected),
            "text/html; charset=utf-8");
    }

    private sealed record AcceptBody(
        string? PickupAddress, double? PickupLatitude,
        double? PickupLongitude, string? Vehicle);

    /// <summary>Console accept (Arlex, 2026-12-31): the provider
    /// declares the precise pickup address of the resources and the
    /// vehicle that will carry them, so the map route is drawn by
    /// vehicle. Both are required here; nothing is invented.</summary>
    private static async Task<IResult> AcceptAsync(
        Guid commitmentId, HttpContext context, IAntiforgery antiforgery,
        AcceptCommitmentHandler handler, CancellationToken cancellationToken)
    {
        AcceptBody? body = null;
        if (context.Request.ContentLength is > 0)
        {
            try { body = await context.Request.ReadFromJsonAsync<AcceptBody>(JsonOptions, cancellationToken); }
            catch (JsonException) { body = null; }
        }
        if (string.IsNullOrWhiteSpace(body?.PickupAddress)
            || !Enum.TryParse<TransportMode>(body.Vehicle, true, out var vehicle)
            || !Enum.IsDefined(vehicle))
            return Results.Json(
                new { error = "accept.pickup", message =
                    "Para aceptar, indica la dirección precisa de los recursos y el vehículo que los llevará." },
                JsonOptions, statusCode: StatusCodes.Status400BadRequest);
        return await ActionAsync(context, antiforgery,
            () => handler.HandleAsync(new AcceptCommitmentCommand(
                commitmentId, body.PickupAddress, body.PickupLatitude,
                body.PickupLongitude, vehicle), cancellationToken));
    }

    private static async Task<IResult> CatalogAsync(
        HttpContext context, ResourceCatalogHandler handler,
        CancellationToken cancellationToken)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return Results.Json(
                new { error = "auth.required", message = "Sin sesión en Eleos." },
                JsonOptions, statusCode: StatusCodes.Status401Unauthorized);
        var q = context.Request.Query;
        var result = await handler.HandleAsync(new ResourceCatalogQuery(
            int.TryParse(q["pagina"], out var page) ? page : 1,
            12,
            double.TryParse(q["lat"], System.Globalization.CultureInfo.InvariantCulture, out var lat) ? lat : null,
            double.TryParse(q["lon"], System.Globalization.CultureInfo.InvariantCulture, out var lon) ? lon : null),
            cancellationToken);
        return result.IsFailure
            ? Results.Json(new { error = result.Error.Code, message = result.Error.Message },
                JsonOptions, statusCode: StatusFor(result.Error.Code))
            : Results.Json(result.Value, JsonOptions);
    }

    private static async Task<IResult> ReportsAsync(
        HttpContext context, ReportsCatalogHandler handler,
        CancellationToken cancellationToken)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return Results.Json(
                new { error = "auth.required", message = "Sin sesión en Eleos." },
                JsonOptions, statusCode: StatusCodes.Status401Unauthorized);
        var q = context.Request.Query;
        var result = await handler.HandleAsync(new ReportsCatalogQuery(
            int.TryParse(q["pagina"], out var page) ? page : 1,
            12,
            double.TryParse(q["lat"], System.Globalization.CultureInfo.InvariantCulture, out var lat) ? lat : null,
            double.TryParse(q["lon"], System.Globalization.CultureInfo.InvariantCulture, out var lon) ? lon : null),
            cancellationToken);
        return result.IsFailure
            ? Results.Json(new { error = result.Error.Code, message = result.Error.Message },
                JsonOptions, statusCode: StatusFor(result.Error.Code))
            : Results.Json(result.Value, JsonOptions);
    }

    private static readonly System.Text.RegularExpressions.Regex ImageKeyPattern =
        new("^[A-Za-z0-9][A-Za-z0-9._-]{0,120}$");

    /// <summary>Serves one catalogue image from SeaweedFS. Session
    /// required, key whitelisted, bucket never public: images of
    /// resources only, never people or exact locations.</summary>
    private static async Task OfferImageAsync(
        HttpContext context, string key,
        IOptions<MediaSettings> media, IHttpClientFactory httpFactory)
    {
        if (context.User.Identity?.IsAuthenticated != true || !ImageKeyPattern.IsMatch(key))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        var settings = media.Value;
        var uri = settings.S3Endpoint.TrimEnd('/') + "/" + settings.Bucket
            + "/" + settings.OfferImagesPrefix.Trim('/') + "/" + key;
        try
        {
            using var response = await httpFactory.CreateClient("media")
                .GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, context.RequestAborted);
            if (!response.IsSuccessStatusCode)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
            context.Response.ContentType = key.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                ? "image/png"
                : key.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)
                    ? "image/webp" : "image/jpeg";
            context.Response.Headers.CacheControl = "private, max-age=3600";
            await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
        }
        catch (Exception) when (!context.RequestAborted.IsCancellationRequested)
        {
            if (!context.Response.HasStarted)
                context.Response.StatusCode = StatusCodes.Status404NotFound;
        }
    }

    /// <summary>Uploads the resource photo of the provider's own
    /// offer card to SeaweedFS (SigV4 PUT, credentials from .env).
    /// Ownership re-checked; type by magic bytes, 5 MB ceiling;
    /// image of the resource only — the console says so.</summary>
    private static async Task<IResult> UploadOfferImageAsync(
        Guid offerId, HttpContext context, IAntiforgery antiforgery,
        IProviderRepository providers, ICurrentActor current,
        IUnitOfWork unitOfWork, IOptions<MediaSettings> media,
        IHttpClientFactory httpFactory, CancellationToken cancellationToken)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return Results.Json(
                new { error = "auth.required", message = "Sin sesión en Eleos." },
                JsonOptions, statusCode: StatusCodes.Status401Unauthorized);
        if (!await IsCsrfValidAsync(context, antiforgery))
            return Results.Json(
                new { error = "antiforgery", message = "Vuelve a intentarlo desde tu consola de Eleos." },
                JsonOptions, statusCode: StatusCodes.Status400BadRequest);
        var settings = media.Value;
        if (string.IsNullOrWhiteSpace(settings.AccessKey)
            || string.IsNullOrWhiteSpace(settings.SecretKey))
            return Results.Json(
                new { error = "media.unconfigured", message =
                    "El almacenamiento de imágenes no está configurado en este servidor." },
                JsonOptions, statusCode: StatusCodes.Status503ServiceUnavailable);
        var mine = (await providers.ListAsync(cancellationToken))
            .FirstOrDefault(p => p.ActorId == current.ActorId
                && p.CapacityOffers.Any(o => o.Id == offerId));
        var offer = mine?.CapacityOffers.FirstOrDefault(o => o.Id == offerId);
        if (offer is null)
            return Results.Json(
                new { error = "offer.not_found", message = "Esa oferta no es tuya." },
                JsonOptions, statusCode: StatusCodes.Status404NotFound);
        var file = context.Request.HasFormContentType
            ? context.Request.Form.Files.FirstOrDefault() : null;
        if (file is null || file.Length is 0 or > 5 * 1024 * 1024)
            return Results.Json(
                new { error = "image.size", message = "Elige una imagen de hasta 5 MB." },
                JsonOptions, statusCode: StatusCodes.Status400BadRequest);
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.ToArray();
        var ext = bytes.Length > 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 ? "jpg"
            : bytes.Length > 4 && bytes[0] == 0x89 && bytes[1] == 0x50 ? "png"
            : bytes.Length > 12 && bytes[8] == (byte)'W' && bytes[9] == (byte)'E' ? "webp"
            : null;
        if (ext is null)
            return Results.Json(
                new { error = "image.type", message = "La imagen debe ser JPG, PNG o WebP." },
                JsonOptions, statusCode: StatusCodes.Status400BadRequest);
        var key = offerId.ToString("N") + "." + ext;
        var put = await S3PutAsync(settings, httpFactory,
            settings.OfferImagesPrefix.Trim('/') + "/" + key, bytes,
            ext == "png" ? "image/png" : ext == "webp" ? "image/webp" : "image/jpeg",
            cancellationToken);
        if (!put)
            return Results.Json(
                new { error = "media.upload", message =
                    "Eleos no pudo guardar la imagen ahora. Inténtalo otra vez." },
                JsonOptions, statusCode: StatusCodes.Status502BadGateway);
        offer.SetImageKey(key);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Results.Json(new { imageKey = key }, JsonOptions);
    }

    /// <summary>Minimal SigV4 PUT for SeaweedFS S3 (path style).</summary>
    private static async Task<bool> S3PutAsync(
        MediaSettings settings, IHttpClientFactory httpFactory,
        string objectKey, byte[] bytes, string contentType,
        CancellationToken cancellationToken)
    {
        var endpoint = new Uri(settings.S3Endpoint.TrimEnd('/'));
        var path = "/" + settings.Bucket + "/" + objectKey;
        var now = DateTimeOffset.UtcNow;
        var amzDate = now.ToString("yyyyMMddTHHmmssZ");
        var dateStamp = now.ToString("yyyyMMdd");
        var payloadHash = Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
        var canonicalHeaders =
            $"content-type:{contentType}\nhost:{endpoint.Authority}\nx-amz-content-sha256:{payloadHash}\nx-amz-date:{amzDate}\n";
        const string signedHeaders = "content-type;host;x-amz-content-sha256;x-amz-date";
        var canonicalRequest = $"PUT\n{path}\n\n{canonicalHeaders}\n{signedHeaders}\n{payloadHash}";
        var scope = $"{dateStamp}/us-east-1/s3/aws4_request";
        var stringToSign = "AWS4-HMAC-SHA256\n" + amzDate + "\n" + scope + "\n"
            + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(canonicalRequest))).ToLowerInvariant();
        static byte[] Hmac(byte[] key, string data) =>
            System.Security.Cryptography.HMACSHA256.HashData(
                key, System.Text.Encoding.UTF8.GetBytes(data));
        var signingKey = Hmac(Hmac(Hmac(Hmac(
            System.Text.Encoding.UTF8.GetBytes("AWS4" + settings.SecretKey),
            dateStamp), "us-east-1"), "s3"), "aws4_request");
        var signature = Convert.ToHexString(Hmac(signingKey, stringToSign)).ToLowerInvariant();
        using var request = new HttpRequestMessage(HttpMethod.Put,
            settings.S3Endpoint.TrimEnd('/') + path);
        request.Content = new ByteArrayContent(bytes);
        request.Content.Headers.ContentType =
            System.Net.Http.Headers.MediaTypeHeaderValue.Parse(contentType);
        request.Headers.TryAddWithoutValidation("x-amz-content-sha256", payloadHash);
        request.Headers.TryAddWithoutValidation("x-amz-date", amzDate);
        request.Headers.TryAddWithoutValidation("Authorization",
            $"AWS4-HMAC-SHA256 Credential={settings.AccessKey}/{scope}, " +
            $"SignedHeaders={signedHeaders}, Signature={signature}");
        try
        {
            using var response = await httpFactory.CreateClient("media")
                .SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private static async Task<IResult> DataAsync(
        HttpContext context, ListMyIncidentsHandler handler,
        CancellationToken cancellationToken)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return Results.Json(
                new { error = "auth.required", message = "Sin sesión en Eleos." },
                JsonOptions, statusCode: StatusCodes.Status401Unauthorized);
        var result = await handler.HandleAsync(new ListMyIncidentsQuery(), cancellationToken);
        if (result.IsFailure)
            return Results.Json(
                new { error = result.Error.Code, message = result.Error.Message },
                JsonOptions, statusCode: StatusFor(result.Error.Code));
        return Results.Json(result.Value, JsonOptions);
    }

    /// <summary>Proxies one OpenStreetMap tile, cached in memory.
    /// Session required and coordinates range-checked, so this is
    /// never an open proxy; the browser never talks to the tile
    /// service directly and the exact area is not tied to a person.
    /// A failed tile is a 404 and the map degrades honestly.</summary>
    private static async Task TileAsync(
        HttpContext context, int z, int x, int y,
        IOptions<MapSettings> map, IHttpClientFactory httpFactory,
        IMemoryCache cache)
    {
        if (context.User.Identity?.IsAuthenticated != true
            || !MapRouting.IsValidTile(z, x, y))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        var settings = map.Value;
        var cacheKey = $"tile:{settings.TileUrlTemplate}:{z}/{x}/{y}";
        if (!cache.TryGetValue<byte[]>(cacheKey, out var bytes) || bytes is null)
        {
            var url = settings.TileUrlTemplate
                .Replace("{z}", z.ToString()).Replace("{x}", x.ToString())
                .Replace("{y}", y.ToString());
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(
                    context.RequestAborted);
                cts.CancelAfter(TimeSpan.FromSeconds(
                    Math.Clamp(settings.TimeoutSeconds, 1, 30)));
                bytes = await httpFactory.CreateClient("map")
                    .GetByteArrayAsync(url, cts.Token);
                if (bytes.Length == 0)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                cache.Set(cacheKey, bytes, TimeSpan.FromHours(
                    Math.Clamp(settings.TileCacheHours, 1, 24 * 30)));
            }
            catch (Exception) when (!context.RequestAborted.IsCancellationRequested)
            {
                if (!context.Response.HasStarted)
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
        }
        context.Response.ContentType = "image/png";
        context.Response.Headers.CacheControl = "private, max-age=86400";
        await context.Response.Body.WriteAsync(bytes, context.RequestAborted);
    }

    /// <summary>
    /// Real route by vehicle for one commitment (Arlex, 2026-12-31):
    /// bicycle/scooter over cycleways, foot over pedestrian ways,
    /// motorcycle/car/van over the carriageway, from a configurable
    /// OSRM-compatible service, cached. Coordinates come from the
    /// server's own incident data — never from the request — and the
    /// route exists only after departure is confirmed, for the
    /// reporting monitor and the accepting provider alone. When the
    /// service does not answer, <c>available:false</c> and the
    /// console draws the orientative line and says so: no invented
    /// streets or ETA.
    /// </summary>
    private static async Task<IResult> RouteAsync(
        Guid commitmentId, HttpContext context,
        ListMyIncidentsHandler incidents, IOptions<MapSettings> map,
        IHttpClientFactory httpFactory, IMemoryCache cache,
        CancellationToken cancellationToken)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return Results.Json(
                new { error = "auth.required", message = "Sin sesión en Eleos." },
                JsonOptions, statusCode: StatusCodes.Status401Unauthorized);
        var result = await incidents.HandleAsync(
            new ListMyIncidentsQuery(), cancellationToken);
        if (result.IsFailure)
            return Results.Json(
                new { error = result.Error.Code, message = result.Error.Message },
                JsonOptions, statusCode: StatusFor(result.Error.Code));
        var incident = result.Value.Active
            .Concat(result.Value.AwaitingConfirmation)
            .FirstOrDefault(i => i.Resources.Any(r => r.CommitmentId == commitmentId));
        var resource = incident?.Resources
            .FirstOrDefault(r => r.CommitmentId == commitmentId);
        // Not this person's commitment, or the exact point is not
        // theirs to see yet: indistinguishable 404, nothing leaks.
        if (incident is null || resource is null
            || incident.DeliveryPoint is null
            || resource.OriginLatitude is null
            || resource.OriginLongitude is null
            || resource.Vehicle is null
            || resource.Status is not (CommitmentStatus.DepartureConfirmed
                or CommitmentStatus.ArrivalConfirmed))
            return Results.Json(
                new { available = false, reason = "not_yet" },
                JsonOptions, statusCode: StatusCodes.Status404NotFound);
        var settings = map.Value;
        var vehicle = resource.Vehicle.Value;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var cacheKey = string.Create(inv,
            $"route:{commitmentId}:{vehicle}:" +
            $"{resource.OriginLatitude:F5},{resource.OriginLongitude:F5}>" +
            $"{incident.DeliveryPoint.Latitude:F5},{incident.DeliveryPoint.Longitude:F5}");
        if (cache.TryGetValue<MapRouting.Route>(cacheKey, out var cached)
            && cached is not null)
            return Results.Json(RoutePayload(cached, settings), JsonOptions);
        MapRouting.Route? route = null;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(
                Math.Clamp(settings.TimeoutSeconds, 1, 30)));
            var json = await httpFactory.CreateClient("map").GetStringAsync(
                MapRouting.RouteUrl(settings, vehicle,
                    resource.OriginLatitude.Value, resource.OriginLongitude.Value,
                    incident.DeliveryPoint.Latitude, incident.DeliveryPoint.Longitude),
                cts.Token);
            route = MapRouting.ParseOsrm(MapRouting.ProfileFor(vehicle), json);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            route = null; // honest degradation below, never invented
        }
        if (route is null)
            return Results.Json(
                new { available = false, reason = "routing_unavailable",
                    profile = MapRouting.ProfileFor(vehicle) },
                JsonOptions);
        cache.Set(cacheKey, route, TimeSpan.FromMinutes(
            Math.Clamp(settings.RouteCacheMinutes, 1, 24 * 60)));
        return Results.Json(RoutePayload(route, settings), JsonOptions);
    }

    private static object RoutePayload(MapRouting.Route route, MapSettings settings) =>
        new
        {
            available = true,
            profile = route.Profile,
            geometry = route.Geometry,
            distanceMeters = route.DistanceMeters,
            durationSeconds = route.DurationSeconds,
            attribution = settings.Attribution
        };

    /// <summary>
    /// CSRF defence for console posts. Normal session: antiforgery
    /// token + cookie pair. Embed session: the antiforgery cookie is
    /// SameSite=Lax and does not travel in the cross-site frame, so
    /// the console script must send a custom header instead — a
    /// cross-site attacker cannot add custom headers without a CORS
    /// preflight Eleos never grants, and the embed cookie itself is
    /// partitioned to this frame.
    /// </summary>
    private static async Task<bool> IsCsrfValidAsync(
        HttpContext context, IAntiforgery antiforgery) =>
        ConsoleEmbedSession.IsEmbedAuthenticated(context.User)
            ? context.Request.Headers["X-Eleos-Console"] == "1"
            : await antiforgery.IsRequestValidAsync(context);

    private static async Task<IResult> ActionAsync<T>(
        HttpContext context, IAntiforgery antiforgery, Func<Task<EleosHope.Domain.SharedKernel.Results.Result<T>>> run)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return Results.Json(
                new { error = "auth.required", message = "Sin sesión en Eleos." },
                JsonOptions, statusCode: StatusCodes.Status401Unauthorized);
        if (!await IsCsrfValidAsync(context, antiforgery))
            return Results.Json(
                new { error = "antiforgery", message = "Vuelve a intentarlo desde tu consola de Eleos." },
                JsonOptions, statusCode: StatusCodes.Status400BadRequest);
        var result = await run();
        if (result.IsFailure)
            return Results.Json(
                new { error = result.Error.Code, message = result.Error.Message },
                JsonOptions, statusCode: StatusFor(result.Error.Code));
        return Results.Json(result.Value, JsonOptions);
    }

    private static int StatusFor(string code) => code switch
    {
        var c when c.Contains("forbidden", StringComparison.OrdinalIgnoreCase)
            || c.Contains("unauthorized", StringComparison.OrdinalIgnoreCase)
            => StatusCodes.Status403Forbidden,
        var c when c.Contains("not_found", StringComparison.OrdinalIgnoreCase)
            || c.Contains("notfound", StringComparison.OrdinalIgnoreCase)
            => StatusCodes.Status404NotFound,
        _ => StatusCodes.Status400BadRequest
    };

    /// <summary>
    /// The Blazor host document (Arlex, 2027-01-01: frontend in
    /// Blazor, components, style library, reactive state). Pure
    /// and testable: it paints only the session facts the server
    /// confirmed — signed in, display name, email, antiforgery
    /// token, rejected embed pass — into meta tags the components
    /// read once; identity is never polled. The components
    /// (EleosHope.Console, MudBlazor) render header logo + user,
    /// the flow by real states, the real map and the footer
    /// navigation, and call the real /consola endpoints above.
    /// WebAssembly, not Server, so the one-time embed pass and
    /// the partitioned embed cookie keep working inside the
    /// agent's cross-site frame exactly as before. A rejected
    /// pass is also painted by the host itself, before the
    /// components load: if WebAssembly never starts, the person
    /// still reads «Ese pase ya no vale» and can open the console
    /// top-level, instead of an eternal loading line (C-18).
    /// </summary>
    public static string BuildConsolePage(
        bool signedIn, string? displayName, string? email, string? antiforgeryToken,
        bool passRejected = false)
    {
        static string Meta(string name, string? value) =>
            $"<meta name=\"{name}\" content=\"{WebUtility.HtmlEncode(value ?? "")}\">";
        var initial = passRejected
            ? """
              <h1>Ese pase ya no vale</h1>
              <p>El pase para abrir tu consola dentro de tu agente era de
              un solo uso y ya caducó o ya se usó. Pide a tu agente que
              te presente tu consola otra vez, o ábrela arriba del todo:
              allí tu sesión de Eleos vive sin pase.</p>
              <p><a href="/consola" target="_top">Abrir mi consola</a></p>
              """
            : """<p class="eleos-estado" role="status">Cargando tu consola…</p>""";
        return $$"""
            <!DOCTYPE html>
            <html lang="es"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>Mi consola · Eleos Hope</title>
            <base href="/consola/">
            {{Meta("eleos-signed-in", signedIn ? "1" : "0")}}
            {{Meta("eleos-display-name", displayName)}}
            {{Meta("eleos-email", email)}}
            {{Meta("eleos-antiforgery", antiforgeryToken)}}
            {{Meta("eleos-pass-rejected", passRejected ? "1" : "0")}}
            <link href="/_content/MudBlazor/MudBlazor.min.css" rel="stylesheet">
            <link href="/css/eleos-consola.css" rel="stylesheet">
            </head><body>
            <div id="app">
              <main class="eleos-main">
                {{initial}}
              </main>
            </div>
            <noscript>
              <main class="eleos-main">
                <p>Tu consola de Eleos necesita JavaScript.
                <a href="/unirse">Autoriza a tu agente</a> o
                <a href="/consola" target="_top">abre tu consola</a>
                en un navegador con JavaScript.</p>
              </main>
            </noscript>
            <script src="/js/eleos-consola.js"></script>
            <script src="/_content/MudBlazor/MudBlazor.min.js"></script>
            <script src="/consola/_framework/blazor.webassembly.js"></script>
            </body></html>
            """;
    }
}
