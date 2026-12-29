using EleosHope.Api.Endpoints;
using EleosHope.Api.Security;
using Xunit;

namespace EleosHope.Tests.Api;

/// <summary>
/// /unirse offers Muse, Gemini, ChatGPT and Claude as equal main buttons
/// (copy + open for Muse/Gemini, preloaded prompt links for ChatGPT/Claude).
/// The prompt points at the
/// canonical console specification and carries the anti-simulation rule.
/// </summary>
public sealed class OnboardingPromptTests
{
    private const string Resource = "https://mcp.eleoshope.org/mcp";
    private const string Issuer = "https://auth.eleoshope.org/";

    [Fact]
    public void Prompt_IsConciseAndCarriesConnectorAndIssuer()
    {
        var prompt = OnboardingEndpoints.BuildJoinPrompt(Resource, Issuer);

        Assert.True(prompt.Length < 1500, $"Prompt is {prompt.Length} chars.");
        Assert.Contains(Resource, prompt);
        Assert.Contains("https://auth.eleoshope.org", prompt);
        Assert.Contains("/unirse", prompt);
        Assert.Contains("artefacto", prompt);
        Assert.Contains("sin exponer", prompt);
        Assert.Contains("/unirse/consola", prompt);
        Assert.Contains("REGLA DURA", prompt);
        Assert.Contains("no inventes", prompt);
        Assert.Contains("tú te encargas de construir", prompt);
        Assert.Contains("embebida en tu espacio de trabajo", prompt);
        Assert.Contains("no una página externa ni código suelto", prompt);
        Assert.Contains("reutilizarla en sesiones futuras", prompt);
        Assert.Contains("sin esperar aprobación", prompt);
        Assert.Contains("asociada a su endpoint real", prompt);
        Assert.Contains("Nunca me muestres botones ni", prompt);
        Assert.Contains("endpoints de máquina", prompt);
        Assert.Contains("JSON crudo", prompt);
        Assert.Contains("estados humanos", prompt);
        Assert.Contains("botones decorativos ni acciones simuladas", prompt);
        Assert.DoesNotContain("solicitante", prompt);
        // Conversational UX model (Arlex, 2026-12-17): MCP is for agents.
        Assert.Contains("El MCP es para ti, mi agente, no para mí", prompt);
        Assert.Contains("formularios de reporte y recursos son opcionales", prompt);
        Assert.Contains("por chat o", prompt);
        Assert.Contains("confirmación logística", prompt);
        Assert.Contains("pregunta de reporte o recurso", prompt);
        Assert.Contains("formulario o asistencia por texto o voz", prompt);
        // Silence while building (Arlex, 2026-12-17): no process narration.
        Assert.Contains("constrúyela en silencio", prompt);
        Assert.Contains("ningún texto mientras la generas", prompt);
        Assert.Contains("sin narrar lo que haces", prompt);
        Assert.Contains("tu primer mensaje", prompt);
        Assert.Contains("Revisa mis avisos al conectar", prompt);
        Assert.Contains("sistema de diseño cerrado", prompt);
        Assert.Contains("checklist visual", prompt);
        Assert.Contains("solo te autenticas como tu dueño", prompt);
        // Closed contract, no margin (Arlex, 2026-12-29): Claude
        // built an erratic interface; the spec is literal and
        // anything not in it is asked, never invented.
        Assert.Contains("literal", prompt);
        Assert.Contains("sin margen: si algo no está en la especificación", prompt);
        Assert.Contains("no lo inventes, pregúntame", prompt);
    }

    [Fact]
    public void AgentLinks_CarryUrlEncodedPrompt()
    {
        var prompt = OnboardingEndpoints.BuildJoinPrompt(Resource, Issuer);
        var (chatGpt, claude) = OnboardingEndpoints.BuildAgentLinks(prompt);

        Assert.StartsWith("https://chatgpt.com/?q=", chatGpt);
        Assert.StartsWith("https://claude.ai/new?q=", claude);
        // The connector URL travels encoded, never as raw query text.
        Assert.Contains(Uri.EscapeDataString(Resource), chatGpt);
        Assert.Contains(Uri.EscapeDataString(Resource), claude);
        Assert.DoesNotContain(" ", chatGpt);
        Assert.DoesNotContain(" ", claude);
    }
    [Fact]
    public void ConnectorInstructions_CoverClaudeAndChatGpt()
    {
        var html = OnboardingEndpoints.BuildConnectorInstructions(Resource);

        Assert.Contains(Resource, html);
        Assert.Contains("En Claude", html);
        Assert.Contains("conector personalizado", html);
        Assert.Contains("En ChatGPT", html);
        Assert.Contains("servidor MCP", html);
        Assert.Contains("OAuth", html);
        Assert.Contains("No hay usuario ni contraseña de voluntario", html);
        Assert.Contains("/unirse/qr.svg", html);
    }

    [Fact]
    public void ConsoleSpec_IsVersionedAndCarriesAntiSimulationRule()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);

        Assert.Contains("v" + OnboardingEndpoints.ConsoleSpecVersion, spec);
        Assert.Contains(Resource, spec);
        Assert.Contains("no simular", spec);
        Assert.Contains("create_case", spec);
        Assert.Contains("112", spec);
        Assert.Contains("solicita siempre al monitor compartir su geolocalización", spec);
        Assert.Contains("track_case_resources", spec);
        Assert.Contains("Ayuda en camino", spec);
        Assert.Contains("Llega en unos X min", spec);
        // Every button maps to a real endpoint or URL (Arlex, 2026-12-16).
        Assert.Contains("Mapa obligatorio: acción humana → endpoint o URL", spec);
        Assert.Contains("Endpoints de máquina: nunca interfaz humana", spec);
        Assert.Contains("Nunca crees un botón «Ver descubrimiento»", spec);
        Assert.Contains("Contrato interno del agente", spec);
        Assert.Contains("no muestres la tabla", spec);
        Assert.Contains("Todavía no puedo conectarme a Eleos", spec);
        Assert.Contains("ajustes de su agente", spec);
        Assert.DoesNotContain("| Conectar mi agente (descubrimiento)", spec);
        Assert.Contains("Ningún botón sin", spec);
        Assert.Contains("POST https://auth.eleoshope.org/connect/register", spec);
        // Identity bound to the agent owner (Arlex, 2026-12-29):
        // registration/login live on the secure Eleos page on the
        // auth host, account and mandate created together at
        // consent, console identity from get_my_identity; the
        // in-console JSON session contract is retired.
        Assert.Contains("GET/POST https://auth.eleoshope.org/account/join", spec);
        Assert.Contains("GET/POST https://auth.eleoshope.org/account/login", spec);
        Assert.Contains("amarrada al dueño del agente", spec);
        Assert.Contains("solo se autentica como su dueño", spec);
        Assert.Contains("otra persona con su propio agente", spec);
        Assert.Contains("oferta propia del dueño", spec);
        Assert.DoesNotContain("/api/session", spec);
        Assert.DoesNotContain("account/join JSON", spec);
        Assert.DoesNotContain("account/login JSON", spec);
        Assert.Contains("Sin contraseña: solo identidad del", spec);
        Assert.Contains("GET https://auth.eleoshope.org/unirse/qr.svg", spec);
        Assert.Contains("herramienta `create_case`", spec);
        Assert.Contains("herramienta `publish_capacity`", spec);
        Assert.Contains("No expuestos al voluntario", spec);
        Assert.Contains("próximamente", spec);
        // Conversational UX model is the norm (Arlex, 2026-12-17).
        Assert.Contains("Modelo de experiencia", spec);
        Assert.Contains("El MCP es para los agentes, no para los humanos", spec);
        Assert.Contains("Interfaz obligatoria mínima", spec);
        Assert.Contains("conexión,", spec);
        Assert.Contains("sin", spec);
        Assert.Contains("formularios de contraseña en la consola", spec);
        Assert.Contains("Formularios opcionales", spec);
        Assert.Contains("solo se muestran si la persona lo", spec);
        Assert.Contains("Flujo principal conversacional", spec);
        Assert.Contains("por chat o por voz", spec);
        Assert.Contains("Confirmación logística", spec);
        Assert.Contains("logistics", spec);
        Assert.Contains("Ya estás dentro", spec);
        // Initial flow + persistent session (Arlex, 2026-12-17).
        Assert.Contains("Flujo inicial y sesión persistente", spec);
        Assert.Contains("El QR lleva a la página /unirse", spec);
        Assert.Contains("no debería loguearse otra vez", spec);
        Assert.Contains("refresh token rotativo", spec);
        Assert.Contains("sin pedir login de nuevo", spec);
        Assert.Contains("si tiene algún reporte", spec);
        Assert.Contains("poner algún recurso a disposición", spec);
        Assert.Contains("asistas por texto o voz", spec);
        // Silence while building (Arlex, 2026-12-17).
        Assert.Contains("Silencio mientras construyes", spec);
        Assert.Contains("no generes ningún texto", spec);
        Assert.Contains("voy a leer la especificación", spec);
        Assert.Contains("primer mensaje", spec);
        Assert.Contains("una sola frase breve", spec);
        Assert.Contains("errores reales sí se comunican", spec);
        // Cross-agent parity is normative (Arlex, 2026-12-20): same
        // functionality, UX and UI in Muse, ChatGPT, Claude, Gemini.
        Assert.Contains("Paridad entre agentes (norma verificable", spec);
        Assert.Contains("mismas", spec);
        Assert.Contains("funcionalidades, mismas características de experiencia de", spec);
        Assert.Contains("Actualización silenciosa del estado (norma)", spec);
        Assert.Contains("nunca reinicia la página ni", spec);
        Assert.Contains("posición de lectura se conserva siempre", spec);
        Assert.Contains("tarjeta", spec);
        Assert.Contains("formularios abiertos y texto a medias", spec);
        Assert.Contains("Sin animaciones de entrada repetidas", spec);
        Assert.Contains("Botones nunca muertos", spec);
        Assert.Contains("Ya estoy consultando a Eleos por esta incidencia", spec);
        Assert.Contains("confirmando» eterno", spec);
        Assert.Contains("caduca con motivo y reintento", spec);
        Assert.Contains("Tarjetas tocables y panel de seguimiento (norma)", spec);
        Assert.Contains("sin pines inventados", spec);
        Assert.Contains("Estoy en el sitio · poner el", spec);
        Assert.Contains("No quedó compartida", spec);
        Assert.Contains("Checklist de paridad entre agentes", spec);
        Assert.Contains("criterio de aceptación", spec);
        // Closed contract (Arlex, 2026-12-29): exact card layout,
        // literal texts, exact states, closed button map, exact
        // connections per environment, defined CORS policy, no
        // manual registration of another user, conformance
        // checklist, and ask instead of inventing.
        Assert.Contains("Contrato cerrado: sin margen de desviación", spec);
        Assert.Contains("en todos los", spec);
        Assert.Contains("agentes debe aparecer prácticamente el mismo artefacto", spec);
        Assert.Contains("Si algo no está en la especificación, no se inventa,", spec);
        Assert.Contains("Layout exacto, tarjeta por tarjeta, en orden fijo", spec);
        Assert.Contains("«Conectar mi gente»** (siempre, primera tarjeta)", spec);
        Assert.Contains("«No tienes incidencias activas.»", spec);
        Assert.Contains("Estados exactos: qué se muestra en cada uno", spec);
        Assert.Contains("Conexiones exactas por entorno, sin pasos manuales", spec);
        Assert.Contains("Develop (túnel)", spec);
        Assert.Contains("https://auth.eleoshope.org", spec);
        Assert.Contains("https://mcp.eleoshope.org/mcp", spec);
        Assert.Contains("Política CORS definida", spec);
        Assert.Contains("No hay CORS con credenciales", spec);
        Assert.Contains("nunca se abre CORS a cualquier origen", spec);
        Assert.Contains("prohibido el registro manual ajeno", spec);
        Assert.Contains("No", spec);
        Assert.Contains("debe haber registro manual con otro usuario que no sea", spec);
        Assert.Contains("Mapa completo y cerrado: botón → herramienta o URL", spec);
        Assert.Contains("«Publicar mi oferta»", spec);
        Assert.Contains("list_on_duty_locations", spec);
        Assert.Contains("Checklist de conformidad (verificar punto por punto", spec);
        Assert.Contains("C-01", spec);
        Assert.Contains("C-15", spec);
        Assert.Contains("Componentes independientes y reutilizables", spec);
        Assert.Contains("Estado general único que coordina", spec);
        Assert.Contains("Fuente y cadencia por componente", spec);
        Assert.Contains("Sin botones de actualizar en ningún", spec);
        Assert.Contains("Fallo aislado", spec);
        Assert.Contains("los demás siguen actualizándose", spec);
        Assert.Contains("Actualización silenciosa real, dato a dato", spec);
        Assert.Contains("Solo cambia el", spec);
        Assert.Contains("dato que cambió, dentro de su componente", spec);
        Assert.Contains("Prohibido repintar la tarjeta entera", spec);
        Assert.Contains("Sin saltos ni parpadeo", spec);
        Assert.Contains("salto de scroll", spec);
        Assert.Contains("Datos nuevos sin desplazar", spec);
        Assert.Contains("Contexto intocable durante la actualización", spec);
        Assert.Contains("Aceptación observable", spec);
        Assert.Contains("la actualización no es silenciosa y no se", spec);
    }

    [Fact]
    public void ConsoleSpec_CarriesDesignNorm()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);

        Assert.Equal("1.38", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("consola de referencia es la construida por Gemini", spec);
        Assert.Contains("no", spec);
        Assert.Contains("inventar otra", spec);
        Assert.Contains("Diseño (norma obligatoria)", spec);
        Assert.Contains("#0f3542", spec);
        Assert.Contains("#1f6f5c", spec);
        Assert.Contains("#f7f3ea", spec);
        Assert.Contains("mobile-first", spec);
        Assert.Contains("48px", spec);
        Assert.Contains("sin", spec);
        Assert.Contains("scroll horizontal", spec);
    }

    [Fact]
    public void ConsoleSpec_CarriesGraphicFirstUxNorm()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);

        Assert.Contains("gráfico antes que texto", spec);
        Assert.Contains("Una acción principal", spec);
        Assert.Contains("#f2b544", spec);
        Assert.Contains("#e8836b", spec);
        Assert.Contains("Patrones por tarea", spec);
        Assert.Contains("Estoy de servicio", spec);
        Assert.Contains("Microcopy exacto", spec);
        Assert.Contains("borrador local", spec);
        Assert.Contains("Movimiento, animación y 3D didáctico", spec);
        Assert.Contains("Flujo guiado automático en 5 fases", spec);
        Assert.Contains("avanza solo a", spec);
        Assert.Contains("bucle continuo, sin parar", spec);
        Assert.Contains("Usuario autenticado visible siempre", spec);
        Assert.Contains("nombre y correo de la cuenta Eleos", spec);
        Assert.Contains("Sin botones Atrás ni", spec);
        Assert.Contains("Empezar/Siguiente", spec);
        Assert.Contains("no hay autoplay, avance ni", spec);
        Assert.Contains("Sin arrastre y sin 3D", spec);
        Assert.Contains("Vídeo por fase encima del flujo", spec);
        Assert.Contains("/unirse/videos/fase-1.mp4", spec);
        Assert.Contains("nunca los", spec);
        Assert.Contains("regenera el agente", spec);
        Assert.Contains("SeaweedFS", spec);
        Assert.Contains("Sin texto bajo el vídeo", spec);
        Assert.Contains("prefers-reduced-motion", spec);
        Assert.Contains("nunca simula progreso", spec);
        Assert.Contains("Responsabilidad y ubicación", spec);
        Assert.Contains("te encargas de construir la", spec);
        Assert.Contains("embebida en tu espacio de trabajo", spec);
        Assert.Contains("persistente y reutilizable", spec);
        Assert.Contains("No derives a la persona a webs externas", spec);
        Assert.Contains("activa al instante", spec);
        Assert.Contains("nadie espera aprobación", spec);
        Assert.Contains("monitor y proveedor, sin esperas", spec);
        Assert.DoesNotContain("Pendiente de aprobación", spec);
    }

    [Fact]
    public void PageShell_IsResponsiveWithEleosIdentity()
    {
        var html = PageShell.Wrap("Únete", "<p>Hola</p>");

        Assert.Contains("width=device-width, initial-scale=1", html);
        Assert.Contains(PageShell.Petrol, html);
        Assert.Contains(PageShell.Accent, html);
        Assert.Contains(PageShell.Cream, html);
        Assert.Contains("Eleos Hope", html);
        Assert.Contains("Misericordia que se mueve", html);
        Assert.Contains("min-height:52px", html);
        Assert.Contains("@media (min-width:44rem)", html);
        Assert.Contains("prefers-reduced-motion", html);
        Assert.Contains("@keyframes flowGlow", html);
        Assert.Contains(".flow-path{", html);
        Assert.Contains(".phase.current", html);
        Assert.DoesNotContain(".scene{", html);
        Assert.DoesNotContain("preserve-3d", html);
        Assert.DoesNotContain(".game-nav", html);
    }

[Fact]
    public void FlowGuide_ShowsFivePhasesWithoutDraggableScene()
    {
        // Arlex, 2026-12-29: the draggable slider did not work; the
        // graphic is now the whole flow in five phases, QR first,
        // advancing automatically as each phase video ends.
        var guide = OnboardingEndpoints.BuildFlowGuide();

        Assert.Contains("Escaneas el QR", guide);
        Assert.Contains("Eliges tu agente", guide);
        Assert.Contains("Tu agente crea tu consola", guide);
        Assert.Contains("Te registras", guide);
        Assert.Contains("Cuidas", guide);
        Assert.Contains("aria-current=\"step\"", guide);
        Assert.Equal(5, guide.Split("<li class=\"phase").Length - 1);
        Assert.DoesNotContain("scene", guide);
        Assert.DoesNotContain("world", guide);
        Assert.DoesNotContain("house3d", guide);
        // Phase video above the path, served by Eleos, with poster.
        Assert.Contains("flowVideo", guide);
        Assert.Contains("/unirse/videos/fase-1.mp4", guide);
        Assert.Contains("poster=\"/unirse/videos/fase-1.jpg\"", guide);
        // Automatic continuous loop (Arlex, 2026-12-29): no loop
        // attribute (ended must fire to advance and wrap from
        // phase 5 back to phase 1) and no autoplay attribute (the
        // script starts it, unless prefers-reduced-motion); the
        // wrap lives in the page script, so the guide markup has
        // no repeat button: the flow never stops.
        Assert.DoesNotContain("loop", guide);
        Assert.DoesNotContain("autoplay", guide);
        Assert.DoesNotContain("flowRepeat", guide);
        Assert.DoesNotContain("Repetir el flujo", guide);
        // No Atrás / Empezar-Siguiente buttons (Arlex,
        // 2026-12-29): the loop is automatic and node taps
        // are the only manual jump.
        Assert.DoesNotContain("gameBack", guide);
        Assert.DoesNotContain("gameNext", guide);
        Assert.DoesNotContain("game-nav", guide);
        Assert.Contains("muted", guide);
        Assert.Contains("controls", guide);
        Assert.True(guide.IndexOf("flowVideo") < guide.IndexOf("flowPath"));
    }

    [Fact]
    public void FlowVideoFile_OnlyFivePhasesExist()
    {
        foreach (var n in new[] { 1, 2, 3, 4, 5 })
        {
            Assert.True(OnboardingEndpoints.IsFlowVideoFile($"fase-{n}.mp4"));
            Assert.True(OnboardingEndpoints.IsFlowVideoFile($"fase-{n}.jpg"));
        }
        Assert.False(OnboardingEndpoints.IsFlowVideoFile("fase-0.mp4"));
        Assert.False(OnboardingEndpoints.IsFlowVideoFile("fase-6.mp4"));
        Assert.False(OnboardingEndpoints.IsFlowVideoFile("../fase-1.mp4"));
        Assert.False(OnboardingEndpoints.IsFlowVideoFile("fase-1.mp4/extra"));
        Assert.False(OnboardingEndpoints.IsFlowVideoFile(null));
    }

    [Fact]
    public void TunnelBase_PromptAndSpecAnnouncePublicUrlOnly()
    {
        const string tunnel = "https://54d63tg5-5090.uks1.devtunnels.ms";
        var prompt = OnboardingEndpoints.BuildJoinPrompt(tunnel + "/mcp", tunnel + "/");
        var spec = OnboardingEndpoints.BuildConsoleSpec(tunnel + "/mcp", tunnel + "/");

        Assert.Contains(tunnel + "/mcp", prompt);
        Assert.Contains(tunnel + "/unirse/consola", prompt);
        Assert.Contains("GET " + tunnel + "/.well-known/oauth-protected-resource", spec);
        Assert.Contains("POST " + tunnel + "/connect/register", spec);
        Assert.DoesNotContain("localhost", prompt);
        Assert.DoesNotContain("localhost", spec);
        Assert.DoesNotContain("api:5080", spec);
    }

    [Fact]
    public void ProductionBase_SpecSplitsAuthAndResourceHosts()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);

        Assert.Contains("GET https://mcp.eleoshope.org/.well-known/oauth-protected-resource", spec);
        Assert.Contains("GET https://auth.eleoshope.org/connect/authorize", spec);
        Assert.DoesNotContain("localhost", spec);
    }

    [Fact]
    public void ForwardedHost_OnlyConfiguredPublicHostsAreTrusted()
    {
        var tunnel = PublicBaseUrls.From(
            "https://54d63tg5-5090.uks1.devtunnels.ms/",
            "https://54d63tg5-5090.uks1.devtunnels.ms/mcp");
        Assert.True(tunnel.IsAllowedForwardedHost("54d63tg5-5090.uks1.devtunnels.ms"));
        Assert.False(tunnel.IsAllowedForwardedHost("api:5080"));
        Assert.False(tunnel.IsAllowedForwardedHost("evil.example"));
        Assert.False(tunnel.IsAllowedForwardedHost(null));

        var production = PublicBaseUrls.From(Issuer, Resource);
        Assert.True(production.IsAllowedForwardedHost("auth.eleoshope.org"));
        Assert.True(production.IsAllowedForwardedHost("mcp.eleoshope.org"));
        Assert.False(production.IsAllowedForwardedHost("localhost:5090"));
    }

    [Fact]
    public void HomePage_SignedIn_IsMainPageWithNavigationAndHeaderLogout()
    {
        var html = HomePage.Build(true, "Arlex", "Administrator", "token-123", "arlex@example.org");

        Assert.Contains("Ya estás dentro", html);
        Assert.Contains("Arlex", html);
        Assert.Contains("Administración", html);
        // Real navigation, not a dead-end card (Arlex, 2026-12-20).
        Assert.Contains("href=\"/sala\"", html);
        Assert.Contains("href=\"/unirse\"", html);
        Assert.Contains("href=\"/estado\"", html);
        Assert.DoesNotContain("href=\"/health\"", html);
        // Logout in the header, where Entrar/Registrarme sit anonymous.
        var header = html[..html.IndexOf("</header>", StringComparison.Ordinal)];
        Assert.Contains("/account/logout", header);
        Assert.Contains("Cerrar sesión", header);
        Assert.Contains("token-123", header);
        // Authenticated user always visible in the header (Arlex, 2026-12-29).
        Assert.Contains("Arlex", header);
        Assert.Contains("arlex@example.org", header);
        // Change account + logout visible in the header (Arlex, 2026-12-29).
        Assert.Contains("Cambiar de cuenta", header);
        Assert.Contains("returnUrl", header);
        Assert.Contains("/account/login", header);
        Assert.DoesNotContain("href=\"/account/login\"", html);
        Assert.DoesNotContain("Registrarme", html);
    }

    [Fact]
    public void StatusPage_IsHumanAndLinksBack()
    {
        var html = HomePage.StatusPage(true, "token-123");

        Assert.Contains("Eleos está en marcha", html);
        Assert.Contains("href=\"/\"", html);
        Assert.Contains("Cerrar sesión", html);
    }

    [Fact]
    public void HomePage_Anonymous_ShowsJoinAndLogin()
    {
        var html = HomePage.Build(false, null, null, null);

        Assert.Contains("Unirme a la red", html);
        var header = html[..html.IndexOf("</header>", StringComparison.Ordinal)];
        Assert.Contains("/account/login", header);
        Assert.Contains("Entrar", header);
        Assert.Contains("Registrarme", header);
        Assert.Contains("Sin sesión", header);
        Assert.DoesNotContain("Cerrar sesión", html);
        Assert.DoesNotContain("Ya estás dentro", html);
        // Situational room is Administrator-only: no public link.
        Assert.DoesNotContain("href=\"/sala\"", html);
    }

    [Fact]
    public void HomePage_Volunteer_HasNoSituationalRoomCard()
    {
        var html = HomePage.Build(true, "Vecina", "Volunteer", "token-123");

        Assert.DoesNotContain("href=\"/sala\"", html);
        Assert.Contains("href=\"/unirse\"", html);
    }
}
