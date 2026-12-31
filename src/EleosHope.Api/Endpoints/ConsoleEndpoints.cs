using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Coordination;
using EleosHope.Application.Features.Providers;
using EleosHope.Domain.Audit.Enums;
using EleosHope.Domain.Providers.Enums;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Options;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// The Eleos console, served by Eleos itself (Arlex, 2026-12-31:
/// «este tipo de consola por especificaciones no funciona»). One
/// single console, identical for everyone, next to /unirse; the
/// personal agent no longer builds any interface — it presents this
/// page (link, or embedded where its environment allows) and stays
/// for chat: report, offer, proactive email/Telegram notices,
/// confirm. Identity is the same account confirmed when joining /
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
        IActorRepository actors, CancellationToken cancellationToken)
    {
        // Embeddable in the agent's environment where the host allows
        // framing a URL; state-changing posts still require the
        // antiforgery token only this page holds. The session cookie
        // stays SameSite=Lax, so a cross-site frame may arrive
        // anonymous: the page then says so honestly and offers the
        // top-level open, where the 30-day session lives.
        context.Response.Headers.ContentSecurityPolicy = "frame-ancestors https:";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";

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
            BuildConsolePage(signedIn, displayName, email, token),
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
        if (!await antiforgery.IsRequestValidAsync(context))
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

    private static async Task<IResult> ActionAsync<T>(
        HttpContext context, IAntiforgery antiforgery, Func<Task<EleosHope.Domain.SharedKernel.Results.Result<T>>> run)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return Results.Json(
                new { error = "auth.required", message = "Sin sesión en Eleos." },
                JsonOptions, statusCode: StatusCodes.Status401Unauthorized);
        if (!await antiforgery.IsRequestValidAsync(context))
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
    /// The whole console document. Pure and testable: header is logo +
    /// authenticated user only; the script updates datum by datum
    /// into keyed nodes and never repaints the page.
    /// </summary>
    public static string BuildConsolePage(
        bool signedIn, string? displayName, string? email, string? antiforgeryToken)
    {
        var who = signedIn
            ? "<strong>" + WebUtility.HtmlEncode(displayName ?? "Sesión activa") + "</strong>"
              + (string.IsNullOrWhiteSpace(email)
                  ? ""
                  : "<small>" + WebUtility.HtmlEncode(email) + "</small>")
            : "<strong>Sin sesión</strong>";
        var main = signedIn ? SignedInMain : AnonymousMain;
        return $$"""
            <!DOCTYPE html>
            <html lang="es"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="eleos-antiforgery" content="{{WebUtility.HtmlEncode(antiforgeryToken ?? "")}}">
            <title>Mi consola · Eleos Hope</title>
            <style>{{Css}}</style></head><body>
            <header><div class="brand">
              <span class="mark" aria-hidden="true">&#10084;</span>
              <span class="name">Eleos Hope</span>
              <span class="who">{{who}}</span>
            </div></header>
            <main id="contenido">{{main}}
              <p class="connect"><a href="/unirse">Conectar a mi gente</a></p>
            </main>
            {{(signedIn ? FooterNav : AnonymousNav)}}
            <script>{{Script}}</script>
            </body></html>
            """;
    }

    private const string AnonymousMain = """
        <section class="card center">
          <video class="flow" autoplay muted loop playsinline
            src="/unirse/videos/fase-1.mp4"></video>
          <h2>Tu consola vive en Eleos</h2>
          <p>Sin sesión todavía. Dos puertas, una consola: desde la
          página de Eleos o desde tu agente, previa autenticación.
          Tu agente te trae a Eleos, confirmas una vez y esta consola
          queda amarrada a ti, sin usuario ni contraseña.</p>
          <div class="actions">
            <a class="btn" href="/unirse">Autoriza a tu agente</a>
            <a class="btn ghost" href="/consola" target="_top">Abrir mi consola</a>
          </div>
        </section>
        """;

    // Footer navigation (Arlex, 2026-12-31): Consola | Recursos |
    // Reportes | Página. Recursos = paginated catalogue of available
    // resources; Reportes = emitted reports ordered by distance.
    private const string FooterNav = """
        <nav class="footnav" aria-label="Páginas de tu consola">
          <button type="button" data-view="consola" aria-current="page">Consola</button>
          <button type="button" data-view="recursos">Recursos</button>
          <button type="button" data-view="reportes">Reportes</button>
          <a href="/unirse">Página</a>
        </nav>
        """;

    private const string AnonymousNav = """
        <nav class="footnav" aria-label="Páginas de tu consola">
          <a href="/consola" aria-current="page">Consola</a>
          <a href="/unirse">Página</a>
        </nav>
        """;

    private const string SignedInMain = """
        <section id="vista-consola">
          <p id="estado" class="estado" role="status">Cargando tu ayuda en curso…</p>
          <div id="flujos"></div>
        </section>
        <section id="vista-recursos" hidden>
          <h2 class="viewtitle">Recursos disponibles</h2>
          <p class="estado" id="recursos-estado">Cargando recursos…</p>
          <div class="actions"><button type="button" class="ghost" id="recursos-distancia">Ordenar por distancia desde mi ubicación</button></div>
          <div id="recursos-grid" class="grid"></div>
          <div class="pager">
            <button type="button" class="ghost" id="recursos-prev">Anterior</button>
            <span id="recursos-pagina"></span>
            <button type="button" class="ghost" id="recursos-next">Siguiente</button>
          </div>
          <section class="card">
            <h2>Tu ficha de oferta</h2>
            <p>Tu agente la llena contigo por chat: título, descripción,
            cantidad, dirección y foto del recurso. Dile «quiero ofrecer
            un recurso» y él recoge los datos; aquí ves tu ficha tal
            como la ven los demás y puedes subir la foto del recurso
            (sin personas, sin matrículas).</p>
          </section>
        </section>
        <section id="vista-reportes" hidden>
          <h2 class="viewtitle">Reportes emitidos</h2>
          <p class="estado" id="reportes-estado">Cargando reportes…</p>
          <div class="actions"><button type="button" class="ghost" id="reportes-distancia">Ordenar por distancia desde mi ubicación</button></div>
          <div id="reportes-lista"></div>
          <div class="pager">
            <button type="button" class="ghost" id="reportes-prev">Anterior</button>
            <span id="reportes-pagina"></span>
            <button type="button" class="ghost" id="reportes-next">Siguiente</button>
          </div>
        </section>
        """;

    private const string Css = """
        *{box-sizing:border-box}
        html{-webkit-text-size-adjust:100%}
        body{margin:0;background:#f7f3ea;color:#17323c;
          font-family:system-ui,-apple-system,"Segoe UI",Roboto,sans-serif;
          font-size:17px;line-height:1.55}
        header{background:#0f3542;color:#fff;padding:.8rem 1rem;
          position:sticky;top:0;z-index:5}
        .brand{max-width:44rem;margin:0 auto;display:flex;align-items:center;gap:.6rem}
        .mark{width:2.2rem;height:2.2rem;border-radius:.7rem;background:#1f6f5c;
          display:flex;align-items:center;justify-content:center;font-size:1.15rem;flex:0 0 auto}
        .brand .name{font-weight:700;font-size:1.1rem}
        .brand .who{margin-left:auto;text-align:right;line-height:1.25;min-width:0}
        .brand .who strong{display:block;overflow-wrap:anywhere}
        .brand .who small{color:#cfe0d8;overflow-wrap:anywhere}
        main{max-width:44rem;margin:0 auto;padding:1rem}
        .card{background:#fff;border:1px solid #e4ded0;border-radius:1rem;
          box-shadow:0 2px 10px rgba(15,53,66,.08);padding:1.1rem;margin-bottom:1rem}
        .card.center{text-align:center}
        .card h2{margin:.2rem 0 .5rem;font-size:1.15rem}
        .flow{width:100%;border-radius:.8rem;background:#0f3542}
        .estado{color:#52676f;margin:.2rem 0 1rem}
        .actions{display:grid;gap:.7rem;margin-top:1rem}
        button,.btn{display:flex;align-items:center;justify-content:center;
          min-height:52px;padding:.8rem 1rem;border:0;border-radius:.8rem;
          background:#1f6f5c;color:#fff;font-size:1.05rem;font-weight:650;
          cursor:pointer;text-decoration:none;text-align:center;width:100%}
        button.ghost,.btn.ghost{background:#e3efe9;color:#0f3542}
        button:disabled{opacity:.55;cursor:wait}
        a{color:#1f6f5c}
        a:focus-visible,button:focus-visible{outline:3px solid #1f6f5c;outline-offset:2px}
        .zone{color:#52676f;margin:.1rem 0 .6rem}
        .map{width:100%;height:auto;background:#e3efe9;border-radius:.8rem;display:block}
        .map text{font-size:11px;fill:#0f3542;font-weight:650}
        ol.steps{list-style:none;margin:.9rem 0;padding:0;display:grid;gap:.45rem}
        ol.steps li{display:flex;gap:.6rem;align-items:center;color:#52676f}
        ol.steps .dot{flex:0 0 auto;width:1.5rem;height:1.5rem;border-radius:50%;
          border:2px solid #c9c2b2;display:flex;align-items:center;justify-content:center;
          font-size:.8rem;background:#fff}
        ol.steps li.done{color:#17323c}
        ol.steps li.done .dot{background:#1f6f5c;border-color:#1f6f5c;color:#fff}
        ol.steps li.now{color:#17323c;font-weight:700}
        ol.steps li.now .dot{border-color:#1f6f5c;color:#1f6f5c}
        .addr{margin:.35rem 0}
        .addr b{color:#0f3542}
        .res{margin:.35rem 0}
        .error{color:#8a2a1b;margin:.6rem 0 0}
        .connect{text-align:center;margin:1.2rem 0 5.5rem}
        .footnav{position:fixed;left:0;right:0;bottom:0;z-index:6;
          background:#0f3542;display:grid;grid-template-columns:repeat(4,1fr);
          padding:.35rem .5rem calc(.35rem + env(safe-area-inset-bottom))}
        .footnav button,.footnav a{background:none;color:#cfe0d8;border:0;
          min-height:52px;display:flex;align-items:center;justify-content:center;
          font-size:1rem;font-weight:650;text-decoration:none;border-radius:.7rem;width:auto}
        .footnav [aria-current="page"]{background:#1f6f5c;color:#fff}
        .viewtitle{margin:.2rem 0 .4rem}
        .grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(150px,1fr));gap:.8rem;margin:1rem 0}
        .item{background:#fff;border:1px solid #e4ded0;border-radius:1rem;overflow:hidden}
        .item img{width:100%;aspect-ratio:4/3;object-fit:cover;display:block;background:#e3efe9}
        .item .body{padding:.7rem}
        .item h3{margin:.1rem 0 .3rem;font-size:1rem}
        .item p{margin:.15rem 0;color:#52676f;font-size:.92rem}
        .pager{display:grid;grid-template-columns:1fr auto 1fr;gap:.7rem;align-items:center;margin:1rem 0}
        .pager span{color:#52676f}
        .accept{margin-top:1rem;display:grid;gap:.7rem}
        .accept label{font-weight:650;color:#0f3542}
        .accept input,.accept select{min-height:52px;padding:.7rem;border:1px solid #c9c2b2;
          border-radius:.8rem;font-size:1rem;width:100%;background:#fff}
        input[type=file]{width:100%;margin:.5rem 0}
        @media (prefers-reduced-motion:reduce){*{animation:none!important;transition:none!important}}
        """;

    // Silent datum-by-datum updates (Arlex, 2026-12-29/31): nodes are
    // keyed by case and kept; a poll only writes text/attributes that
    // actually changed, rebuilds steps/map/buttons only when their
    // signature changes, and never repaints the page, moves scroll,
    // steals focus or blanks visible data. A failed poll keeps the
    // last real state and says so in the status line.
    private const string Script = """
        (function(){
        "use strict";
        var token=(document.querySelector('meta[name="eleos-antiforgery"]')||{}).content||"";
        var estado=document.getElementById("estado");
        var flujos=document.getElementById("flujos");
        if(!estado||!flujos)return;
        var cards=new Map();
        var RESOURCE={Food:"comida",Water:"agua",Blanket:"manta",Clothing:"ropa",
          Hygiene:"higiene",HygieneKit:"kit de higiene",Shower:"ducha",Bed:"cama",
          Shelter:"refugio",ShelterPlace:"plaza de albergue",Transport:"transporte",
          VolunteerPair:"pareja voluntaria",Accompaniment:"acompañamiento",
          Healthcare:"atención sanitaria",CoveredSpace:"espacio cubierto",
          Electricity:"electricidad",Presence:"presencia",Other:"recurso"};
        var VEHICLE={OnFoot:"a pie",Bicycle:"en bicicleta",Motorcycle:"en moto",
          Car:"en coche",Van:"en furgoneta"};
        function el(tag,cls,text){var n=document.createElement(tag);
          if(cls)n.className=cls;if(text!=null)n.textContent=text;return n;}
        function setText(node,text){if(node&&node.textContent!==text)node.textContent=text;}
        function bestStatus(inc){
          var order=["Proposed","Accepted","DepartureConfirmed","ArrivalConfirmed"];
          var best=-1;(inc.resources||[]).forEach(function(r){
            var i=order.indexOf(r.status);if(i>best)best=i;});
          return best;}
        function stepsFor(inc){
          var provider=inc.myRole==="proveedor";
          var labels=provider
            ?["Solicitud recibida","Ayuda aceptada","Salida confirmada · en camino","Llegada confirmada"]
            :["Reporte recibido","Eleos está buscando ayuda","Proveedor propuesto",
              "Ayuda aceptada","Salida confirmada · en camino","Llegada confirmada"];
          var best=bestStatus(inc);
          var now=provider?Math.max(best,0):(best<0?1:best+2);
          return{labels:labels,now:Math.min(now,labels.length-1)};}
        function pins(inc){
          var out=[];
          (inc.resources||[]).forEach(function(r){
            if(r.originLatitude!=null&&r.originLongitude!=null)
              out.push({lat:r.originLatitude,lon:r.originLongitude,label:"Desde",kind:"origin"});});
          if(inc.deliveryPoint)
            out.push({lat:inc.deliveryPoint.latitude,lon:inc.deliveryPoint.longitude,
              label:"Hasta",kind:"dest"});
          return out;}
        function drawMap(box,inc){
          var ps=pins(inc);
          var departed=(inc.resources||[]).some(function(r){
            return r.status==="DepartureConfirmed"||r.status==="ArrivalConfirmed";});
          var vehicle=(inc.resources||[]).map(function(r){return r.vehicle;})
            .filter(Boolean)[0]||null;
          var sig=JSON.stringify([ps,departed,inc.publicArea,vehicle]);
          if(box.dataset.sig===sig)return;
          box.dataset.sig=sig;
          while(box.firstChild)box.removeChild(box.firstChild);
          if(ps.length===0){
            box.appendChild(el("p","zone","Zona: "+inc.publicArea+
              ". El punto exacto se muestra al aceptar."));
            return;}
          var W=640,H=300,pad=46;
          var lats=ps.map(function(p){return p.lat;}),lons=ps.map(function(p){return p.lon;});
          var minLat=Math.min.apply(null,lats),maxLat=Math.max.apply(null,lats);
          var minLon=Math.min.apply(null,lons),maxLon=Math.max.apply(null,lons);
          if(maxLat-minLat<0.004){maxLat+=0.002;minLat-=0.002;}
          if(maxLon-minLon<0.004){maxLon+=0.002;minLon-=0.002;}
          function X(lon){return pad+(lon-minLon)/(maxLon-minLon)*(W-2*pad);}
          function Y(lat){return H-pad-(lat-minLat)/(maxLat-minLat)*(H-2*pad);}
          var svg=document.createElementNS("http://www.w3.org/2000/svg","svg");
          svg.setAttribute("viewBox","0 0 "+W+" "+H);
          svg.setAttribute("class","map");
          svg.setAttribute("role","img");
          svg.setAttribute("aria-label","Mapa orientativo en "+inc.publicArea);
          var origin=ps.filter(function(p){return p.kind==="origin";})[0];
          var dest=ps.filter(function(p){return p.kind==="dest";})[0];
          if(departed&&origin&&dest){
            var line=document.createElementNS(svg.namespaceURI,"line");
            line.setAttribute("x1",X(origin.lon));line.setAttribute("y1",Y(origin.lat));
            line.setAttribute("x2",X(dest.lon));line.setAttribute("y2",Y(dest.lat));
            line.setAttribute("stroke","#1f6f5c");line.setAttribute("stroke-width","4");
            line.setAttribute("stroke-dasharray",
              vehicle==="OnFoot"?"2 8":vehicle==="Bicycle"?"6 7":"10 7");
            line.setAttribute("stroke-linecap","round");
            svg.appendChild(line);
            var cap=document.createElementNS(svg.namespaceURI,"text");
            cap.setAttribute("x",W/2);cap.setAttribute("y",24);
            cap.setAttribute("text-anchor","middle");
            cap.textContent="Ruta orientativa"+(vehicle&&VEHICLE[vehicle]
              ?" · "+VEHICLE[vehicle]:"");
            svg.appendChild(cap);}
          ps.forEach(function(p){
            var c=document.createElementNS(svg.namespaceURI,"circle");
            c.setAttribute("cx",X(p.lon));c.setAttribute("cy",Y(p.lat));
            c.setAttribute("r","13");
            c.setAttribute("fill",p.kind==="dest"?"#e8836b":"#1f6f5c");
            c.setAttribute("stroke","#fff");c.setAttribute("stroke-width","3");
            svg.appendChild(c);
            var t=document.createElementNS(svg.namespaceURI,"text");
            t.setAttribute("x",X(p.lon));t.setAttribute("y",Y(p.lat)-20);
            t.setAttribute("text-anchor","middle");t.textContent=p.label;
            svg.appendChild(t);});
          var zone=document.createElementNS(svg.namespaceURI,"text");
          zone.setAttribute("x",pad);zone.setAttribute("y",H-12);
          zone.textContent=inc.publicArea;
          svg.appendChild(zone);
          box.appendChild(svg);}
        function actionsFor(inc){
          var out=[];
          (inc.resources||[]).forEach(function(r){
            if(r.isMine&&r.status==="Proposed"){
              out.push({id:r.commitmentId,verb:"aceptar",label:"Aceptar",ghost:false});
              out.push({id:r.commitmentId,verb:"rechazar",label:"No puedo",ghost:true});}
            else if(r.isMine&&r.status==="Accepted"){
              out.push({id:r.commitmentId,verb:"salida",label:"Confirmar salida",ghost:false});}
            else if(inc.myRole!=="proveedor"&&
              (r.status==="DepartureConfirmed"||r.status==="Accepted")){
              out.push({id:r.commitmentId,verb:"llegada",label:"Confirmar llegada",ghost:false});}});
          return out;}
        function drawActions(box,inc,card){
          var acts=actionsFor(inc);
          var sig=JSON.stringify(acts);
          if(box.dataset.sig===sig)return;
          box.dataset.sig=sig;
          while(box.firstChild)box.removeChild(box.firstChild);
          acts.forEach(function(a){
            var b=el("button",a.ghost?"ghost":"",a.label);
            b.type="button";
            b.addEventListener("click",function(){
              if(a.verb==="aceptar")acceptPanel(a,b,card);
              else act(a,b,card);});
            box.appendChild(b);});}
        function acceptPanel(a,button,card){
          if(card.acceptBox){card.acceptBox.remove();card.acceptBox=null;return;}
          var box=el("div","accept");
          box.appendChild(el("p","",
            "Al aceptar, indica la dirección precisa donde están los "+
            "recursos y el vehículo que los llevará. Solo lo verán el "+
            "monitor que reportó y tú, nunca en público."));
          var addrLabel=el("label","","Dirección precisa de los recursos");
          var addr=document.createElement("input");
          addr.type="text";addr.autocomplete="street-address";
          addr.placeholder="Calle, número, barrio";
          addrLabel.appendChild(addr);box.appendChild(addrLabel);
          var vehLabel=el("label","","Vehículo");
          var veh=document.createElement("select");
          [["OnFoot","A pie"],["Bicycle","Bicicleta"],["Motorcycle","Moto"],
           ["Car","Coche"],["Van","Furgoneta"]].forEach(function(o){
            var opt=document.createElement("option");
            opt.value=o[0];opt.textContent=o[1];veh.appendChild(opt);});
          vehLabel.appendChild(veh);box.appendChild(vehLabel);
          var coords={lat:null,lon:null};
          var geo=el("button","ghost","Usar mi ubicación para el punto de salida");
          geo.type="button";
          geo.addEventListener("click",function(){
            if(!navigator.geolocation){setText(card.error,
              "Este dispositivo no da ubicación; la dirección basta.");return;}
            navigator.geolocation.getCurrentPosition(function(pos){
              coords.lat=pos.coords.latitude;coords.lon=pos.coords.longitude;
              geo.textContent="Ubicación de salida guardada";
            },function(){setText(card.error,
              "Sin ubicación; la dirección precisa basta.");});});
          box.appendChild(geo);
          var confirm=el("button","","Confirmar aceptación");
          confirm.type="button";
          confirm.addEventListener("click",function(){
            if(!addr.value.trim()){setText(card.error,
              "Indica la dirección precisa de los recursos.");addr.focus();return;}
            act(a,confirm,card,{pickupAddress:addr.value.trim(),
              pickupLatitude:coords.lat,pickupLongitude:coords.lon,
              vehicle:veh.value});});
          box.appendChild(confirm);
          card.root.appendChild(box);
          card.acceptBox=box;
          addr.focus();}
        function act(a,button,card,body){
          button.disabled=true;
          setText(card.error,"");
          fetch("/consola/compromisos/"+a.id+"/"+a.verb,{
            method:"POST",
            headers:{"RequestVerificationToken":token,
              "Content-Type":"application/json"},
            body:body?JSON.stringify(body):null,
            credentials:"same-origin"})
          .then(function(r){return r.json().then(function(j){return{ok:r.ok,j:j};});})
          .then(function(res){
            if(!res.ok){button.disabled=false;
              setText(card.error,(res.j&&res.j.message)||
                "Eleos no pudo hacerlo. Inténtalo otra vez.");return;}
            refresh();})
          .catch(function(){button.disabled=false;
            setText(card.error,"Eleos no responde ahora. Inténtalo otra vez.");});}
        function cardFor(inc){
          var card=cards.get(inc.caseId);
          if(card)return card;
          var root=el("section","card");
          var title=el("h2");root.appendChild(title);
          var zone=el("p","zone");root.appendChild(zone);
          var map=el("div");root.appendChild(map);
          var steps=el("ol","steps");root.appendChild(steps);
          var detail=el("div");root.appendChild(detail);
          var actions=el("div","actions");root.appendChild(actions);
          var error=el("p","error");error.setAttribute("role","alert");root.appendChild(error);
          card={root:root,title:title,zone:zone,map:map,steps:steps,
            detail:detail,actions:actions,error:error};
          cards.set(inc.caseId,card);
          flujos.appendChild(root);
          return card;}
        function updateCard(inc){
          var card=cardFor(inc);
          setText(card.title,inc.myRole==="proveedor"
            ?"Solicitud de ayuda":"Tu reporte");
          setText(card.zone,inc.publicArea);
          drawMap(card.map,inc);
          var st=stepsFor(inc);
          var sig=st.labels.join("|")+"#"+st.now;
          if(card.steps.dataset.sig!==sig){
            card.steps.dataset.sig=sig;
            while(card.steps.firstChild)card.steps.removeChild(card.steps.firstChild);
            st.labels.forEach(function(label,i){
              var li=el("li",i<st.now?"done":(i===st.now?"now":""));
              li.appendChild(el("span","dot",i<st.now?"✓":String(i+1)));
              li.appendChild(el("span","",label));
              card.steps.appendChild(li);});}
          var lines=[];
          (inc.resources||[]).forEach(function(r){
            var name=RESOURCE[r.resource]||"recurso";
            lines.push("Recurso en camino: "+r.reservedQuantity+" × "+name+
              (r.providerName?" · "+r.providerName:""));
            if(r.originName||r.originAddress)
              lines.push("Desde: "+[r.originName,r.originAddress]
                .filter(Boolean).join(", "));
            if(r.vehicle&&VEHICLE[r.vehicle])
              lines.push("Vehículo: "+VEHICLE[r.vehicle]);
            if(r.status==="Proposed"&&r.expiresAt)
              lines.push("Responde antes de las "+
                new Date(r.expiresAt).toLocaleTimeString([],{hour:"2-digit",minute:"2-digit"}));});
          if(inc.deliveryPoint)
            lines.push("Hasta: "+inc.deliveryPoint.publicArea+" · "+
              inc.deliveryPoint.latitude.toFixed(5)+", "+
              inc.deliveryPoint.longitude.toFixed(5));
          var dsig=lines.join("\n");
          if(card.detail.dataset.sig!==dsig){
            card.detail.dataset.sig=dsig;
            while(card.detail.firstChild)card.detail.removeChild(card.detail.firstChild);
            lines.forEach(function(line){
              var p=el("p",line.indexOf("Desde:")===0||line.indexOf("Hasta:")===0?"addr":"res");
              var cut=line.indexOf(":");
              if(cut>0){p.appendChild(el("b","",line.slice(0,cut+1)));
                p.appendChild(document.createTextNode(line.slice(cut+1)));}
              else p.textContent=line;
              card.detail.appendChild(p);});}
          drawActions(card.actions,inc,card);}
        function refresh(){
          fetch("/consola/datos",{credentials:"same-origin",
            headers:{"Accept":"application/json"}})
          .then(function(r){return r.json().then(function(j){return{ok:r.ok,j:j};});})
          .then(function(res){
            if(!res.ok){
              setText(estado,(res.j&&res.j.message)||
                "Eleos no responde ahora; se muestra el último estado real.");
              return;}
            var incs=(res.j.active||[]).concat(res.j.awaitingConfirmation||[]);
            var seen=new Set();
            incs.forEach(function(inc){seen.add(inc.caseId);updateCard(inc);});
            cards.forEach(function(card,id){
              if(!seen.has(id)){card.root.remove();cards.delete(id);}});
            setText(estado,incs.length===0
              ?"Sin ayuda en curso. Dile a tu agente qué reportar u ofrecer, por chat o por voz."
              :"Ayuda en curso: el flujo avanza con el estado real de Eleos.");})
          .catch(function(){
            setText(estado,"Eleos no responde ahora; se muestra el último estado real.");});}
        // Footer pages: Recursos (catalogue) and Reportes, both
        // paginated and ordered by distance with consent.
        var coords=null;
        function withCoords(url,page){
          var u=url+"?pagina="+page;
          if(coords)u+="&lat="+coords.lat+"&lon="+coords.lon;
          return u;}
        function askCoords(done){
          if(!navigator.geolocation){done(false);return;}
          navigator.geolocation.getCurrentPosition(function(pos){
            coords={lat:pos.coords.latitude,lon:pos.coords.longitude};
            done(true);
          },function(){done(false);});}
        function pager(prefix,state,load){
          document.getElementById(prefix+"-prev").addEventListener("click",
            function(){if(state.page>1){state.page--;load();}});
          document.getElementById(prefix+"-next").addEventListener("click",
            function(){if(state.page<state.totalPages){state.page++;load();}});
          document.getElementById(prefix+"-distancia").addEventListener("click",
            function(){askCoords(function(){state.page=1;load();});});}
        function placeholder(name){
          var svg="<svg xmlns='http://www.w3.org/2000/svg' width='400' height='300'>"+
            "<rect width='400' height='300' fill='#e3efe9'/>"+
            "<text x='200' y='160' font-size='90' text-anchor='middle' fill='#1f6f5c'>"+
            name.charAt(0).toUpperCase()+"</text></svg>";
          return "data:image/svg+xml,"+encodeURIComponent(svg);}
        var cat={page:1,totalPages:1,loaded:false};
        function loadCatalog(){
          fetch(withCoords("/consola/recursos",cat.page),
            {credentials:"same-origin",headers:{"Accept":"application/json"}})
          .then(function(r){return r.json();})
          .then(function(j){
            cat.loaded=true;cat.page=j.page;cat.totalPages=j.totalPages;
            setText(document.getElementById("recursos-estado"),
              j.total===0?"Todavía no hay recursos disponibles."
              :j.total+" recursos disponibles"+(j.orderedByDistance
                ?", ordenados por distancia.":", del más reciente al más antiguo."));
            setText(document.getElementById("recursos-pagina"),
              "Página "+j.page+" de "+j.totalPages);
            var grid=document.getElementById("recursos-grid");
            while(grid.firstChild)grid.removeChild(grid.firstChild);
            (j.items||[]).forEach(function(it){
              var name=RESOURCE[it.resource]||"recurso";
              var card=el("article","item");
              var img=document.createElement("img");
              img.alt="Foto del recurso: "+(it.title||name);
              img.loading="lazy";
              img.src=it.imageKey?"/consola/recursos/imagen/"+it.imageKey
                :placeholder(name);
              card.appendChild(img);
              var body=el("div","body");
              body.appendChild(el("h3","",it.title||name));
              if(it.description)body.appendChild(el("p","",it.description));
              body.appendChild(el("p","",it.available+" × "+name+" · "+it.providerName));
              body.appendChild(el("p","",it.distanceKm!=null
                ?"A unos "+it.distanceKm+" km":"Distancia no conocida"));
              if(it.isMine){
                body.appendChild(el("p","","Tu ficha"));
                var file=document.createElement("input");
                file.type="file";file.accept="image/jpeg,image/png,image/webp";
                file.setAttribute("aria-label","Foto del recurso");
                var up=el("button","ghost","Subir foto del recurso");
                up.type="button";
                up.addEventListener("click",function(){
                  if(!file.files||!file.files[0])return;
                  up.disabled=true;
                  var form=new FormData();
                  form.append("file",file.files[0]);
                  fetch("/consola/recursos/"+it.offerId+"/imagen",{
                    method:"POST",
                    headers:{"RequestVerificationToken":token},
                    body:form,credentials:"same-origin"})
                  .then(function(r){return r.json().then(function(j2){
                    return{ok:r.ok,j:j2};});})
                  .then(function(res){
                    up.disabled=false;
                    if(res.ok)loadCatalog();
                    else setText(document.getElementById("recursos-estado"),
                      (res.j&&res.j.message)||"No se pudo subir la foto.");})
                  .catch(function(){up.disabled=false;});});
                body.appendChild(file);body.appendChild(up);}
              card.appendChild(body);
              grid.appendChild(card);});})
          .catch(function(){
            setText(document.getElementById("recursos-estado"),
              "Eleos no responde ahora.");});}
        var rep2={page:1,totalPages:1,loaded:false};
        var NEED={Food:"comida",Water:"agua",Blanket:"manta",Clothing:"ropa",
          Hygiene:"higiene",Shower:"ducha",Bed:"cama",Shelter:"refugio",
          Transport:"transporte",Accompaniment:"acompañamiento",
          Healthcare:"atención sanitaria",CoveredSpace:"espacio cubierto",
          Electricity:"electricidad",Presence:"presencia"};
        function loadReports(){
          fetch(withCoords("/consola/reportes",rep2.page),
            {credentials:"same-origin",headers:{"Accept":"application/json"}})
          .then(function(r){return r.json();})
          .then(function(j){
            rep2.loaded=true;rep2.page=j.page;rep2.totalPages=j.totalPages;
            setText(document.getElementById("reportes-estado"),
              j.total===0?"No hay reportes abiertos con necesidades sin cubrir."
              :j.total+" reportes emitidos"+(j.orderedByDistance
                ?", ordenados por distancia.":", del más reciente al más antiguo.")+
              " El punto exacto solo se muestra tras aceptar.");
            setText(document.getElementById("reportes-pagina"),
              "Página "+j.page+" de "+j.totalPages);
            var list=document.getElementById("reportes-lista");
            while(list.firstChild)list.removeChild(list.firstChild);
            (j.items||[]).forEach(function(it){
              var card=el("section","card");
              card.appendChild(el("h2","",it.publicArea+(it.isMine?" · tu reporte":"")));
              card.appendChild(el("p","zone",
                (it.needs||[]).map(function(n){
                  var parts=n.split(" × ");
                  return parts[0]+" × "+(NEED[parts[1]]||parts[1]);}).join(" · ")));
              card.appendChild(el("p","",it.distanceKm!=null
                ?"A unos "+it.distanceKm+" km":"Distancia no conocida"));
              card.appendChild(el("p","zone","Emitido el "+
                new Date(it.reportedAt).toLocaleString()));
              list.appendChild(card);});})
          .catch(function(){
            setText(document.getElementById("reportes-estado"),
              "Eleos no responde ahora.");});}
        pager("recursos",cat,loadCatalog);
        pager("reportes",rep2,loadReports);
        var views={consola:"vista-consola",recursos:"vista-recursos",
          reportes:"vista-reportes"};
        document.querySelectorAll(".footnav [data-view]").forEach(function(btn){
          btn.addEventListener("click",function(){
            Object.keys(views).forEach(function(k){
              document.getElementById(views[k]).hidden=k!==btn.dataset.view;});
            document.querySelectorAll(".footnav [data-view]").forEach(function(b){
              if(b===btn)b.setAttribute("aria-current","page");
              else b.removeAttribute("aria-current");});
            if(btn.dataset.view==="recursos"&&!cat.loaded)loadCatalog();
            if(btn.dataset.view==="reportes"&&!rep2.loaded)loadReports();
            window.scrollTo(0,0);});});
        refresh();
        setInterval(function(){if(!document.hidden)refresh();},15000);
        })();
        """;
}
