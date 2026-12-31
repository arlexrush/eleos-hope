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
/// This middleware runs before OpenIddict validation on the
/// authorize/token endpoints. An unknown client_id gets the
/// standard OAuth signal instead: error=invalid_client, which is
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
            var body = """
                <section class="card">
                  <h2 class="center">Tu agente necesita registrarse otra vez</h2>
                  <p class="center muted">Eleos no conoce el registro
                  que tu agente trae guardado, así que no puede
                  autorizarlo. No es tu cuenta: es el registro del
                  agente.</p>
                  <p class="center muted">Desconecta el conector de
                  Eleos en tu agente y vuelve a conectarlo: al
                  conectar se registra de nuevo y la autorización
                  sigue desde ahí.</p>
                  <p class="center"><a href="/unirse">Volver a unirse</a></p>
                </section>
                """;
            await context.Response.WriteAsync(
                Endpoints.PageShell.Wrap("Registro del agente no válido", body),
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
