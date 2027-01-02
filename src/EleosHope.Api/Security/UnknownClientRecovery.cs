using EleosHope.Api.Endpoints;
using Microsoft.AspNetCore.Antiforgery;
using OpenIddict.Abstractions;

namespace EleosHope.Api.Security;

/// <summary>
/// Recovery for an agent whose cached client_id no longer exists in
/// the database serving the Api (registered against another
/// instance/database, or the data volume was reset). OpenIddict
/// answers that with invalid_request ID2052, which MCP clients do
/// not treat as "register again": the person lands on a dead-end
/// error page and reauthorizing never recovers.
///
/// This middleware runs after authentication and before
/// OpenIddict validation on the authorize/token endpoints, so
/// the human page can paint the confirmed session facts.
/// An unknown client_id gets the standard OAuth signal instead: error=invalid_client, which is
/// what tells a client its registration is gone and it must
/// re-register (RFC 7591) before authorizing. A browser navigation
/// gets the same truth in human Spanish with the recovery step,
/// never a raw error. Unknown clients are still never resurrected:
/// no client or redirect URI is invented here.
/// </summary>
public sealed class UnknownClientRecovery(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        IOpenIddictApplicationManager applications)
    {
        var clientId = GetClientId(context);
        if (clientId is null
            || !IsOAuthEndpoint(context.Request.Path)
            || await applications.FindByClientIdAsync(
                clientId, context.RequestAborted) is not null)
        {
            await next(context);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        if (IsBrowserNavigation(context.Request.Headers.Accept.ToString()))
        {
            context.Response.ContentType = "text/html; charset=utf-8";
            var session = PageShell.SessionNav.FromUser(context.User);
            var token = session.SignedIn
                ? context.RequestServices
                    .GetRequiredService<IAntiforgery>()
                    .GetAndStoreTokens(context).RequestToken ?? ""
                : null;
            await context.Response.WriteAsync(
                BuildRecoveryPage(
                    session.SignedIn, session.DisplayName,
                    session.Email, token),
                context.RequestAborted);
            return;
        }

        await context.Response.WriteAsJsonAsync(new
        {
            error = "invalid_client",
            error_description =
                "Unknown client_id. Register again via POST /connect/register, then retry authorization."
        }, context.RequestAborted);
    }

    /// <summary>
    /// Human recovery page in Blazor (v4.18), same truth and
    /// same recovery step as the hand-written page: the
    /// registration is unknown, disconnect and reconnect the
    /// connector so the agent re-registers. No client or
    /// redirect URI is invented here, and the fallback carries
    /// the same text and the real /unirse link.
    /// </summary>
    public static string BuildRecoveryPage(
        bool signedIn, string? displayName, string? email,
        string? antiforgeryToken)
    {
        var initial = $"""
            {BlazorHost.SessionFallback(signedIn, displayName, email, antiforgeryToken)}
            <h1>Tu agente necesita registrarse otra vez</h1>
            <p>Eleos no conoce el registro que tu agente trae
            guardado, así que no puede autorizarlo. No es tu
            cuenta: es el registro del agente.</p>
            <p>Desconecta el conector de Eleos en tu agente y
            vuelve a conectarlo: al conectar se registra de nuevo
            y la autorización sigue desde ahí.</p>
            <p><a href="/unirse">Volver a unirse</a></p>
            <p role="status">Cargando la página de Eleos…</p>
            """;
        return BlazorHost.Build(
            "Registro del agente no válido", "agente-registro",
            signedIn, displayName, BlazorHost.PublicEmail(email),
            antiforgeryToken, initial);
    }

    public static bool IsOAuthEndpoint(PathString path) =>
        path.Equals("/connect/authorize", StringComparison.OrdinalIgnoreCase)
        || path.Equals("/connect/token", StringComparison.OrdinalIgnoreCase);

    public static bool IsBrowserNavigation(string? accept) =>
        accept is not null
        && accept.Contains("text/html", StringComparison.OrdinalIgnoreCase);

    private static string? GetClientId(HttpContext context)
    {
        if (context.Request.Query.TryGetValue("client_id", out var query)
            && !string.IsNullOrWhiteSpace(query))
            return query.ToString();
        // Token requests carry client_id in the form body; reading it
        // here would consume the body OpenIddict needs, so only the
        // query form (authorize) is intercepted. A token request
        // with an unknown client still fails closed in OpenIddict,
        // and the agent recovers at the authorize step above.
        return null;
    }
}
