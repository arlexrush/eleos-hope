using System.Net;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Host document for every Blazor page Eleos serves itself
/// (Arlex, 2027-01-02, spec v4.14): the landing page, /unirse,
/// /estado, the direct join confirmation and the console are one
/// WebAssembly app (EleosHope.Console, MudBlazor components,
/// reactive state), so they share this host; since v4.18 the
/// legacy/Administrator login, the OAuth consent and its
/// notice pages and the Administrator situational room share
/// it too — no human page is hand-written HTML any more. The
/// server paints only the facts it confirmed — which page,
/// signed in or not, display name, email, antiforgery token,
/// plus page facts like the join prompt or the consent
/// request — into meta tags the components read once; identity
/// is never polled and no credential reaches the client. The
/// initial HTML inside #app is honest server-painted content
/// with real links (and, where the page acts, the real form):
/// if WebAssembly never starts, the person still reads where
/// they are and can act, instead of an eternal loading line.
/// Blazor replaces it when it boots. Framework files stay
/// under /consola so the embed cookie path and the Gateway
/// routes keep covering them exactly as before, but the base
/// href must contain the page's own URL or
/// WebAssemblyHostBuilder.CreateDefault refuses to start
/// («The URI … is not contained by the base URI …», v4.16,
/// Copilot PR #93): every page outside /consola (/, /unirse,
/// /estado, /account/join, /account/login, /connect/authorize,
/// /sala) uses base "/", the console "/consola/".
/// Boot resources are configured separately from the base:
/// the framework script loads with autostart="false" and
/// Blazor.start maps every "_framework/…" boot resource to
/// "/consola/_framework/…", where they are actually served,
/// so no page ever requests /_framework/ at the root.
/// Fragment links stay page-specific and absolute
/// ("/#contenido", "/unirse#contenido"), never bare
/// "#contenido".
/// </summary>
public static class BlazorHost
{
    public static string Build(
        string title,
        string page,
        bool signedIn,
        string? displayName,
        string? email,
        string? antiforgeryToken,
        string initialHtml,
        IReadOnlyDictionary<string, string?>? extraMeta = null,
        string baseHref = "/")
    {
        static string Meta(string name, string? value) =>
            $"<meta name=\"{name}\" content=\"{WebUtility.HtmlEncode(value ?? "")}\">";
        var extra = extraMeta is null
            ? ""
            : string.Concat(extraMeta.Select(pair => Meta(pair.Key, pair.Value)));
        return $$"""
            <!DOCTYPE html>
            <html lang="es"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{{WebUtility.HtmlEncode(title)}} · Eleos Hope</title>
            <base href="{{baseHref}}">
            {{Meta("eleos-page", page)}}
            {{Meta("eleos-signed-in", signedIn ? "1" : "0")}}
            {{Meta("eleos-display-name", displayName)}}
            {{Meta("eleos-email", email)}}
            {{Meta("eleos-antiforgery", antiforgeryToken)}}
            {{extra}}
            <link href="/_content/MudBlazor/MudBlazor.min.css" rel="stylesheet">
            <link href="/css/eleos-consola.css" rel="stylesheet">
            </head><body>
            <div id="app">
              <main class="eleos-main">
                {{initialHtml}}
              </main>
            </div>
            <noscript>
              <main class="eleos-main">
                <p>Esta página de Eleos necesita JavaScript para la
                experiencia completa. Sin él puedes
                <a href="/unirse">unirte a la red</a>,
                <a href="/account/join">confirmar tu registro</a> o
                <a href="/consola" target="_top">abrir tu consola</a>.</p>
              </main>
            </noscript>
            <script src="/js/eleos-consola.js"></script>
            <script src="/_content/MudBlazor/MudBlazor.min.js"></script>
            <script src="/consola/_framework/blazor.webassembly.js" autostart="false"></script>
            <script>
            Blazor.start({
              loadBootResource: function (type, name, defaultUri) {
                if (defaultUri.startsWith("_framework/"))
                  return "/consola/" + defaultUri;
                return defaultUri;
              }
            });
            </script>
            </body></html>
            """;
    }

    /// <summary>
    /// Session block for the server-painted fallback (v4.15,
    /// Copilot PR #92): the same identity and real session
    /// actions PaginaHeader renders once Blazor boots, so a
    /// signed-in person can still change account or sign out
    /// when WebAssembly never starts or JavaScript is off —
    /// /account/login and /account/join would only bounce them
    /// back, and logout is an antiforgery-protected POST, not
    /// a link. Anonymous visitors get the explicit «Sin
    /// sesión» with Entrar / Registrarme, as in the header.
    /// The console never includes this: its header is logo and
    /// authenticated user only, no session controls.
    /// </summary>
    public static string SessionFallback(
        bool signedIn, string? displayName, string? email,
        string? antiforgeryToken)
    {
        if (!signedIn)
            return "<nav aria-label=\"Sesión\">" +
                "<span>Sin sesión</span> " +
                "<a href=\"/account/login\">Entrar</a> · " +
                "<a href=\"/account/join\">Registrarme</a></nav>";
        var publicEmail = PublicEmail(email);
        var who = (string.IsNullOrWhiteSpace(displayName) ? "" :
                "<strong>" + WebUtility.HtmlEncode(displayName) +
                "</strong> ") +
            (string.IsNullOrWhiteSpace(publicEmail)
                ? "Sesión activa"
                : WebUtility.HtmlEncode(publicEmail));
        var token = WebUtility.HtmlEncode(antiforgeryToken ?? "");
        return "<nav aria-label=\"Sesión\"><span>" + who + "</span> " +
            "<form method=\"post\" action=\"/account/logout\">" +
            "<input type=\"hidden\" name=\"__RequestVerificationToken\" value=\"" + token + "\" />" +
            "<input type=\"hidden\" name=\"returnUrl\" value=\"/account/login\" />" +
            "<button type=\"submit\">Cambiar de cuenta</button></form> " +
            "<form method=\"post\" action=\"/account/logout\">" +
            "<input type=\"hidden\" name=\"__RequestVerificationToken\" value=\"" + token + "\" />" +
            "<button type=\"submit\">Cerrar sesión</button></form></nav>";
    }

    /// <summary>The internal placeholder email of passwordless
    /// accounts is never the person's email and never shown.</summary>
    public static string? PublicEmail(string? email) =>
        email is not null
        && email.EndsWith("@eleos.local", StringComparison.OrdinalIgnoreCase)
            ? null
            : email;
}
