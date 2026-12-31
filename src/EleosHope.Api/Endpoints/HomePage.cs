using System.Net;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Session-aware root page and, since Arlex's 2026-12-20 screenshot,
/// the volunteer's main page on the server: after login/registration
/// the person lands here with real navigation (how to connect their
/// agent, service status; the situational room card only for the
/// Administrator, Arlex 2026-12-20), never on a dead-end
/// "Ya estás dentro" card whose only button was logging out. Logout
/// lives in the header, where Entrar/Registrarme sit when anonymous.
/// Operating still happens conversationally through their agent; this
/// page does not duplicate the agent console.
/// </summary>
public static class HomePage
{
    public static string Build(bool signedIn, string? displayName, string? role, string? antiforgeryToken, string? email = null)
    {
        if (!signedIn)
            return PageShell.Wrap("Eleos Hope",
                "<section class=\"card center\">" + HeartIcon +
                "<h2>Red de cuidado en Valencia</h2>" +
                "<p class=\"muted\">Detecta, avisa y acompaña. Sin exponer a nadie.</p>" +
                "<div class=\"actions\">" +
                "<a class=\"btn\" href=\"/unirse\">Unirme a la red</a></div>" +
                "<p class=\"small muted\"><a href=\"/estado\">Estado del servicio</a></p></section>",
                new PageShell.SessionNav(false));

        var who = string.IsNullOrWhiteSpace(displayName) ? "" :
            "<p class=\"muted\">" + WebUtility.HtmlEncode(displayName) +
            (string.IsNullOrWhiteSpace(role) ? "" :
                " · " + RoleLabel(role)) + "</p>"; // label is a known constant, no encoding needed
        return PageShell.Wrap("Tu consola",
            "<section class=\"card center\">" + HeartIcon +
            "<h2>Ya estás dentro</h2>" + who +
            "<p class=\"muted\">Tu sesión está activa. Reportar y ofrecer " +
            "se hace hablando con tu agente; desde aquí ves el cuidado " +
            "en tu ciudad y cómo conectar ese agente.</p></section>" +
            "<nav class=\"grid\" aria-label=\"Consola principal\">" +
            // Situational room is the Administrator's whole-system
            // view (Arlex, 2026-12-20): card only with that role.
            (role == "Administrator"
                ? "<section class=\"card\"><h2>Sala situacional</h2>" +
                  "<p class=\"muted\">Todo el sistema en el mapa: cada " +
                  "incidencia y cada oferta. Solo administración.</p>" +
                  "<div class=\"actions\"><a class=\"btn\" href=\"/sala\">Abrir la sala</a></div></section>"
                : "") +
            "<section class=\"card\"><h2>Tu consola</h2>" +
            "<p class=\"muted\">La sirve Eleos, una sola para todos: " +
            "tu ayuda en curso, el flujo y el mapa. Reportar y " +
            "ofrecer se hace hablando con tu agente.</p>" +
            "<div class=\"actions\"><a class=\"btn\" href=\"/consola\">Abrir mi consola</a>" +
            "<a class=\"btn ghost\" href=\"/unirse\">Conectar mi agente</a></div></section>" +
            "<section class=\"card\"><h2>Estado del servicio</h2>" +
            "<p class=\"muted\">Si Eleos responde y todo está en marcha.</p>" +
            "<div class=\"actions\"><a class=\"btn secondary\" href=\"/estado\">Ver el estado</a></div></section>" +
            "</nav>",
            new PageShell.SessionNav(true, antiforgeryToken, displayName, email));
    }

    /// <summary>Human service-status page behind «Estado del servicio».</summary>
    public static string StatusPage(bool signedIn, string? antiforgeryToken, string? displayName = null, string? email = null) =>
        PageShell.Wrap("Estado del servicio",
            "<section class=\"card center\">" + HeartIcon +
            "<h2>Eleos está en marcha</h2>" +
            "<p class=\"muted\">El servicio responde. Si tu agente no " +
            "conecta, revisa que Eleos y el túnel estén encendidos en " +
            "tu ordenador.</p>" +
            "<div class=\"actions\">" +
            "<a class=\"btn\" href=\"/\">Volver a la consola</a></div></section>",
            new PageShell.SessionNav(signedIn, antiforgeryToken, displayName, email));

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
