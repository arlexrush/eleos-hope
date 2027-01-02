using System.Net;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Host document for every Blazor page Eleos serves itself
/// (Arlex, 2027-01-02, spec v4.14): the landing page, /unirse,
/// /estado, the direct join confirmation and the console are one
/// WebAssembly app (EleosHope.Console, MudBlazor components,
/// reactive state), so they share this host. The server paints
/// only the facts it confirmed — which page, signed in or not,
/// display name, email, antiforgery token, plus page facts like
/// the join prompt — into meta tags the components read once;
/// identity is never polled and no credential reaches the
/// client. The initial HTML inside #app is honest server-painted
/// content with real links (and, for the join confirmation, the
/// real form): if WebAssembly never starts, the person still
/// reads where they are and can act, instead of an eternal
/// loading line. Blazor replaces it when it boots. Framework
/// files stay under /consola so the embed cookie path and the
/// Gateway routes keep covering them exactly as before.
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
            <script src="/consola/_framework/blazor.webassembly.js"></script>
            </body></html>
            """;
    }

    /// <summary>The internal placeholder email of passwordless
    /// accounts is never the person's email and never shown.</summary>
    public static string? PublicEmail(string? email) =>
        email is not null
        && email.EndsWith("@eleos.local", StringComparison.OrdinalIgnoreCase)
            ? null
            : email;
}
