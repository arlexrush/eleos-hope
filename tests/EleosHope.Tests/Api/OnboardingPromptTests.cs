using System.Net;
using System.Text;
using EleosHope.Api.Endpoints;
using EleosHope.Api.Security;
using EleosHope.Console.State;
using Microsoft.JSInterop;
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
        // Eleos serves the console (Arlex, 2026-12-31): the agent
        // presents it, never builds interface or a copy.
        Assert.Contains("Mi consola la sirve Eleos", prompt);
        Assert.Contains("/consola", prompt);
        Assert.Contains("no construyas interfaz ni una copia", prompt);
        Assert.Contains("embebida", prompt);
        Assert.Contains("/unirse/consola", prompt);
        Assert.Contains("REGLA DURA", prompt);
        Assert.Contains("no inventes", prompt);
        Assert.Contains("sin esperar aprobación", prompt);
        Assert.Contains("endpoints de máquina", prompt);
        Assert.Contains("JSON crudo", prompt);
        Assert.Contains("estados humanos", prompt);
        Assert.DoesNotContain("solicitante", prompt);
        // Conversational UX model (Arlex, 2026-12-17): MCP is for agents.
        Assert.Contains("El MCP es para ti, mi agente, no para mí", prompt);
        Assert.Contains("por chat o", prompt);
        Assert.Contains("confirmación logística", prompt);
        Assert.Contains("pregunta de reporte o recurso", prompt);
        Assert.Contains("Tu primer mensaje es mi estado", prompt);
        Assert.Contains("revisa mis avisos", prompt);
        // Proactive channel assured by chat, no interface
        // (Arlex, 2026-12-31): watched email or Telegram.
        Assert.Contains("Asegura por chat, sin interfaz, mi correo vigilado", prompt);
        Assert.Contains("solo para avisos de Eleos, o Telegram sin correo", prompt);
        Assert.Contains("vigilado; revisa mis avisos", prompt);
        Assert.Contains("solo te autenticas como tu dueño", prompt);
        // Closed contract, no margin (Arlex, 2026-12-29): Claude
        // built an erratic interface; the spec is literal and
        // anything not in it is asked, never invented.
        Assert.Contains("literal", prompt);
        Assert.Contains("si algo no está en la especificación", prompt);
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
    public void JoinPage_OnePrimaryAction_FourEqualAgents()
    {
        // Expert rebuild (Arlex, 2026-12-31) in Blazor since
        // v4.14 (2027-01-02): value and trust first, one primary
        // action, four agents visually equal, flow with videos
        // after the action, connector help collapsed, invite QR
        // in its own card, no manual-login prominence. The host
        // paints the join facts and an honest fallback; the
        // components render the page.
        var html = OnboardingEndpoints.BuildJoinPage(Resource, Issuer);

        Assert.Contains("name=\"eleos-page\" content=\"unirse\"", html);
        Assert.Contains("name=\"eleos-resource\" content=\"" + Resource + "\"", html);
        Assert.Contains("name=\"eleos-join-url\" content=\"https://auth.eleoshope.org/unirse\"", html);
        Assert.Contains("name=\"eleos-prompt\"", html);
        Assert.Contains("name=\"eleos-chatgpt-link\"", html);
        Assert.Contains("name=\"eleos-claude-link\"", html);
        Assert.Contains("/consola/_framework/blazor.webassembly.js", html);
        // Honest fallback if WebAssembly never starts: real
        // links, QR and prompt, never a dead loading line.
        Assert.Contains("Elige tu agente", html);
        Assert.Contains("Sin usuario ni contraseña", html);
        foreach (var name in new[] { "Muse", "Gemini", "ChatGPT", "Claude" })
            Assert.Contains("Unirme con " + name, html);
        Assert.Contains("/unirse/qr.svg", html);
        Assert.Contains("nadie puede unirse como otra persona", html);
        Assert.Contains("112", html);
        Assert.Contains("¿Ya tienes tu consola? Ábrela aquí", html);
        Assert.Contains("href=\"/consola\"", html);
        Assert.DoesNotContain("type=\"password\"", html);

        var page = ComponentFile("JoinPage.razor");
        Assert.Contains("Elegir mi agente", page);
        Assert.Contains("Sin usuario ni contraseña", page);
        Assert.True(page.IndexOf("<AgentChoice", StringComparison.Ordinal)
            < page.IndexOf("<FlowGuide", StringComparison.Ordinal));
        Assert.Contains("¿Ya tienes tu consola? Ábrela aquí", page);
        Assert.Contains("Tu consola la sirve Eleos", page);

        var agents = ComponentFile("AgentChoice.razor");
        Assert.Equal(4, agents.Split("class=\"eleos-agent\"").Length - 1);
        foreach (var name in new[] { "Muse", "Gemini", "ChatGPT", "Claude" })
            Assert.Contains("Unirme con " + name, agents);
        Assert.Contains("nadie puede unirse como otra persona", agents);

        var connector = ComponentFile("ConnectorHelp.razor");
        Assert.Equal(2, connector.Split("details class=\"eleos-agent-help\"").Length - 1);
        Assert.Contains("id=\"invitar\"", connector);
        Assert.Contains("/unirse/qr.svg", connector);

        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        Assert.Contains("«Conectar a mi gente»", spec);
        Assert.Contains("navegación bidireccional página ↔ consola", spec);
    }
    [Fact]
    public void ProactiveChannel_EmailWatchedOrTelegramMandatory_ByChatNoInterface()
    {
        // Arlex, 2026-12-31: in every integration the agent
        // assures by chat, with no interface, that the person's
        // email is connected to their agent and Eleos notices
        // are watched automatically, with clear consent and
        // only Eleos mail. Telegram is optional with watched
        // email, mandatory without it or when the agent cannot
        // watch email. The page mentions it in one human
        // sentence, with no controls.
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Contains("correo del usuario debe estar conectado al agente", flat);
        Assert.Contains("para que sea proactivo en el flujo", flat);
        Assert.Contains("todo eso lo debe asegurar el agente via chat, nada de interfaz", flat);
        Assert.Contains("consentimiento claro y solo correos de Eleos", flat);
        Assert.Contains("vigilar solo los correos de Eleos para avisarte sin que tengas que preguntarme", flat);
        Assert.Contains("No leeré ningún otro correo", flat);
        Assert.Contains("Solo correos de Eleos: ningún otro correo se lee", flat);
        Assert.Contains("Nunca le pidas la contraseña por chat", flat);
        Assert.Contains("Telegram es opcional", flat);
        Assert.Contains("Telegram es obligatorio", flat);
        Assert.Contains("si tú, el agente, no puedes vigilar correo, Telegram es obligatorio", flat);
        Assert.Contains("todavía no tengo forma de avisarte sin que me preguntes", flat);
        Assert.Contains("Nunca marques correo conectado, vigilancia activa ni Telegram vinculado sin verificación real", flat);
        Assert.Contains("C-14 Canal proactivo asegurado por chat", flat);
        // No interface for it in the console: the closed button
        // map gains no email or Telegram control.
        Assert.DoesNotContain("«Conectar mi correo»", spec);
        Assert.DoesNotContain("«Vincular Telegram»", spec);

        var agents = ComponentFile("AgentChoice.razor");
        var flatHtml = string.Join(" ", agents.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains(
            "Tu agente te pedirá por chat conectar tu correo para avisarte de Eleos sin que tengas que preguntarle; si no conectas tu correo, te guiará para vincular Telegram.",
            flatHtml);
        // One mention, no controls for it on the page.
        Assert.Equal(1, agents.Split("conectar tu correo").Length - 1);
        Assert.DoesNotContain("type=\"email\"", agents);
    }

    [Fact]
    public void ConnectorInstructions_CoverClaudeAndChatGpt()
    {
        // Blazor component since v4.14; the resource URL travels
        // in the host meta the server painted.
        var html = ComponentFile("ConnectorHelp.razor");
        var host = OnboardingEndpoints.BuildJoinPage(Resource, Issuer);

        Assert.Contains(Resource, host);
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
        Assert.Contains("botón sin endpoint real existe", spec);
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
        // Conversational UX model is the norm (Arlex, 2026-12-17),
        // now without forms in the console (2026-12-31).
        Assert.Contains("Modelo de experiencia", spec);
        Assert.Contains("El MCP es para los agentes, no para los humanos", spec);
        Assert.Contains("Interfaz obligatoria mínima", spec);
        Assert.Contains("sin formularios de contraseña en la", spec);
        Assert.Contains("sin formularios de reporte ni de recursos", spec);
        Assert.Contains("por chat o por voz", spec);
        Assert.Contains("confirmación logística", spec);
        // Persistent session: log in once, token refresh invisible.
        Assert.Contains("no debería loguearse otra vez", spec);
        Assert.Contains("refresh token rotativo", spec);
        Assert.Contains("sin pedir login de nuevo", spec);
        Assert.Contains("pregunta de si tiene un reporte o un", spec);
        // No building at all (Arlex, 2026-12-31): Eleos serves it.
        Assert.Contains("Sin construir nada", spec);
        Assert.Contains("no generas interfaz", spec);
        Assert.Contains("primer mensaje", spec);
        Assert.Contains("errores reales sí se comunican", spec);
        // Silent updates + never-dead buttons survive the redesign.
        Assert.Contains("Actualización silenciosa, sin interrumpir", spec);
        Assert.Contains("Posición de lectura, foco y texto a medias se", spec);
        Assert.Contains("animaciones de entrada repetidas", spec);
        Assert.Contains("«Reintentar» solo dentro del flujo que", spec);
        Assert.Contains("Checklist de conformidad (en silencio)", spec);
        // App-minimal redesign (Arlex, 2026-12-31): header only
        // logo + authenticated user, identity read once and never
        // polled, one main view (join video / two actions / flow),
        // Uber-Eats-like advancing flow, addresses after acceptance
        // and origin->destination map only after departure. The
        // v1.x card layout is gone.
        Assert.Contains("app mínima", spec);
        Assert.Contains("sustituyó el layout de tarjetas 0–10", spec);
        Assert.Contains("Encabezado (siempre, fijo, nunca se actualiza)", spec);
        Assert.Contains("Solo dos cosas", spec);
        Assert.Contains("Sin lema, sin insignia de estado, sin «Cerrar sesión»", spec);
        Assert.Contains("se lee una sola vez al conectar", spec);
        Assert.Contains("Prohibido", spec);
        Assert.Contains("sondear `get_my_identity` periódicamente", spec);
        Assert.Contains("la autenticación no se", spec);
        Assert.Contains("actualiza en pantalla", spec);
        Assert.Contains("«Sin ayuda en curso.»", spec);
        Assert.Contains("«Reportar una situación» y «Ofrecer un recurso»", spec);
        Assert.Contains("No existen en esta consola", spec);
        Assert.Contains("«Reporte recibido»", spec);
        Assert.Contains("«Eleos está buscando ayuda»", spec);
        Assert.Contains("«Proveedor propuesto»", spec);
        Assert.Contains("«Solicitud recibida»", spec);
        Assert.Contains("«Ayuda aceptada»", spec);
        Assert.Contains("«Salida confirmada · en camino»", spec);
        Assert.Contains("«Llegada confirmada»", spec);
        Assert.Contains("nunca simula progreso, porcentaje ni tiempos", spec);
        Assert.Contains("`resource` + `reservedQuantity`", spec);
        Assert.Contains("«Desde»", spec);
        Assert.Contains("originAddress", spec);
        Assert.Contains("«Hasta»", spec);
        Assert.Contains("deliveryPoint", spec);
        // Map from the report (Arlex, 2026-12-31 01:47): destination
        // and zone first, no invented origin or route; origin on
        // acceptance, route line only on departure confirmation.
        Assert.Contains("Mapa desde el reporte", spec);
        Assert.Contains("El mapa aparece en cuanto se emite el reporte", spec);
        Assert.Contains("destino en su punto de encuentro", spec);
        Assert.Contains("pin de origen y sin línea de ruta", spec);
        Assert.Contains("sin pin exacto de destino", spec);
        Assert.Contains("se añaden el pin de origen", spec);
        Assert.Contains("Al confirmar la salida", spec);
        Assert.Contains("«Ruta orientativa»", spec);
        // Real map (Arlex, 2026-12-31 03:31): OSM tiles and a real
        // route by vehicle — cycleways for bicycle/scooter, the
        // carriageway for motorcycle/car/van — with honest
        // degradation when the routing service does not answer.
        Assert.Contains("ruta real origen→destino sobre", spec);
        Assert.Contains("teselas de OpenStreetMap", spec);
        Assert.Contains("patinete por ciclovías, moto, coche y furgoneta por", spec);
        Assert.Contains("la calzada, a pie por vías peatonales", spec);
        Assert.Contains("«Ruta real · en bicicleta»", spec);
        Assert.Contains("tráfico en vivo»", spec);
        Assert.Contains("«© OpenStreetMap»", spec);
        Assert.Contains("C-17", spec);
        Assert.Contains("Posición viva solo si `track_case_resources` la", spec);
        Assert.DoesNotContain("Antes no hay mapa", spec);
        Assert.DoesNotContain("Mapa solo tras confirmar la salida", spec);
        Assert.Contains("calles, giros, tráfico ni ETA inventados", spec);
        Assert.Contains("Eleos aún no tiene", spec);
        Assert.Contains("coordenadas para dibujar la ruta", spec);
        Assert.Contains("El encabezado y la identidad no entran en ningún", spec);
        Assert.Contains("Actualización silenciosa real, dato a dato", spec);
        Assert.Contains("Prohibido repintar la tarjeta entera", spec);
        Assert.Contains("Sin botones de actualizar", spec);
        Assert.Contains("la actualización no es silenciosa y no se", spec);
        Assert.Contains("Mapa completo y cerrado: botón → endpoint real", spec);
        Assert.Contains("«Confirmar salida»", spec);
        Assert.Contains("«Confirmar llegada»", spec);
        Assert.Contains("C-01", spec);
        Assert.Contains("C-12", spec);
        // Bidirectional page <-> console navigation (2026-12-31):
        // one visible link, outside the header, plain GET, and it
        // never logs out, switches account or re-authenticates.
        Assert.Contains("«Conectar a mi gente»", spec);
        Assert.Contains("Navegación bidireccional página ↔ consola", spec);
        Assert.Contains("presente en los tres estados A, B y C", spec);
        Assert.Contains("nunca en el encabezado", spec);
        Assert.Contains("sin tokens,", spec);
        Assert.Contains("sin parámetros de identidad", spec);
        Assert.Contains("no cierra sesión, no cambia de", spec);
        Assert.Contains("cuenta, no reautentica a nadie", spec);
        Assert.Contains("GET https://auth.eleoshope.org/unirse (enlace simple", spec);
        Assert.Contains("C-13", spec);
        Assert.DoesNotContain("«Conectar mi gente»** (siempre, primera tarjeta)", spec);
        Assert.DoesNotContain("Tarjetas 0–10 en el orden fijo exacto", spec);
        Assert.DoesNotContain("«Mi ubicación»** (solo con mandato)", spec);
        Assert.DoesNotContain("«Avisos por Telegram»**", spec);
        Assert.DoesNotContain("«Publicar mi oferta»", spec);
    }

    [Fact]
    public void ConsoleSpec_V35_GuidedReportByCatalog()
    {
        // Slice 2 (Arlex, 2027-01-01): the agent fetches the
        // catalog, classifies into one type and asks only its
        // variables; console variables only for reporter/accepted.
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("get_incident_catalog", flat);
        Assert.Contains("reporte guiado por el agente", flat);
        Assert.Contains("pregunta solo las variables de ese tipo", flat);
        Assert.Contains("sin leer el catálogo en voz alta", flat);
        Assert.Contains("C-20 Reporte guiado", flat);
        Assert.Contains("solo a quien reportó o aceptó", flat);
        Assert.Contains("nunca las variables capturadas", flat);
    }

    [Fact]
    public void ConsoleSpec_V36_FamilyLayerUnification()
    {
        // Slice 3 (Arlex, 2027-01-01): family self-report and
        // server unification of the same household event.
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("capa familia", flat);
        Assert.Contains("autorreportarse", flat);
        Assert.Contains("unifica todas las necesidades en un solo reporte", flat);
        Assert.Contains("sin fusionar hogares distintos", flat);
        Assert.Contains("posible duplicado", flat);
        Assert.Contains("auditoría de unificación", flat);
        Assert.Contains("C-21 Capa familia", flat);
    }

    [Fact]
    public void ConsoleSpec_V37_EmergencyLayerOfficialActors()
    {
        // Slice 4 (Arlex, 2027-01-01): emergency/healthcare layer
        // with local social services; verified official actors by
        // territory, coordination by layers, referral first.
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("capa emergencia y sanitaria", flat);
        Assert.Contains("servicios sociales de cada localidad", flat);
        Assert.Contains("perfil institucional verificado", flat);
        Assert.Contains("declare_institutional_profile", flat);
        Assert.Contains("verify_institutional_profile", flat);
        Assert.Contains("no a todo el que esté cerca", flat);
        Assert.Contains("derivación oficial del territorio va primero", flat);
        Assert.Contains("officialReferralRequired", flat);
        Assert.Contains("C-22 Capa emergencia y sanitaria", flat);
    }

    [Fact]
    public void ConsoleSpec_V38_CatastropheLayerAndExternalAlerts()
    {
        // Slice 5 (Arlex, 2027-01-01): catastrophe layer complete
        // and external prediction alerts as data with source and
        // territory, never invented.
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("capa catástrofe", flat);
        Assert.Contains("reunificación solo por derivación", flat);
        Assert.Contains("nunca publica listas de personas", flat);
        Assert.Contains("sin posiciones de actores armados", flat);
        Assert.Contains("register_external_alert", flat);
        Assert.Contains("list_external_alerts", flat);
        Assert.Contains("import_external_alerts", flat);
        Assert.Contains("nunca inventa, repuntúa ni extiende una alerta", flat);
        Assert.Contains("C-23 Capa catástrofe", flat);
    }

    [Fact]
    public void ConsoleSpec_V40_FamilyLinkExternalMonitor()
    {
        // Vínculo monitor-familia (Arlex, 2027-01-01): the agent
        // asks the link, external requirements join the family's
        // report, and the monitor learns only their own outcome.
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("vínculo monitor-familia", flat);
        Assert.Contains("¿cuál es tu vínculo con la familia?", flat);
        Assert.Contains("familyLink", flat);
        Assert.Contains("suma los requerimientos del monitor externo", flat);
        Assert.Contains("solo le informará del resultado de su reporte", flat);
        Assert.Contains("get_my_family_contribution_result", flat);
        Assert.Contains("sin punto exacto y sin variables del hogar", flat);
        Assert.Contains("C-25 Vínculo monitor-familia", flat);
    }

    [Fact]
    public void ConsoleSpec_V41_CopilotPr70Corrections()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("correcciones Copilot PR #70", flat);
        Assert.Contains("omite un nivel de competencia", flat);
        Assert.Contains("sin `layer`", flat);
        Assert.Contains("C-26 Correcciones Copilot PR #70", flat);
    }

    [Fact]
    public void ConsoleSpec_V42_CopilotPr73Corrections()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("correcciones Copilot PR #73", flat);
        Assert.Contains("búsqueda parcial", flat);
        Assert.Contains("solo por región encuentra la alerta", flat);
        Assert.Contains("C-27 Correcciones Copilot PR #73", flat);
    }

    [Fact]
    public void ConsoleSpec_V43_CopilotPr75AlertCoverageContract()
    {
        // Copilot review, PR #75: the MCP contract must not
        // promise territorial coverage the partial search does
        // not give; each alert keeps its real scope.
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("corrección Copilot PR #75", flat);
        Assert.Contains("cada alerta conserva su alcance territorial real", flat);
        Assert.Contains("antes de afirmar cobertura", flat);
        Assert.Contains("C-28 Corrección Copilot PR #75", flat);

        var description = typeof(
                EleosHope.McpTools.Tools.CatastropheTools)
            .GetMethod(nameof(
                EleosHope.McpTools.Tools.CatastropheTools
                    .ListExternalAlerts))!
            .GetCustomAttributes(
                typeof(System.ComponentModel.DescriptionAttribute),
                inherit: false)
            .Cast<System.ComponentModel.DescriptionAttribute>()
            .Single().Description;
        Assert.Contains("partial territory search", description);
        Assert.Contains(
            "does not necessarily cover the whole territory asked",
            description);
        Assert.Contains(
            "keeps its own real territorial scope", description);
        Assert.Contains(
            "read that territory before claiming any coverage",
            description);
        Assert.DoesNotContain(
            "covers the one asked", description);
    }

    [Fact]
    public void ConsoleSpec_V44_SecondMemberVerification()
    {
        // Arlex, 2027-01-01, option 2: the second household
        // member sums with no access and the first member
        // confirms whether they are of their house.
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains(
            "verificación del segundo miembro por confirmación del primero",
            flat);
        Assert.Contains("se suman de inmediato sin acceso", flat);
        Assert.Contains("si esa persona es de su casa", flat);
        Assert.Contains("lo mínimo para reconocerla: su nombre", flat);
        Assert.Contains("list_pending_family_verifications", flat);
        Assert.Contains("confirm_family_member", flat);
        Assert.Contains("reject_family_member", flat);
        Assert.Contains("sigue externo sin ver nada de la familia", flat);
        Assert.Contains("El agente nunca decide por su persona", flat);
        Assert.Contains("C-29 Verificación del segundo miembro", flat);
    }

    [Fact]
    public void ConsoleSpec_V45_CopilotPr79VerificationCorrections()
    {
        // Copilot PR #79: deciding requires cases:report and a
        // concurrent decision has a single winner.
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("correcciones Copilot PR #79", flat);
        Assert.Contains(
            "confirmar o rechazar exige el permiso de reportar", flat);
        Assert.Contains("listar las preguntas sigue siendo de lectura", flat);
        Assert.Contains("La decisión es de un solo ganador", flat);
        Assert.Contains("C-30 Correcciones Copilot PR #79", flat);
    }

    [Fact]
    public void ConsoleSpec_V46_CopilotPr80RepeatReportKeepsState()
    {
        // Copilot PR #80: a repeat report while pending or
        // after rejection keeps the real verification state.
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("corrección Copilot PR #80", flat);
        Assert.Contains("reporta otra vez", flat);
        Assert.Contains("sigue diciendo pendiente", flat);
        Assert.Contains("sigue diciendo rechazada", flat);
        Assert.Contains("C-31 Corrección Copilot PR #80", flat);
    }

    [Fact]
    public void ConsoleSpec_V47_AnnulmentWithoutAnswer()
    {
        // Arlex, 2027-01-01: media hora sin respuesta anula el
        // segundo reporte por completo; el evento complementario
        // se mantiene separado.
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("no responde en media hora", flat);
        Assert.Contains("se anula por completo", flat);
        Assert.Contains("respuesta tardía no lo revive", flat);
        Assert.Contains("evento complementario", flat);
        Assert.Contains("C-32 Anulación sin respuesta", flat);
    }

    [Fact]
    public void ConsoleSpec_V48_CopilotPr83Recalculation()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("recálculo", flat);
        Assert.Contains("base que la propia familia declaró", flat);
        Assert.Contains("propuestas de requerimientos", flat);
        Assert.Contains("C-33 Correcciones Copilot PR #83", flat);
    }

    [Fact]
    public void ConsoleSpec_V410_CopilotPr86BlazorCorrections()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("correcciones Copilot PR #86", flat);
        Assert.Contains("componente por oferta", flat);
        Assert.Contains("más de 5 MB", flat);
        Assert.Contains("formulario limpio", flat);
        Assert.Contains("tiempo de espera agotado de red", flat);
        Assert.Contains("C-35 Correcciones Copilot PR #86", flat);
    }

    [Fact]
    public void ConsoleSpec_V411_ResourceDailyLimits()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("límites diarios de recursos por persona", flat);
        Assert.Contains("comida 3 raciones", flat);
        Assert.Contains("multiplicado por las personas del reporte", flat);
        Assert.Contains("se bloquea con mensaje claro", flat);
        Assert.Contains("C-36 Límites diarios por persona", flat);
    }

    [Fact]
    public void ConsoleSpec_V412_ZonePatternData()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("data agregada de zona", flat);
        Assert.Contains("sin personas, sin punto exacto y sin nombres", flat);
        Assert.Contains("solo justifica preguntar al monitor en diálogo", flat);
        Assert.Contains("nunca negar la ayuda de hoy", flat);
        Assert.Contains("revisión humana", flat);
        Assert.Contains("C-37 Data agregada de zona y patrones", flat);
    }

    [Fact]
    public void ConsoleSpec_V413_CopilotPr90ZoneCorrections()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("código postal y nombre de barrio juntos", flat);
        Assert.Contains("sin mínimo de reportes", flat);
        Assert.Contains("supresión complementaria", flat);
        Assert.Contains("co-reporteros verificados cuentan", flat);
        Assert.Contains("append-only también en PostgreSQL", flat);
        Assert.Contains("C-38 Correcciones Copilot PR #90", flat);
    }

    [Fact]
    public void ConsoleSpec_CarriesDesignNorm()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("app mínima", spec);
        Assert.Contains("Encabezado petróleo con", spec);
        Assert.Contains("logo y usuario", spec);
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
        Assert.Contains("Una acción principal por estado", spec);
        Assert.Contains("#f2b544", spec);
        Assert.Contains("#e8836b", spec);
        Assert.Contains("sin formularios de reporte ni de recursos", spec);
        Assert.Contains("Borrador local", spec);
        Assert.Contains("Vídeo por fase encima del flujo de unión", spec);
        Assert.Contains("solo en el", spec);
        Assert.Contains("estado A", spec);
        Assert.Contains("Avanza solo a la", spec);
        Assert.Contains("bucle continuo, sin parar", spec);
        Assert.Contains("Usuario autenticado visible siempre", spec);
        Assert.Contains("Sin botones Atrás ni Empezar/Siguiente", spec);
        Assert.Contains("no hay autoplay, avance ni", spec);
        Assert.Contains("Sin arrastre y sin 3D", spec);
        Assert.Contains("/unirse/videos/fase-1.mp4", spec);
        Assert.Contains("nunca los regenera el", spec);
        Assert.Contains("SeaweedFS", spec);
        Assert.Contains("sin texto bajo el vídeo", spec);
        Assert.Contains("prefers-reduced-motion", spec);
        Assert.Contains("nunca simula progreso", spec);
        Assert.Contains("activa al instante", spec);
        Assert.Contains("sin esperar", spec);
        Assert.Contains("aprobación", spec);
        Assert.Contains("monitor y", spec);
        Assert.Contains("proveedor. No hay elección", spec);
        Assert.DoesNotContain("Pendiente de aprobación", spec);
        // With a mandate the join video leaves the console: the
        // public page keeps it, the app does not.
        Assert.Contains("En cuanto hay mandato, el vídeo", spec);
        Assert.Contains("desaparece y no vuelve mientras el mandato viva", spec);
    }

    [Fact]
    public void FlowGuide_ShowsFivePhasesWithoutDraggableScene()
    {
        // Arlex, 2026-12-29: the draggable slider did not work; the
        // graphic is now the whole flow in five phases, QR first,
        // advancing automatically as each phase video ends. Blazor
        // component since v4.14, same contract.
        var guide = ComponentFile("FlowGuide.razor");

        Assert.Contains("Escaneas el QR", guide);
        Assert.Contains("Eliges tu agente", guide);
        Assert.Contains("Eleos te da tu consola", guide);
        Assert.Contains("Te registras", guide);
        Assert.Contains("Cuidas", guide);
        Assert.Contains("aria-current", guide);
        Assert.Contains("eleos-phase", guide);
        Assert.DoesNotContain("scene", guide);
        Assert.DoesNotContain("world", guide);
        Assert.DoesNotContain("house3d", guide);
        // Phase video above the path, served by Eleos, with poster.
        Assert.Contains("flowVideo", guide);
        Assert.Contains("/unirse/videos/fase-", guide);
        Assert.Contains(".mp4", guide);
        Assert.Contains("poster=", guide);
        Assert.Contains(".jpg", guide);
        // Automatic continuous loop (Arlex, 2026-12-29): no loop
        // attribute (ended must fire to advance and wrap from
        // phase 5 back to phase 1) and no autoplay attribute (the
        // component starts it, unless prefers-reduced-motion).
        Assert.DoesNotContain("muted loop", guide);
        Assert.DoesNotContain("autoplay muted", guide);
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
        Assert.Contains("ReducedMotionAsync", guide);
        Assert.True(guide.IndexOf("flowVideo", StringComparison.Ordinal)
            < guide.IndexOf("flowPath", StringComparison.Ordinal));
    }
    [Fact]
    public void SeaweedFs_UpdatePathBringsVideosUp()
    {
        // 2026-12-31: compose had SeaweedFS and the Api served the
        // videos, but actualizar-eleos.ps1 never started SeaweedFS
        // nor uploaded anything, and the Api did not depend on it:
        // an update could leave /unirse/videos/* at 404.
        var compose = RepoFile("docker-compose.dev.yml");
        Assert.Contains("seaweedfs:", compose);
        Assert.Contains("chrislusf/seaweedfs", compose);
        Assert.Contains("seaweedfs-data:/data", compose);
        Assert.Contains("Media__S3Endpoint: ${MEDIA_S3_ENDPOINT_CONTAINER:-http://seaweedfs:8333}", compose);
        var apiDepends = compose.IndexOf("seaweedfs:\n        condition: service_started", StringComparison.Ordinal);
        Assert.True(apiDepends >= 0, "Api must depend on seaweedfs.");

        var update = RepoFile("actualizar-eleos.ps1");
        Assert.Contains("'up', '-d', 'seaweedfs'", update);
        Assert.Contains("subir-videos-flujo.ps1') -SoloSiFaltan", update);
        Assert.Contains("/unirse/videos/fase-1.mp4", update);

        var upload = RepoFile("subir-videos-flujo.ps1");
        Assert.Contains("param([switch]$SoloSiFaltan)", upload);
        Assert.Contains("assets\\flow-videos\\fase-$n.$ext", upload);
    }

    private static string RepoFile(string relativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Dockerfile")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, relativePath));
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
        // Blazor landing since v4.14: host paints session facts,
        // components render header and navigation.
        var html = HomePage.Build(true, "Arlex", "Administrator", "token-123", "arlex@example.org");

        Assert.Contains("name=\"eleos-page\" content=\"inicio\"", html);
        Assert.Contains("name=\"eleos-signed-in\" content=\"1\"", html);
        Assert.Contains("name=\"eleos-display-name\" content=\"Arlex\"", html);
        Assert.Contains("name=\"eleos-email\" content=\"arlex@example.org\"", html);
        Assert.Contains("name=\"eleos-antiforgery\" content=\"token-123\"", html);
        Assert.Contains("name=\"eleos-role\" content=\"Administrator\"", html);
        Assert.Contains("Ya estás dentro", html);
        Assert.Contains("Administración", html);
        // Real navigation in the honest fallback, not a dead end.
        Assert.Contains("href=\"/sala\"", html);
        Assert.Contains("href=\"/unirse\"", html);
        Assert.Contains("href=\"/estado\"", html);
        Assert.DoesNotContain("href=\"/health\"", html);
        Assert.DoesNotContain("Registrarme", html);

        var landing = ComponentFile("LandingPage.razor");
        Assert.Contains("Ya estás dentro", landing);
        Assert.Contains("Href=\"/sala\"", landing);
        Assert.Contains("Administrator", landing);
        Assert.Contains("Href=\"/consola\"", landing);
        Assert.Contains("Href=\"/unirse\"", landing);
        Assert.Contains("Href=\"/estado\"", landing);

        // Logout in the header, where Entrar/Registrarme sit
        // anonymous; authenticated user always visible.
        var header = ComponentFile("PaginaHeader.razor");
        Assert.Contains("/account/logout", header);
        Assert.Contains("Cerrar sesión", header);
        Assert.Contains("Cambiar de cuenta", header);
        Assert.Contains("returnUrl", header);
        Assert.Contains("/account/login", header);
        Assert.Contains("Session.DisplayName", header);
        Assert.Contains("Session.Email", header);
        Assert.Contains("AntiforgeryToken", header);
    }
    [Fact]
    public void StatusPage_IsHumanAndLinksBack()
    {
        var html = HomePage.StatusPage(true, "token-123");

        Assert.Contains("name=\"eleos-page\" content=\"estado\"", html);
        Assert.Contains("Eleos está en marcha", html);
        Assert.Contains("href=\"/\"", html);
        var page = ComponentFile("StatusPage.razor");
        Assert.Contains("Eleos está en marcha", page);
        Assert.Contains("Href=\"/\"", page);
        Assert.Contains("Cerrar sesión", ComponentFile("PaginaHeader.razor"));
    }
    [Fact]
    public void HomePage_Anonymous_ShowsJoinAndLogin()
    {
        var html = HomePage.Build(false, null, null, null);

        Assert.Contains("name=\"eleos-page\" content=\"inicio\"", html);
        Assert.Contains("name=\"eleos-signed-in\" content=\"0\"", html);
        Assert.Contains("Unirme a la red", html);
        Assert.Contains("href=\"/account/login\"", html);
        Assert.Contains("Entrar", html);
        Assert.Contains("Registrarme", html);
        Assert.DoesNotContain("Cerrar sesión", html);
        Assert.DoesNotContain("Ya estás dentro", html);
        // Situational room is Administrator-only: no public link.
        Assert.DoesNotContain("href=\"/sala\"", html);

        var header = ComponentFile("PaginaHeader.razor");
        Assert.Contains("Sin sesión", header);
        Assert.Contains("/account/login", header);
        Assert.Contains("Entrar", header);
        Assert.Contains("Registrarme", header);
        var landing = ComponentFile("LandingPage.razor");
        Assert.Contains("Unirme a la red", landing);
    }
    [Fact]
    public void HomePage_Volunteer_HasNoSituationalRoomCard()
    {
        var html = HomePage.Build(true, "Vecina", "Volunteer", "token-123");

        Assert.DoesNotContain("href=\"/sala\"", html);
        Assert.Contains("href=\"/unirse\"", html);
        Assert.Contains("name=\"eleos-role\" content=\"Volunteer\"", html);
        // The card itself is Administrator-only in the component.
        var landing = ComponentFile("LandingPage.razor");
        Assert.Contains("Role == \"Administrator\"", landing);
    }

    [Fact]
    public void ConsoleSpec_V414_PaginaBlazor()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("página de Eleos a Blazor", flat);
        Assert.Contains("mismos componentes y estilos MudBlazor de la consola", flat);
        Assert.Contains("cuatro agentes siguen iguales", flat);
        Assert.Contains("nombre solo con zona y organización opcionales", flat);
        Assert.Contains("activación inmediata y ambos atributos por defecto", flat);
        Assert.Contains("sin login manual como otro usuario", flat);
        Assert.Contains("C-39 Página Blazor", flat);

        // Join confirmation host: real form in the fallback,
        // name only, zone/organization optional, no password.
        var form = OnboardingEndpoints.BuildJoinFormPage("token-123", "/");
        Assert.Contains("name=\"eleos-page\" content=\"registro\"", form);
        Assert.Contains("method=\"post\" action=\"/account/join\"", form);
        Assert.Contains("name=\"displayName\" required", form);
        Assert.Contains("name=\"zone\"", form);
        Assert.Contains("name=\"organization\"", form);
        Assert.Contains("token-123", form);
        Assert.DoesNotContain("type=\"password\"", form);
        var component = ComponentFile("JoinFormPage.razor");
        Assert.Contains("method=\"post\" action=\"/account/join\"", component);
        var flatComponent = string.Join(" ", component.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("monitor/a y proveedor/a a la vez", flatComponent);
    }

    [Fact]
    public void ConsoleSpec_V415_CopilotPr92Corrections()
    {
        // Copilot PR #92 (2027-01-02): the public Blazor pages
        // never booted (base "/" vs runtime under /consola/),
        // their fallbacks trapped signed-in people and omitted
        // the Claude/ChatGPT connector steps, the fallback
        // join form lost typed text at startup, and the skip
        // link left /unirse.
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("C-40 Correcciones Copilot PR #92", flat);
        Assert.Contains("base «/consola/» en todas las páginas", flat);

        // 1+5: fragment links are page-specific absolutes.
        // (The base itself moved in v4.16, Copilot PR #93:
        // public pages use "/" so the base contains their
        // URL, boot resources come from /consola/.)
        var homeAnon = HomePage.Build(false, null, null, null);
        var homeSigned = HomePage.Build(
            true, "Arlex", "Administrator", "token-123", "arlex@example.org");
        var status = HomePage.StatusPage(
            true, "token-123", "Arlex", "arlex@example.org");
        var joinSigned = OnboardingEndpoints.BuildJoinPage(
            Resource, Issuer, true, "Arlex", "arlex@example.org", "token-123");
        var joinForm = OnboardingEndpoints.BuildJoinFormPage("token-123", "/");
        foreach (var html in new[]
                 { homeAnon, homeSigned, status, joinSigned, joinForm })
        {
            Assert.Contains("<base href=\"/\">", html);
            Assert.DoesNotContain("<base href=\"/consola/\">", html);
        }
        Assert.Contains("href=\"/unirse#contenido\"",
            ComponentFile("JoinPage.razor"));
        Assert.Contains("href=\"/#contenido\"",
            ComponentFile("LandingPage.razor"));
        Assert.DoesNotContain("href=\"#contenido\"",
            ComponentFile("JoinPage.razor"));
        Assert.DoesNotContain("href=\"#contenido\"",
            ComponentFile("LandingPage.razor"));

        // 2: authenticated fallbacks carry identity and both
        // real session forms with the antiforgery token;
        // anonymous ones say «Sin sesión» and offer no logout.
        foreach (var html in new[] { homeSigned, status, joinSigned })
        {
            Assert.Equal(2, html.Split(
                "method=\"post\" action=\"/account/logout\"").Length - 1);
            Assert.Contains("Cambiar de cuenta", html);
            Assert.Contains("Cerrar sesión", html);
            Assert.Contains("name=\"__RequestVerificationToken\" value=\"token-123\"", html);
            Assert.Contains("value=\"/account/login\"", html);
            Assert.Contains("Arlex", html);
            Assert.Contains("arlex@example.org", html);
        }
        Assert.Contains("Sin sesión", homeAnon);
        Assert.DoesNotContain("Cerrar sesión", homeAnon);
        // The internal placeholder email is never shown.
        var joinLocal = OnboardingEndpoints.BuildJoinPage(
            Resource, Issuer, true, "Vecina",
            "voluntario-x@eleos.local", "token-123");
        Assert.DoesNotContain("@eleos.local</span>", joinLocal);
        Assert.Contains("Sesión activa", joinLocal);

        // 3: /unirse fallback carries the MCP address and the
        // manual connector steps for Claude and ChatGPT.
        var join = OnboardingEndpoints.BuildJoinPage(Resource, Issuer);
        Assert.Contains("Solo si usas Claude o ChatGPT", join);
        Assert.Contains("<code>" + Resource + "</code>", join);
        Assert.Contains("En Claude", join);
        Assert.Contains("Añadir conector personalizado", join);
        Assert.Contains("En ChatGPT", join);
        Assert.Contains("Añadir servidor MCP", join);
        Assert.Contains("OAuth", join);
        Assert.Contains("No hay usuario ni contraseña de voluntario", join);

        // 4: typed fallback text is captured before Blazor
        // replaces the form and seeds the component.
        Assert.Contains("id=\"eleos-join-fallback-form\"", joinForm);
        var bridge = RepoFile(
            "src/EleosHope.Console/wwwroot/js/eleos-consola.js");
        Assert.Contains("eleos-join-fallback-form", bridge);
        Assert.Contains("joinDraft", bridge);
        Assert.Contains("addEventListener(\"input\"", bridge);
        var formPage = ComponentFile("JoinFormPage.razor");
        Assert.Contains("JoinDraftAsync", formPage);
        Assert.Contains("_displayName = draft.DisplayName", formPage);
    }

    [Fact]
    public void ConsoleSpec_V416_CopilotPr93Corrections()
    {
        // Copilot PR #93 (2027-01-02): base "/consola/" left
        // the public URLs outside the base and Blazor refused
        // to start there; focus restore depended on the first
        // render while the draft arrives asynchronously; the
        // draft script missed the focus of someone already
        // typing when it finished downloading.
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("C-41 Correcciones Copilot PR #93", flat);
        Assert.Contains("loadBootResource", flat);

        // 1: public hosts use base "/" (contains /, /unirse,
        // /estado, /account/join), the console keeps
        // "/consola/", and every host configures its boot
        // resources from /consola/ explicitly.
        var publicHosts = new[]
        {
            HomePage.Build(false, null, null, null),
            HomePage.StatusPage(false, null),
            OnboardingEndpoints.BuildJoinPage(Resource, Issuer),
            OnboardingEndpoints.BuildJoinFormPage("token-123", "/")
        };
        foreach (var html in publicHosts)
        {
            Assert.Contains("<base href=\"/\">", html);
            Assert.DoesNotContain("<base href=\"/consola/\">", html);
        }
        var console = ConsoleEndpoints.BuildConsolePage(
            true, "Arlex", "arlex@example.org", "token-123");
        Assert.Contains("<base href=\"/consola/\">", console);
        foreach (var html in publicHosts.Append(console))
        {
            Assert.Contains(
                "src=\"/consola/_framework/blazor.webassembly.js\" autostart=\"false\"",
                html);
            Assert.Contains("Blazor.start({", html);
            Assert.Contains("loadBootResource", html);
            Assert.Contains(
                "defaultUri.startsWith(\"_framework/\")", html);
            Assert.Contains("return \"/consola/\" + defaultUri;", html);
        }

        // 2: focus is restored as soon as a pending id
        // exists, consumed once, never gated on firstRender.
        var formPage = ComponentFile("JoinFormPage.razor");
        Assert.DoesNotContain("firstRender &&", formPage);
        Assert.Contains("_restoreFocusId = \"\";", formPage);
        Assert.Contains("await Api.FocusIdAsync(focusId);", formPage);

        // 3: the draft bridge captures the element already
        // focused when the script initializes.
        var bridge = RepoFile(
            "src/EleosHope.Console/wwwroot/js/eleos-consola.js");
        Assert.Contains("document.activeElement", bridge);
        Assert.Contains(
            "if (capture(active)) draft.focusedId = active.id;",
            bridge);
    }

    [Fact]
    public void ConsoleSpec_V417_CopilotPr94ChecklistClarification()
    {
        // Copilot PR #94 (2027-01-02): the checklist kept two
        // apparently current base rules, C-40's "/consola/"
        // everywhere and C-41's "/" on public pages. C-41's
        // base rule replaces C-40's; the rest of C-40 stands.
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("C-42 Corrección Copilot PR #94", flat);
        Assert.Contains(
            "la regla de bases de C-41 sustituye la regla de bases de C-40",
            flat);
        Assert.Contains("el resto de C-40 sigue vigente", flat);
        Assert.Contains(
            "esta regla de bases sustituye la de C-40", flat);
        Assert.Contains(
            "regla de bases sustituida por C-41; el resto de C-40 sigue vigente",
            flat);
    }


    [Fact]
    public void ConsoleSpec_V418_LoginConsentSalaBlazor()
    {
        // Arlex, 2027-01-02: what was left in server HTML —
        // legacy/Administrator login, OAuth consent and the
        // situational room — moves to Blazor, same components
        // and reactive state, contracts intact.
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("pasa a Blazor lo que quedaba en HTML del servidor", flat);
        Assert.Contains("login legado/Administrator", flat);
        Assert.Contains("consentimiento OAuth con sus avisos", flat);
        Assert.Contains("sala situacional", flat);
        Assert.Contains("sin login manual como otro usuario", flat);
        Assert.Contains("contraseña nunca la captura ni la lee Blazor", flat);
        Assert.Contains("antiforgery y returnUrl saneado", flat);
        Assert.Contains("sala sigue solo para administración", flat);
        Assert.Contains("Ya no queda ninguna página humana en HTML escrito a mano", flat);
        Assert.Contains("C-43 Login, consentimiento y sala Blazor", flat);

        // Login host: real fallback form, antiforgery, sanitized
        // return URL, anonymous session block, base "/" (the
        // page URL is outside /consola/).
        var login = AccountEndpoints.BuildLoginPage(
            "token-123", "/connect/authorize?x=1");
        Assert.Contains("name=\"eleos-page\" content=\"entrar\"", login);
        Assert.Contains("<base href=\"/\">", login);
        Assert.Contains("id=\"eleos-login-fallback-form\"", login);
        Assert.Contains("method=\"post\" action=\"/account/login\"", login);
        Assert.Contains("name=\"__RequestVerificationToken\" value=\"token-123\"", login);
        Assert.Contains("name=\"returnUrl\"", login);
        Assert.Contains("name=\"email\" required", login);
        Assert.Contains("type=\"password\" name=\"password\" required", login);
        Assert.Contains("href=\"/account/join?returnUrl=", login);
        Assert.Contains("Sin sesión", login);
        Assert.DoesNotContain("Cerrar sesión", login);
        var loginPage = ComponentFile("LoginPage.razor");
        Assert.Contains("method=\"post\" action=\"/account/login\"", loginPage);
        Assert.Contains("LoginDraftAsync", loginPage);
        // The password is never bound or held by the component.
        Assert.DoesNotContain("_password", loginPage);
        var bridge = RepoFile(
            "src/EleosHope.Console/wwwroot/js/eleos-consola.js");
        Assert.Contains("eleos-login-fallback-form", bridge);
        Assert.Contains("loginDraft", bridge);
        Assert.Contains("password value itself is never read", bridge);
        Assert.DoesNotContain("loginDraft.password", bridge);

        // Consent host: every authorize field back as hidden
        // input in the real fallback form, decision buttons,
        // session identity and both logout forms, suspended
        // notice, facts in meta for the component.
        var fields = new List<KeyValuePair<string, string>>
        {
            new("client_id", "agente-1"),
            new("redirect_uri", "https://agente.example/callback"),
            new("code_challenge", "reto-123"),
            new("state", "estado-1")
        };
        var consent = AuthorizationEndpoints.BuildConsentPage(
            "Arlex", "arlex@example.org", "Administrator",
            isApproved: false, "agente-1",
            "cases:report, capacity:publish", fields, "token-123");
        Assert.Contains("name=\"eleos-page\" content=\"autorizar\"", consent);
        Assert.Contains("<base href=\"/\">", consent);
        Assert.Contains("method=\"post\" action=\"/connect/authorize\"", consent);
        Assert.Contains("name=\"code_challenge\" value=\"reto-123\"", consent);
        Assert.Contains("name=\"state\" value=\"estado-1\"", consent);
        Assert.Contains("name=\"decision\" value=\"accept\"", consent);
        Assert.Contains("name=\"decision\" value=\"deny\"", consent);
        Assert.Contains("Tu cuenta está suspendida", consent);
        Assert.Contains("name=\"eleos-client-id\" content=\"agente-1\"", consent);
        Assert.Contains("name=\"eleos-suspended\" content=\"1\"", consent);
        Assert.Contains("eleos-authorize-fields", consent);
        Assert.Equal(2, consent.Split(
            "method=\"post\" action=\"/account/logout\"").Length - 1);
        var consentPage = ComponentFile("ConsentPage.razor");
        Assert.Contains("method=\"post\" action=\"/connect/authorize\"", consentPage);
        Assert.Contains("name=\"decision\" value=\"accept\"", consentPage);
        Assert.Contains("name=\"decision\" value=\"deny\"", consentPage);
        Assert.Contains("AuthorizeFields", consentPage);

        // Bound agent: notice only, no consent form, owner not
        // revealed. Unknown registration: recovery notice with
        // the real /unirse link.
        var bound = AuthorizationEndpoints.BuildBoundAgentPage(
            "Vecina", "vecina@example.org", "token-123");
        Assert.Contains("name=\"eleos-page\" content=\"agente-dueno\"", bound);
        Assert.Contains("Este agente ya tiene dueño", bound);
        Assert.DoesNotContain("action=\"/connect/authorize\"", bound);
        var recovery = UnknownClientRecovery.BuildRecoveryPage(
            false, null, null, null);
        Assert.Contains("name=\"eleos-page\" content=\"agente-registro\"", recovery);
        Assert.Contains("Tu agente necesita registrarse otra vez", recovery);
        Assert.Contains("href=\"/unirse\"", recovery);
        var notice = ComponentFile("NoticePage.razor");
        Assert.Contains("Este agente ya tiene dueño", notice);
        Assert.Contains("Tu agente necesita registrarse otra vez", notice);
        Assert.Contains("solo para administración", notice);

        // Situational room host: real summary and zones in the
        // fallback; no-permission host carries no room data.
        var room = new EleosHope.Application.Features.Situation.SituationalRoomResponse(
            DateTimeOffset.UtcNow,
            EleosHope.Application.Features.Situation.SituationScale.Neighborhood,
            [new EleosHope.Application.Features.Situation.SituationZone(
                "Benimàmet", 3, false, [], [], [], 1, 2)],
            [],
            new EleosHope.Application.Features.Situation.SituationalDashboard(
                EleosHope.Application.Features.Situation.SituationalDashboardConfig.Default,
                new EleosHope.Application.Features.Situation.DashboardLive(
                    3, [], [], [], 1, 2),
                new EleosHope.Application.Features.Situation.DashboardHistory(
                    30, 5, 2, 9, [], "sin tiempos"),
                new EleosHope.Application.Features.Situation.DashboardMobilization(
                    [], 4, 4, null, [], []),
                []));
        var sala = SituationRoomEndpoints.BuildSituationRoomPage(
            "Arlex", "arlex@example.org", "token-123", room);
        Assert.Contains("name=\"eleos-page\" content=\"sala\"", sala);
        Assert.Contains("<base href=\"/\">", sala);
        Assert.Contains("3 incidencias activas", sala);
        Assert.Contains("Benim&#224;met", sala); // HtmlEncode
        Assert.Contains("Reporte administrativo", sala);
        var noPermission = SituationRoomEndpoints.BuildNoPermissionPage(
            "Vecina", "vecina@example.org", "token-123");
        Assert.Contains("name=\"eleos-page\" content=\"sala-sin-permiso\"", noPermission);
        Assert.Contains("solo para administración", noPermission);
        Assert.DoesNotContain("incidencias activas", noPermission);
        var salaPage = ComponentFile("SituationRoomPage.razor");
        Assert.Contains("Dashboard.Config.Cards", salaPage);
        Assert.Contains("RefreshRoomAsync", salaPage);
        Assert.Contains("TimeSpan.FromSeconds(30)", salaPage);
        var api = RepoFile("src/EleosHope.Console/State/ConsoleApi.cs");
        Assert.Contains("/sala/datos?escala=", api);
        var root = ComponentFile("EleosRoot.razor");
        Assert.Contains("<LoginPage />", root);
        Assert.Contains("<ConsentPage />", root);
        Assert.Contains("<SituationRoomPage />", root);
        Assert.Contains("<NoticePage />", root);

        // No hand-written HTML shell remains.
        var shell = RepoFile(
            "src/EleosHope.Api/Endpoints/PageShell.cs");
        Assert.DoesNotContain("static string Wrap", shell);
        Assert.DoesNotContain("<style>", shell);
    }


    [Fact]
    public async Task ConsoleSpec_V419_CopilotPr96Corrections()
    {
        // Copilot PR #96: unknown-client recovery must run
        // before UseAuthentication (OpenIddict rejects the
        // unknown client_id inside it, ID2052), painting the
        // session from an explicit cookie authentication; the
        // situational room discards stale answers.
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal("4.19", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("correcciones Copilot PR #96", flat);
        Assert.Contains("antes de la autenticación", flat);
        Assert.Contains("recibía ID2052 en vez de la página de recuperación", flat);
        Assert.Contains("señal invalid_client", flat);
        Assert.Contains("autentica la cookie de sesión explícitamente", flat);
        Assert.Contains("generación de petición", flat);
        Assert.Contains("nunca datos de barrio bajo el botón de ciudad", flat);
        Assert.Contains("C-44 Correcciones Copilot PR #96", flat);

        var program = RepoFile("src/EleosHope.Api/Program.cs");
        var recoveryAt = program.IndexOf(
            "app.UseMiddleware<UnknownClientRecovery>();",
            StringComparison.Ordinal);
        var authenticationAt = program.IndexOf(
            "app.UseAuthentication();", StringComparison.Ordinal);
        Assert.True(recoveryAt >= 0 && authenticationAt > recoveryAt,
            "UnknownClientRecovery must run before UseAuthentication.");
        var recovery = RepoFile(
            "src/EleosHope.Api/Security/UnknownClientRecovery.cs");
        Assert.Contains("AuthenticateAsync(", recovery);
        Assert.Contains("IdentityConstants.ApplicationScheme", recovery);

        // Room generation, behaviourally: a slow barrio answer
        // landing after the ciudad answer is discarded whole.
        var state = new ConsoleState(new ConsoleApi(
            new HttpClient(new RoomHandler(async request =>
            {
                var ciudad = request.RequestUri!.Query.Contains("ciudad");
                if (!ciudad)
                    await Task.Delay(250);
                return RoomJson(ciudad ? "ciudad" : "barrio");
            }))
            { BaseAddress = new Uri("https://eleos.example/") },
            new NullJsRuntime()));
        var barrio = state.RefreshRoomAsync("barrio");
        var ciudad = state.RefreshRoomAsync("ciudad");
        await Task.WhenAll(barrio, ciudad);
        Assert.Equal("ciudad", state.RoomScale);
        Assert.Equal("ciudad", state.Room!.Scale);

        // A stale failure (the silent poll) landing after a
        // newer success must not replace it with an error.
        var calls = 0;
        var polled = new ConsoleState(new ConsoleApi(
            new HttpClient(new RoomHandler(async _ =>
            {
                if (Interlocked.Increment(ref calls) == 1)
                {
                    await Task.Delay(250);
                    return new HttpResponseMessage(
                        HttpStatusCode.InternalServerError)
                    {
                        Content = new StringContent(
                            "{\"message\":\"fallo viejo\"}",
                            Encoding.UTF8, "application/json")
                    };
                }
                return RoomJson("ciudad");
            }))
            { BaseAddress = new Uri("https://eleos.example/") },
            new NullJsRuntime()));
        var poll = polled.RefreshRoomAsync();
        var button = polled.RefreshRoomAsync("ciudad");
        await Task.WhenAll(poll, button);
        Assert.Equal("ciudad", polled.Room!.Scale);
        Assert.DoesNotContain("fallo viejo", polled.RoomStatus);
        Assert.Contains("Actualizado", polled.RoomStatus);
    }

    private static HttpResponseMessage RoomJson(string scale) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(
                "{\"generatedAt\":\"2027-01-02T12:00:00+00:00\","
                + "\"scale\":\"" + scale + "\",\"zones\":[],\"pins\":[],"
                + "\"dashboard\":{\"config\":{\"cards\":[],\"scale\":\""
                + scale + "\",\"zone\":null,\"periodDays\":30,"
                + "\"resourceType\":null,\"urgency\":null},"
                + "\"live\":{\"activeCases\":0,\"casesByUrgency\":[],"
                + "\"pendingNeeds\":[],\"resourcesAvailable\":[],"
                + "\"commitmentsOnTheWay\":0,\"volunteersOnDuty\":0},"
                + "\"history\":{\"periodDays\":30,\"reportedInPeriod\":0,"
                + "\"closedInPeriod\":0,\"closedTotal\":0,\"buckets\":[],"
                + "\"responseTimesNote\":\"\"},"
                + "\"mobilization\":{\"commitmentsByStatus\":[],"
                + "\"acceptedOrCompleted\":0,\"completed\":0,"
                + "\"acceptanceRate\":null,"
                + "\"resourcesMobilizedByType\":[],"
                + "\"resourcesMobilizedByZone\":[]},"
                + "\"impactByZone\":[]}}",
                Encoding.UTF8, "application/json")
        };

    private sealed class RoomHandler(
        Func<HttpRequestMessage, Task<HttpResponseMessage>> respond)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            respond(request);
    }

    private sealed class NullJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(
            string identifier, object?[]? args) =>
            ValueTask.FromResult(default(TValue)!);

        public ValueTask<TValue> InvokeAsync<TValue>(
            string identifier, CancellationToken cancellationToken,
            object?[]? args) =>
            ValueTask.FromResult(default(TValue)!);
    }

    private static string ComponentFile(string name) =>
        RepoFile("src/EleosHope.Console/Components/" + name);
}
