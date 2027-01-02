using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Situation;
using EleosHope.Domain.Identity.Enums;
using Microsoft.AspNetCore.Antiforgery;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Situational room (Arlex, corrected 2026-12-20): the Administrator
/// user's view of the whole system — every geography where an
/// incident or a service/resource offer was generated, map pins with
/// exact case positions included. It is NOT public and NOT a
/// volunteer view: /sala and /sala/datos require a session whose
/// actor holds the Administrator role (the owner's key;
/// Eleos_Coordinador is the coordinating software itself, not a
/// user). Anonymous -> login; signed in without the role -> human
/// no-permission page (403 JSON on the data route). Zero exposure
/// holds everywhere outside this room. Since v4.18 (Arlex,
/// 2027-01-02) the room is Blazor like the console and the page —
/// same MudBlazor components, reactive state, cards in the
/// Administrator's persisted order, schematic pin map, filters and
/// scale, silent 30-second refresh — reading the same real
/// /sala/datos endpoint; this builder only paints the confirmed
/// session facts and an honest fallback with the real summary.
/// </summary>
public static class SituationRoomEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static void MapSituationRoomEndpoints(this WebApplication app)
    {
        app.MapGet("/sala", async (
            HttpContext context, IAntiforgery antiforgery,
            IActorRepository actors, SituationalRoomHandler handler,
            CancellationToken cancellationToken) =>
        {
            var gate = await GateAsync(context, actors, cancellationToken);
            if (gate == Gate.Anonymous)
                return Results.Redirect(
                    "/account/login?returnUrl=" + Uri.EscapeDataString("/sala"));
            var token = antiforgery.GetAndStoreTokens(context).RequestToken ?? "";
            var session = PageShell.SessionNav.FromUser(context.User);
            if (gate == Gate.Forbidden)
                return Results.Content(
                    BuildNoPermissionPage(
                        session.DisplayName, session.Email, token),
                    "text/html; charset=utf-8",
                    statusCode: StatusCodes.Status403Forbidden);
            var admin = await AdministratorAsync(context, actors, cancellationToken);
            // Real summary painted into the fallback, so the room
            // still says the truth if WebAssembly never starts;
            // the component then loads /sala/datos itself and
            // refreshes silently.
            var room = await handler.LoadForAdministratorAsync(
                admin!.Id, null, cancellationToken);
            return Results.Content(
                BuildSituationRoomPage(
                    session.DisplayName, session.Email, token, room),
                "text/html; charset=utf-8");
        });

        app.MapGet("/sala/datos", async (
            string? escala,
            HttpContext context,
            IActorRepository actors,
            SituationalRoomHandler handler,
            CancellationToken cancellationToken) =>
        {
            var gate = await GateAsync(context, actors, cancellationToken);
            if (gate == Gate.Anonymous)
                return Results.Json(
                    new { error = "auth.required", message = "Inicia sesión para ver la sala situacional." },
                    JsonOptions, statusCode: StatusCodes.Status401Unauthorized);
            if (gate == Gate.Forbidden)
                return Results.Json(
                    new { error = "auth.forbidden", message = "La sala situacional es solo para administración." },
                    JsonOptions, statusCode: StatusCodes.Status403Forbidden);
            var admin = await AdministratorAsync(context, actors, cancellationToken);
            var room = await handler.LoadForAdministratorAsync(
                admin!.Id, escala, cancellationToken);
            return Results.Json(room, JsonOptions);
        });
    }

    /// <summary>Signed in without the Administrator role: the
    /// human no-permission notice in Blazor (v4.18), 403, with
    /// identity and the real session forms in the fallback. No
    /// room data is painted here, ever.</summary>
    public static string BuildNoPermissionPage(
        string? displayName, string? email, string antiforgeryToken)
    {
        var initial = $"""
            {BlazorHost.SessionFallback(true, displayName, email, antiforgeryToken)}
            <h1>Sala situacional</h1>
            <p>Esta sala es solo para administración: muestra todo el
            sistema, con la geografía de cada incidencia y cada oferta.
            Tu cuenta de voluntario/a no tiene ese permiso.</p>
            <p>Reportar y ofrecer se hace hablando con tu agente; ahí
            ves la ayuda de tus propias incidencias.</p>
            <p><a href="/">Volver a mi consola</a></p>
            <p role="status">Cargando la página de Eleos…</p>
            """;
        return BlazorHost.Build(
            "Sala situacional", "sala-sin-permiso", true,
            displayName, BlazorHost.PublicEmail(email),
            antiforgeryToken, initial);
    }

    /// <summary>Administrator room host (v4.18): session facts
    /// in meta, honest fallback with the real administrative
    /// summary and zone counts the server just loaded, so
    /// without WebAssembly the Administrator still reads the
    /// current truth instead of an eternal loading line. The
    /// component replaces it and polls /sala/datos.</summary>
    public static string BuildSituationRoomPage(
        string? displayName, string? email, string antiforgeryToken,
        SituationalRoomResponse? room)
    {
        var summary = room is null
            ? "<p>Cargando indicadores…</p>"
            : $"<p>{room.Dashboard.Live.ActiveCases} incidencias activas · " +
              $"{room.Dashboard.Live.CommitmentsOnTheWay} ayudas en camino · " +
              $"{room.Dashboard.Live.VolunteersOnDuty} voluntarios de servicio · " +
              $"{room.Dashboard.Mobilization.Completed} compromisos completados · " +
              $"{room.Dashboard.History.ClosedTotal} casos resueltos en total.</p>" +
              (room.Zones.Count == 0
                  ? "<p>Sin actividad registrada todavía.</p>"
                  : "<ul>" + string.Concat(room.Zones.Select(z =>
                        $"<li><strong>{WebUtility.HtmlEncode(z.Zone)}</strong>: " +
                        $"{z.ActiveCases?.ToString() ?? "—"} situaciones activas · " +
                        $"ayuda en camino {z.CommitmentsOnTheWay} · " +
                        $"voluntarios de servicio {z.VolunteersOnDuty}</li>")) +
                    "</ul>");
        var initial = $"""
            {BlazorHost.SessionFallback(true, displayName, email, antiforgeryToken)}
            <h1>Sala situacional</h1>
            <p>Dashboard de administración, configurable por lenguaje
            natural a través de tu agente: todo el sistema en el mapa,
            indicadores en vivo, históricos, movilización e impacto.
            Solo tú ves esta geografía exacta.</p>
            <h2>Reporte administrativo</h2>
            {summary}
            <p role="status">Cargando la sala situacional…</p>
            """;
        return BlazorHost.Build(
            "Sala situacional", "sala", true,
            displayName, BlazorHost.PublicEmail(email),
            antiforgeryToken, initial);
    }

    private enum Gate { Anonymous, Forbidden, Administrator }

    private static async Task<EleosHope.Domain.Identity.Aggregates.Actor?> AdministratorAsync(
        HttpContext context, IActorRepository actors, CancellationToken cancellationToken)
    {
        var subject = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var actor = subject is null
            ? null
            : await actors.GetBySubjectIdAsync(subject, cancellationToken);
        return actor is not null && actor.Role.Has(ActorRole.Administrator) ? actor : null;
    }

    private static async Task<Gate> GateAsync(
        HttpContext context, IActorRepository actors, CancellationToken cancellationToken)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return Gate.Anonymous;
        var subject = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var actor = subject is null
            ? null
            : await actors.GetBySubjectIdAsync(subject, cancellationToken);
        return actor is not null && actor.Role.Has(ActorRole.Administrator)
            ? Gate.Administrator
            : Gate.Forbidden;
    }
}
