using System.Net;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Session-aware root page. The MCP server is for agents, not humans
/// (Arlex, 2026-12-17): a signed-in person only needs a clear "you are
/// in" notice and a way out, never join/login buttons as if there were
/// no session. Operating happens conversationally through their agent.
/// </summary>
public static class HomePage
{
    public static string Build(bool signedIn, string? displayName, string? role, string? antiforgeryToken)
    {
        if (!signedIn)
            return PageShell.Wrap("Eleos Hope",
                "<section class=\"card center\">" + HeartIcon +
                "<h2>Red de cuidado en Valencia</h2>" +
                "<p class=\"muted\">Detecta, avisa y acompaña. Sin exponer a nadie.</p>" +
                "<div class=\"actions\">" +
                "<a class=\"btn\" href=\"/unirse\">Unirme a la red</a>" +
                "<a class=\"btn secondary\" href=\"/account/login\">Entrar</a></div>" +
                "<p class=\"small muted\"><a href=\"/health\">Estado del servicio</a></p></section>");

        var who = string.IsNullOrWhiteSpace(displayName) ? "" :
            "<p class=\"muted\">" + WebUtility.HtmlEncode(displayName) +
            (string.IsNullOrWhiteSpace(role) ? "" :
                " · " + RoleLabel(role)) + "</p>"; // label is a known constant, no encoding needed
        return PageShell.Wrap("Ya estás dentro",
            "<section class=\"card center\">" + HeartIcon +
            "<h2>Ya estás dentro</h2>" + who +
            "<p class=\"muted\">Tu sesión está activa. Vuelve a tu agente: " +
            "él se encarga de reportar, ofrecer recursos y contarte qué " +
            "ayuda llega y cuándo.</p>" +
            "<form method=\"post\" action=\"/account/logout\">" +
            "<input type=\"hidden\" name=\"__RequestVerificationToken\" value=\"" +
            WebUtility.HtmlEncode(antiforgeryToken ?? "") + "\" />" +
            "<div class=\"actions\"><button type=\"submit\" class=\"secondary\">Cerrar sesión</button></div></form>" +
            "<p class=\"small muted\"><a href=\"/health\">Estado del servicio</a></p></section>");
    }

    public static string RoleLabel(string role) => role switch
    {
        "Volunteer" => "Voluntario/a · monitor y proveedor",
        // Legacy rows before the double attribute/backfill.
        "Monitor" => "Monitor/a",
        "Provider" => "Proveedor/a",
        // Eleos_Coordinador is the coordinating software itself, not a
        // human role; Administrator is the owner's bootstrap key.
        "Eleos_Coordinador" => "Eleos_Coordinador",
        "EleosCoordinador" => "Eleos_Coordinador",
        "Coordinator" => "Eleos_Coordinador",
        "Administrator" => "Administración",
        _ => role,
    };

    private const string HeartIcon =
        "<div class=\"icon coral\"><svg viewBox=\"0 0 24 24\" aria-hidden=\"true\">" +
        "<path d=\"M12 20.5C7 16.5 3.5 13.3 3.5 9.6 3.5 7 5.5 5 8 5c1.7 0 3.2.9 4 2.3C12.8 5.9 14.3 5 16 5c2.5 0 4.5 2 4.5 4.6 0 3.7-3.5 6.9-8.5 10.9z\"/></svg></div>";
}
