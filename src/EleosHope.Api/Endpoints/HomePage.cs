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
/// page does not duplicate the agent console. Since v4.14
/// (Arlex, 2027-01-02) the page is Blazor like the console — same
/// MudBlazor components and styles, reactive state — served by
/// Eleos itself; this builder only paints the confirmed session
/// facts and an honest server-rendered fallback with real links
/// into the shared Blazor host.
/// </summary>
public static class HomePage
{
    public static string Build(bool signedIn, string? displayName, string? role, string? antiforgeryToken, string? email = null)
    {
        var publicEmail = BlazorHost.PublicEmail(email);
        if (!signedIn)
            return BlazorHost.Build("Eleos Hope", "inicio", false, null, null, null,
                BlazorHost.SessionFallback(false, null, null, null) +
                "<h1>Red de cuidado en Valencia</h1>" +
                "<p>Detecta, avisa y acompaña. Sin exponer a nadie.</p>" +
                "<p><a href=\"/unirse\">Unirme a la red</a> · " +
                "<a href=\"/estado\">Estado del servicio</a></p>" +
                "<p role=\"status\">Cargando la página de Eleos…</p>");

        var who = string.IsNullOrWhiteSpace(displayName) ? "" :
            "<p>" + WebUtility.HtmlEncode(displayName) +
            (string.IsNullOrWhiteSpace(role) ? "" :
                " · " + RoleLabel(role)) + "</p>"; // label is a known constant, no encoding needed
        return BlazorHost.Build("Tu consola", "inicio", true,
            displayName, publicEmail, antiforgeryToken,
            // Fallback carries identity and the real logout /
            // change-account forms too (v4.15, Copilot PR #92).
            BlazorHost.SessionFallback(true, displayName, email, antiforgeryToken) +
            "<h1>Ya estás dentro</h1>" + who +
            "<p>Tu sesión está activa. Reportar y ofrecer se hace " +
            "hablando con tu agente; desde aquí ves el cuidado en " +
            "tu ciudad y cómo conectar ese agente.</p>" +
            (role == "Administrator"
                ? "<p><a href=\"/sala\">Sala situacional</a></p>"
                : "") +
            "<p><a href=\"/consola\">Abrir mi consola</a> · " +
            "<a href=\"/unirse\">Conectar mi agente</a> · " +
            "<a href=\"/estado\">Estado del servicio</a></p>" +
            "<p role=\"status\">Cargando la página de Eleos…</p>",
            new Dictionary<string, string?> { ["eleos-role"] = role });
    }

    /// <summary>Human service-status page behind «Estado del servicio».</summary>
    public static string StatusPage(bool signedIn, string? antiforgeryToken, string? displayName = null, string? email = null) =>
        BlazorHost.Build("Estado del servicio", "estado", signedIn,
            displayName, BlazorHost.PublicEmail(email), antiforgeryToken,
            BlazorHost.SessionFallback(signedIn, displayName, email, antiforgeryToken) +
            "<h1>Eleos está en marcha</h1>" +
            "<p>El servicio responde. Si tu agente no conecta, revisa " +
            "que Eleos y el túnel estén encendidos en tu ordenador.</p>" +
            "<p><a href=\"/\">Volver a la consola</a></p>" +
            "<p role=\"status\">Cargando la página de Eleos…</p>");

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
}
