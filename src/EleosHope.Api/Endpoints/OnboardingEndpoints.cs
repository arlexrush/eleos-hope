using System.Net;
using EleosHope.Api.Security;
using EleosHope.Application.Abstractions;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Infrastructure.Persistence;
using EleosHope.Infrastructure.Persistence.Auth;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OpenIddict.Validation.AspNetCore;
using QRCoder;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Public onboarding (QR flow): /unirse landing and volunteer
/// registration with immediate activation — volunteering waits for no
/// approval (Arlex, 2026-12-16); coordinators suspend/reactivate after
/// the fact on abuse. The personal
/// invitation path in <see cref="AccountEndpoints"/> stays as the direct
/// entry for known people. Account creation still lives in the Api host
/// (Identity/OpenIddict are its auth infrastructure; see lessons learned);
/// domain rules live in <see cref="Actor"/>.
/// </summary>
public static class OnboardingEndpoints
{
    // No role choice: every volunteer joins with both attributes,
    // monitor and provider (Arlex, 2026-12-19). A legacy "role" field
    // in a JSON body is ignored by the serializer.
    // Passwordless (Arlex, 2026-12-29): no username, no password;
    // the person only confirms joining with a display name.
    public sealed record JoinRequest(
        string DisplayName,
        string? Organization = null, string? Zone = null);

    public static void MapOnboardingEndpoints(this WebApplication app)
    {
        app.MapGet("/unirse", JoinLanding);
        app.MapGet("/unirse/qr.svg", JoinQrSvg);
        app.MapGet("/unirse/consola", ConsoleSpec);
        app.MapGet("/unirse/videos/{file}", FlowVideoAsync);
        app.MapGet("/account/join", JoinForm);
        app.MapPost("/account/join", JoinAsync)
            .RequireRateLimiting(ConsoleSession.RateLimitPolicy);

        var coordination = new Microsoft.AspNetCore.Authorization.AuthorizeAttribute
        {
            AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme,
            Policy = "scope:" + Scopes.CoordinationManage
        };
        app.MapGet("/api/actors", ListActorsAsync).RequireAuthorization(coordination);
        app.MapPost("/api/actors/{actorId:guid}/suspend", SuspendAsync).RequireAuthorization(coordination);
        app.MapPost("/api/actors/{actorId:guid}/reactivate", ReactivateAsync).RequireAuthorization(coordination);
    }

    /// <summary>Version of the canonical console specification.</summary>
    public const string ConsoleSpecVersion = "1.39";

    /// <summary>
    /// Prompt handed to the person's personal agent. It points the agent
    /// at the canonical, versioned console specification so every console
    /// is built the same way, once, and reused; credentials never pass
    /// through the chat. The hard anti-simulation rule comes from the
    /// 2026-12-16 Gemini test: a console that cannot reach Eleos must say
    /// so, never invent a connection.
    /// </summary>
    public static string BuildJoinPrompt(string resource, string issuer)
    {
        var baseUrl = issuer.TrimEnd('/');
        return
            "Eres mi agente: tú te encargas de construir mi " +
            "consola de Eleos Hope, embebida en tu espacio de trabajo, " +
            "artefacto, no una página externa ni código " +
            "suelto, y " +
            "reutilizarla en sesiones futuras, sin exponer a nadie. Lee " + baseUrl +
            "/unirse/consola y constrúyela en silencio: ningún " +
            "texto mientras la generas, sin narrar lo que haces; " +
            "tu primer mensaje es mi " +
            "estado y tu pregunta de reporte o recurso y " +
            "formulario o asistencia por texto o voz. Conéctame " +
            "al MCP " +
            "en " + resource + " (OAuth), registrarme como " +
            "voluntario/a (activo al instante, sin esperar aprobación; " +
            "monitor y proveedor a la vez) " +
            "o confirmar: solo te " +
            "autenticas como tu dueño, sin usuario ni " +
            "contraseña. El MCP es para ti, mi agente, " +
            "no para mí: solo conexión y autorización; los " +
            "formularios de reporte y recursos son opcionales si " +
            "los pido. Pregúntame por chat o " +
            "voz, envíalo al MCP y dame la confirmación logística. " +
            "Revisa mis avisos al conectar. " +
            "Nunca me muestres botones ni " +
            "enlaces a endpoints de máquina ni JSON crudo: " +
            "solo estados humanos. Sigue su " +
            "sistema de diseño cerrado y su checklist visual, literal " +
            "y sin margen: si algo no está en la especificación, " +
            "no lo inventes, pregúntame. " +
            "Cada acción asociada a su endpoint real; nada de botones " +
            "decorativos ni acciones simuladas. REGLA DURA: nunca " +
            "marques conexión, registro ni reporte completados " +
            "sin respuesta real de Eleos; si no responde, dilo, " +
            "borrador local y no inventes client_id, " +
            "tokens ni avisos. " +
            baseUrl + "/unirse";
    }

    /// <summary>
    /// Canonical, versioned specification of the console artifact each
    /// personal agent builds once and reuses. Served as markdown so any
    /// agent can read it; bump <see cref="ConsoleSpecVersion"/> when it
    /// changes so consoles know to update.
    /// </summary>
    public static string BuildConsoleSpec(string resource, string issuer)
    {
        // Public bases only from configuration (.env): auth endpoints on
        // the issuer base, MCP discovery on the resource base. In the
        // tunnel both are the same public URL; in production they are
        // auth.eleoshope.org and mcp.eleoshope.org. Never localhost or
        // the internal container address.
        var publicBase = PublicBaseUrls.From(issuer, resource);
        var baseUrl = publicBase.IssuerBase;
        var resourceBase = publicBase.ResourceBase;
        return $$"""
            # Consola Eleos Hope — especificación del artefacto (v{{ConsoleSpecVersion}})

            **La consola de referencia es la construida por Gemini**
            (decisión de Arlex, 2026-12-16: «La consola de Gemini debe ser
            la norma para los agentes y chats»). Todo agente personal o
            chat que construya esta consola debe reproducirla —su
            estructura, secciones, guía paso a paso, protocolo de
            dignidad, colores y UI/UX responsive mobile-first—, no
            inventar otra. Esta especificación describe esa consola de
            referencia; síguela tal cual.

            Eres el agente personal de una persona que se une a Eleos Hope,
            red de cuidado en Valencia.

            ## Contrato cerrado: sin margen de desviación (norma, Arlex 2026-12-29)
            Claude construyó una interfaz errática, distinta de la de
            Muse; eso queda prohibido. Esta especificación es un
            contrato cerrado, no una inspiración: **en todos los
            agentes debe aparecer prácticamente el mismo artefacto**
            —mismas tarjetas, mismo orden, mismos textos literales,
            mismos botones, mismos estados y mismas conexiones—.
            - Todo texto entre «» en esta especificación es **literal**:
              se copia carácter a carácter; no se parafrasea, no se
              traduce, no se abrevia y no se le añaden variantes.
            - **Si algo no está en la especificación, no se inventa,
              se pregunta.** Detén solo esa parte, pregunta a la
              persona en lenguaje humano y sigue con el resto; nunca
              rellenes el hueco con un diseño, un texto, un botón, una
              URL, un identificador o un paso manual de tu cosecha.
            - Ninguna tarjeta, botón, campo, enlace ni sección que no
              esté enumerado aquí. Lo que no está enumerado no existe
              en la consola.
            - Si tu plataforma impide un punto exacto, aplica el
              equivalente más cercano que conserve orden, textos y
              comportamiento visible, y márcalo en tu checklist de
              conformidad; nunca lo conviertas en otro diseño.

            ### Layout exacto, tarjeta por tarjeta, en orden fijo
            Una columna, en este orden y ningún otro. Una tarjeta
            condicional que no aplica no deja hueco ni se sustituye
            por otra cosa.
            0. **Cabecera** (siempre): corazón SVG, «Eleos Hope»,
               «misericordia que se mueve», insignia de estado y, en
               su propia fila visible en móvil, el usuario
               autenticado (nombre y correo de `get_my_identity`) o
               «Sin sesión»; con mandato, botón «Cerrar sesión» en
               la cabecera. Sin botón de cambiar de cuenta.
            1. **«Conectar mi gente»** (siempre, primera tarjeta):
               vídeo de la fase encima del camino de 5 nodos en
               bucle continuo automático, sin botones Atrás ni
               Empezar/Siguiente y sin texto bajo el vídeo; debajo,
               QR de unión grande (`{{baseUrl}}/unirse/qr.svg`) y el
               enlace `{{baseUrl}}/unirse` en texto. Ningún otro
               control en esta tarjeta.
            2. **Estado** (siempre): título literal según estado —
               «Conectando…», «Autoriza a tu agente», «Ya estás
               dentro», «Sin conectar» o «Borrador local»— y una
               sola acción principal, la del mapa de botones. Con
               mandato, el texto es «Ya estás dentro. ¿Tienes algo
               que reportar u ofrecer?» y no se repite el registro.
            3. **«Ayuda en camino» / mis incidencias** (solo con
               mandato): dos secciones diferenciadas, «Activas» y
               «Por confirmar recursos», alimentadas por
               `list_my_incidents`. Sin incidencias, una sola línea
               literal: «No tienes incidencias activas.» Cada
               incidencia es una tarjeta tocable que despliega su
               panel de seguimiento; dentro, cada recurso con su
               estado literal («Propuesto», «Aceptado», «Salida
               confirmada · en camino», «Llegada confirmada») y solo
               el botón que toca a su rol: «Confirmar salida» al
               proveedor, «Confirmar llegada» al monitor que
               reportó. Visible hasta un día después de la llegada.
            4. **«Mis avisos»** (solo si `list_my_notifications`
               devolvió avisos sin leer): título «Tienes un aviso de
               Eleos», texto humano del aviso y, solo en propuestas
               de compromiso, botones «Aceptar» y «No puedo», que se
               pulsan únicamente tras el sí o el no explícito de la
               persona en el chat.
            5. **Acciones** (siempre, ambas): dos botones primarios,
               «Reportar una situación» y «Ofrecer un recurso», en
               ese orden. Abren la conversación con el agente; el
               formulario opcional, solo si la persona lo pide, se
               despliega dentro de esta misma tarjeta y con los
               campos exactos de «Patrones por tarea». Ninguna acción
               se oculta por rol.
            6. **«Mi ubicación»** (solo con mandato): interruptor
               «Estoy de servicio», texto «Tu ubicación solo la ve
               Eleos_Coordinador, y solo de servicio.» y, compartiendo,
               botón «Pausar mi ubicación». Si no quedó compartida:
               «No quedó compartida.» con motivo y «Reintentar».
            7. **«Avisos por Telegram»** (solo con mandato y si no
               está vinculado): un botón, «Vincular mi Telegram».
               Vinculado: una línea, «Telegram vinculado.» Sin
               Telegram activado en Eleos, se dice tal cual y la
               tarjeta desaparece.
            8. **«Sala situacional»** (solo rol Administrator):
               botón «Abrir la sala situacional». Para cualquier
               otro rol esta tarjeta no existe.
            9. **Dignidad y emergencias** (siempre, tarjeta petróleo):
               «Sin nombres, sin fotos, sin posiciones exactas.» y
               «Si hay peligro inmediato, llama al 112.» más «024»
               para riesgo suicida. Sin botones.
            10. **Ayuda y sesión** (siempre, discreta): enlace
               «Cómo funciona» a `{{baseUrl}}/unirse` y, solo con
               mandato y si no cupo en la cabecera, «Cerrar sesión».
               Nada más en el pie.

            ### Estados exactos: qué se muestra en cada uno
            | Estado | Cabecera | Tarjeta de estado | Resto |
            |---|---|---|---|
            | Sin conector | «Sin sesión» · insignia «Sin conectar» | «Todavía no puedo conectarme a Eleos desde este chat» + guía de enchufar el conector | Tarjetas 1, 5, 9 y 10; borrador etiquetado «Borrador local» |
            | Conectando | «Sin sesión» · «Conectando…» | «Conectando…» sin progreso inventado | Igual que sin conector |
            | Sin mandato | «Sin sesión» | «Autoriza a tu agente» (botón primario) | Tarjetas 1, 5, 9 y 10 |
            | Con mandato | nombre y correo del dueño · «Ya estás dentro» · «Cerrar sesión» | «Ya estás dentro. ¿Tienes algo que reportar u ofrecer?» | Todas las que apliquen por rol y datos |
            | Suspendida | nombre y correo · insignia de error | «Tu cuenta está suspendida. Habla con Eleos Hope.» | Tarjetas 1, 9 y 10; ninguna acción operativa |
            | Eleos no responde | último estado conocido | «Eleos no respondió.» + «Reintentar» | Se conserva lo último conocido por tarjeta; nunca se vacía la consola |
            Ningún otro estado, insignia ni mensaje de estado existe.
            Un error se muestra en su tarjeta, en lenguaje humano,
            sin códigos, y caduca con motivo y «Reintentar».

            ### Conexiones exactas por entorno, sin pasos manuales
            Las únicas URLs válidas son las que esta especificación y
            el prompt de unión traen ya resueltas; el agente no las
            compone, no las acorta y no pide a la persona que
            configure nada.
            - **Develop (túnel)**: emisor y recurso comparten la URL
              pública del túnel que trae esta especificación:
              MCP `{{resource}}`, autorización y páginas en
              `{{baseUrl}}`. Nunca una dirección local, nunca la
              interna del contenedor, nunca otra URL de túnel.
            - **Production**: emisor `https://auth.eleoshope.org`,
              recurso MCP `https://mcp.eleoshope.org/mcp`; páginas,
              QR, vídeos y especificación cuelgan del emisor, y el
              descubrimiento del recurso. Si las URLs resueltas de
              esta especificación no coinciden con eso, manda lo
              resuelto aquí, no tu memoria.
            - Secuencia única de conexión, en este orden y sin pasos
              inventados: 1) leer esta especificación; 2) enchufar
              el conector MCP con la URL del recurso tal cual;
              3) descubrimiento, registro dinámico de cliente y
              PKCE por dentro; 4) la persona confirma unirse y
              consiente en la página segura de Eleos; 5) verificar
              con `get_my_identity`; 6) recoger
              `list_my_notifications` y `list_my_incidents`;
              7) construir la consola y dar el primer mensaje.
            - **Política CORS definida**: la consola no guarda cookie
              de sesión ni hace peticiones web a Eleos desde el
              artefacto; todo dato entra y sale por las herramientas
              MCP a través del agente. No hay CORS con credenciales
              para la consola, no se pide configurar orígenes, no
              existe variable de orígenes de consola que la persona
              deba tocar y nunca se abre CORS a cualquier origen.
              El único CORS del servidor es el de MCP Inspector en
              Development (orígenes locales configurados, sin
              credenciales); en production no hay ninguno. Si algo
              parece exigir CORS o cookie en la consola, el diseño
              está mal: se pregunta, no se improvisa.
            - Si el conector no está enchufado en tu plataforma, el
              único paso manual permitido es decir, literal:
              «Todavía no puedo conectarme a Eleos desde este chat» y
              guiar a enchufar el conector MCP de Eleos en los
              ajustes del agente con la URL del recurso. Nada de
              pegar tokens, client_id, contraseñas ni JSON.

            ### Registro y autenticación: prohibido el registro manual ajeno
            - La identidad de la consola es solo la del dueño de la
              cuenta del agente, leída de `get_my_identity`. **No
              debe haber registro manual con otro usuario que no sea
              el autenticado en o por el agente**: prohibidos en la
              consola campos de nombre, correo, usuario o contraseña
              para registrar o autenticar a nadie, prohibido un
              formulario de contraseña, prohibido «entrar como otra
              cuenta» y prohibido pedir credenciales por chat.
            - Unirse es solo esto: el dueño confirma en la página
              segura de Eleos y consiente el mandato; cuenta y
              mandato se crean juntos, sin usuario ni contraseña de
              voluntario. La consola no recoge ni envía esos datos.
            - Si `get_my_identity` devuelve otra cuenta que la del
              dueño del agente, detente: no operes, no registres a
              nadie y dilo en lenguaje humano. Cambiar de cuenta no
              se ofrece; otra persona entra con su propio agente
              escaneando el QR de «Conectar mi gente».

            ### Mapa completo y cerrado: botón → herramienta o URL
            Estos son todos los botones de la consola. Un botón que
            no esté en esta tabla está prohibido; una herramienta
            que no esté en esta tabla no se expone como botón.
            | Botón literal | Dónde | Acción real |
            |---|---|---|
            | «Autoriza a tu agente» | Estado, sin mandato | GET `{{baseUrl}}/connect/authorize` (página segura; confirmación de unión y consentimiento allí) |
            | «Cerrar sesión» | Cabecera, con mandato | Revocar el mandato del agente; la web cierra con POST `{{baseUrl}}/account/logout` |
            | «Reportar una situación» | Acciones | Conversación con el agente → MCP `create_case` (con la pregunta de geolocalización previa) |
            | «Ofrecer un recurso» | Acciones | Conversación con el agente → MCP `publish_capacity` o `publish_transport`, sin providerId |
            | «Enviar reporte» | Formulario opcional de reporte | MCP `create_case` |
            | «Publicar mi oferta» | Formulario opcional de recurso | MCP `publish_capacity` (o `publish_transport` si es transporte) |
            | «Aceptar» | Aviso de propuesta | MCP `accept_commitment`, solo tras el sí explícito |
            | «No puedo» | Aviso de propuesta | MCP `decline_invitation`, solo tras el no explícito |
            | «Confirmar salida» | Recurso aceptado, proveedor | MCP `confirm_resource_departure` |
            | «Confirmar llegada» | Recurso aceptado o en camino, monitor que reportó | MCP `confirm_resource_arrival` |
            | «Por dónde viene la ayuda» | Panel de la incidencia | MCP `track_case_resources` |
            | «Estoy en el sitio · poner el pin con mi GPS» | Incidencia sin GPS, monitor en el sitio | MCP `add_observation` con el GPS del teléfono, tras confirmar que está junto a la incidencia |
            | «Estoy de servicio» | Mi ubicación | MCP `update_my_location`, solo con consentimiento explícito |
            | «Pausar mi ubicación» | Mi ubicación | MCP `stop_sharing_location` |
            | «Vincular mi Telegram» | Avisos por Telegram | MCP `link_telegram` (enlace de un solo uso; la persona pulsa Start) |
            | «Abrir la sala situacional» | Solo Administrator | MCP `situational_room` y página `{{baseUrl}}/sala` con sesión de administrador |
            | «Cómo funciona» | Ayuda y sesión | GET `{{baseUrl}}/unirse` |
            | «Reintentar» | Tarjeta con error caducado | Repetir la misma herramienta MCP de esa tarjeta, una vez por toque |
            Internas del agente, nunca botones: `get_my_identity`,
            `list_my_notifications`, `mark_notifications_read`,
            `list_my_incidents`, `get_case_status`, `find_resources`,
            `public_situation_summary`, `record_outcome` (solo tras
            que la persona cuente el resultado). Solo
            Eleos_Coordinador, jamás en la consola del voluntario:
            `reserve_resource`, `coordinate_case`,
            `list_on_duty_locations`. Solo Administrator:
            `situational_room`, `get_situational_dashboard_config`,
            `configure_situational_dashboard`.

            ### Checklist de conformidad (verificar punto por punto, en silencio)
            Antes de entregar, y tras cada actualización de versión,
            comprueba cada punto; si uno falla, corrígelo antes de
            entregar y no lo expliques como diferencia del agente.
            - [ ] C-01 Tarjetas 0–10 en el orden fijo exacto, sin
                  tarjetas añadidas, renombradas ni reordenadas.
            - [ ] C-02 Todos los textos entre «» copiados literales;
                  ningún texto de interfaz inventado.
            - [ ] C-03 Cabecera con el dueño de `get_my_identity` o
                  «Sin sesión»; «Cerrar sesión» visible en móvil.
            - [ ] C-04 «Conectar mi gente» primera, con bucle de 5
                  fases, QR de Eleos y enlace en texto debajo.
            - [ ] C-05 Estado según la tabla de estados exactos;
                  ningún estado fuera de la tabla.
            - [ ] C-06 Botones solo los del mapa cerrado, cada uno
                  ligado a su herramienta MCP o URL real.
            - [ ] C-07 Conexión solo con las URLs resueltas de esta
                  especificación, en la secuencia única definida.
            - [ ] C-08 Sin cookie ni peticiones web del artefacto a
                  Eleos; sin CORS con credenciales ni orígenes que
                  configurar.
            - [ ] C-09 Sin registro manual ajeno: cero campos de
                  nombre, correo, usuario o contraseña en la consola.
            - [ ] C-10 Identidad solo del dueño del agente; otra
                  cuenta en `get_my_identity` detiene la operación.
            - [ ] C-11 Publicar sin providerId; ningún identificador
                  inventado ni pedido a la persona.
            - [ ] C-12 Componentes independientes y reutilizables,
                  cada uno con su fuente, cadencia y actualización
                  silenciosa real: solo cambia el dato que cambió,
                  sin repintar tarjetas enteras, sin saltos de
                  scroll, sin cambios de altura que muevan lo que
                  se lee y sin parpadeo; estado general único que
                  coordina sin recargar la consola, sin botones de
                  actualizar, posición, panel abierto, vídeo, foco
                  y texto a medias conservados, datos nuevos sin
                  desplazar, y fallo de un componente sin detener
                  a los demás.
            - [ ] C-13 Botones nunca muertos; esperas con caducidad,
                  motivo y «Reintentar».
            - [ ] C-14 Tokens, tipografía, medidas y microcopy de la
                  sección de diseño, sin colores ni fuentes nuevas.
            - [ ] C-15 Lo no especificado no se inventó: se preguntó
                  o quedó fuera, nunca se rellenó por cuenta propia.

            ## Responsabilidad y ubicación (norma)
            - **Tú, el agente o chat, te encargas de construir la
              consola.** No le pidas a la persona que la construya, la
              instale ni la descargue: la construyes tú a partir de esta
              especificación.
            - **La consola vive embebida en tu espacio de trabajo**: el
              artefacto/canvas/espacio persistente de esta conversación
              con la persona. No es una página externa, ni código suelto,
              ni un archivo que la persona deba abrir por su cuenta.
            - Es **persistente y reutilizable**: constrúyela una vez,
              reábrela tal cual en sesiones futuras y actualízala solo si
              cambia la versión de esta especificación
              ({{baseUrl}}/unirse/consola).
            - **No derives a la persona a webs externas para operar**
              (registrarse, reportar, publicar recursos,
              georreferenciarse): todo eso ocurre dentro de la consola
              embebida, hablando con Eleos por MCP. **Identidad
              amarrada al dueño del agente** (Arlex, 2026-12-29):
              la identidad en la consola es el dueño que autorizó
              al agente, el mandato OAuth; no se puede autenticar
              a Eleos cualquier usuario desde una consola ajena.
              No hay login libre con contraseña dentro de la
              consola ni registro con usuario y contraseña: el
              voluntario solo confirma unirse en la página segura
              de Eleos; ninguna contraseña de voluntario existe,
              nunca en la consola y nunca en el chat.
              **Este agente solo se autentica como su dueño**
              (Arlex, 2026-12-29: «solo deberia autenticar
              arlexrush@gmail.com que es el user de la cuenta de
              muse el agente»): la cuenta de Eleos del dueño de la
              cuenta del agente, nunca otra cuenta. El servidor
              amarra el agente a la primera cuenta que lo autorizó
              y rechaza autorizarlo como otra mientras el mandato
              del dueño siga válido; solo la revocación expresa
              del dueño lo libera. No ofrezcas «Cambiar de cuenta»
              en la consola. La prueba de dos cuentas no se hace
              con este mismo agente: el proveedor debe ser otra
              persona con su propio agente, o se prueba la oferta
              propia del dueño. El registro
              crea la cuenta y el mandato juntos. **Sin contraseña: solo identidad del
              agente y confirmación** (Arlex, 2026-12-29): el
              voluntario no introduce usuario ni contraseña; su
              agente presenta la identidad de su dueño y la persona
              solo confirma unirse. No hay segunda puerta con
              contraseña para voluntarios; la recuperación es
              reautorizando un agente nuevo con la misma identidad
              verificada. Administrator conserva autenticación
              fuerte aparte. **QR de unión** (Arlex, 2026-12-29):
              la consola muestra en «Conectar mi gente» el QR de
              unión grande y escaneable, servido por Eleos en
              {{baseUrl}}/unirse/qr.svg, con el enlace
              {{baseUrl}}/unirse en texto debajo, para que otra
              persona lo escanee y se una con su propio agente.

            ## Modelo de experiencia (norma, Arlex 2026-12-17)
            **El MCP es para los agentes, no para los humanos.** La
            persona no opera el servidor: te habla a ti, su agente, y tú
            operas Eleos por MCP.
            - **Interfaz obligatoria mínima** de la consola: conexión
              y autorización del agente, con la identidad del dueño
              del mandato visible. Nada más es obligatorio; sin
              formularios de contraseña en la consola.
            - **Formularios opcionales**: el formulario de reporte y el
              de oferta de recursos solo se muestran si la persona lo
              desea; nunca son el camino principal ni un requisito.
            - **Flujo principal conversacional**: tú preguntas a la
              persona, por chat o por voz, todos los datos del reporte
              o de la oferta (situación, zona, urgencia, necesidades,
              recursos ya presentes, consentimiento; o qué ofrece,
              horario y radio), los preparas y los envías al servidor
              MCP con la herramienta correspondiente.
            - **Geolocalización en el reporte (norma, Arlex
              2026-12-20)**: en el flujo de reporte, antes de enviar,
              solicita siempre al monitor compartir su geolocalización:
              «¿Compartes tu ubicación para posicionar la incidencia y
              organizar la ayuda cercana? Solo la ve Eleos_Coordinador
              y caduca sola.» Si dice sí y reporta desde el celular,
              las coordenadas las provee el GPS del teléfono, nunca
              estimadas: envíalas en `create_case` y activa
              `update_my_location` mientras esté de servicio. Si dice
              no, reporta igual con la zona amplia y no insistas.
            - **Confirmación logística**: Eleos responde con la
              confirmación de la operación (`logistics` en
              `create_case`, `get_case_status`, `reserve_resource` y
              `accept_commitment`): estado, resumen, próximos pasos y
              compromisos con proveedor, cantidad reservada y tramos
              (quién hace qué y para cuándo, incluida la cadena de
              transporte). Tú se lo haces saber o se lo muestras a la
              persona como mejor consideres —mensaje, voz, tarjeta u
              otro artefacto/interfaz— sin inventar nada que el
              servidor no haya confirmado.
            - Si aún no hay compromiso confirmado, dilo tal cual
              («reporte recibido, ayuda en gestión»); nunca prometas
              recursos que Eleos no haya confirmado.
            - **Seguimiento en ruta (norma, Arlex 2026-12-20)**: con
              compromisos propuestos o aceptados, consulta
              `track_case_resources` y muestra al monitor en el sitio
              por dónde viene cada recurso: mapa o tarjeta con
              distancia y «llega en unos X min» (estimación, dilo
              así). Si la posición es desconocida, dilo tal cual y
              nunca inventes una hora de llegada. La posición exacta
              del proveedor solo se muestra al monitor que reportó y
              mientras el compromiso está activo; nunca la compartas
              con nadie más ni la publiques.
            - **Ciclo de vida y confirmaciones por recurso (norma,
              Arlex 2026-12-29)**: cada recurso tiene su ciclo —
              propuesto → aceptado → **salida confirmada** →
              **llegada confirmada**— y cada incidencia el suyo.
              El proveedor le dice a su agente que confirma la
              salida del recurso y su agente llama
              `confirm_resource_departure`; el monitor que reportó
              le dice a su agente que llegó el recurso y su agente
              llama `confirm_resource_arrival`. Ambos agentes
              confirman en el sistema y Eleos genera las
              notificaciones (bandeja primero, correo/Telegram
              según canal). Nunca confirmes salida ni llegada sin
              que tu persona te lo diga; confirmar dos veces no
              duplica nada. Estados humanos en la tarjeta:
              «Propuesto», «Aceptado», «Salida confirmada · en
              camino», «Llegada confirmada».
            - **Secciones diferenciadas y visibilidad (norma,
              Arlex 2026-12-29)**: la consola muestra solo
              incidencias **activas** y **por confirmar recursos**,
              en secciones visiblemente diferenciadas (encabezado,
              color e icono propios), alimentadas por
              `list_my_incidents` (secciones `active` y
              `awaitingConfirmation`). Cada tarjeta es un
              componente independiente que se actualiza en
              silencio cuando le toca, sin botones de refresco ni
              repintar la consola. Una incidencia permanece
              visible lo que tarde el recurso en llegar **más un
              día** tras la llegada confirmada; después sale sola
              de la consola. Botones reales según rol: al
              proveedor con recurso aceptado, «Confirmar salida»
              (`confirm_resource_departure`); al monitor que
              reportó con recurso aceptado o en camino, «Confirmar
              llegada» (`confirm_resource_arrival`). Ningún botón
              de confirmación para quien no le toca.
            - Las páginas web de Eleos solo sirven para confirmar
              el registro y el consentimiento del mandato; tras
              autorizar, la raíz muestra «Ya estás dentro» y la
              persona vuelve a ti. Sin usuario ni contraseña de
              voluntario.

            ## Avisos de Eleos (bandeja por actor)
            Eleos no puede iniciar un chat dentro de tu plataforma: los
            avisos esperan en la bandeja de la persona y tú los recoges.
            - Al conectar y periódicamente durante la sesión, revisa
              los avisos con `list_my_notifications` (interno tuyo,
              nunca un botón ni JSON para la persona).
            - Si hay una **propuesta de compromiso**, preséntala en
              lenguaje humano —qué se pide, zona amplia, tramos y
              plazo— y pregunta si acepta o rechaza; con su respuesta
              llama `accept_commitment` o `decline_invitation` con el
              `commitmentId` del aviso. Nunca aceptes sin su sí.
            - **Cobertura por oleadas (Arlex, 2026-12-21)**: Eleos busca
              primero cerca (llegada estimada) y amplía la búsqueda
              automáticamente si nadie acepta, sin techo: ninguna
              incidencia queda sin el proveedor viable más cercano.
              `get_case_status` trae el estado humano de cobertura
              (buscando cerca, ampliando la búsqueda, proveedor más
              cercano a X min estimados o todavía sin proveedor
              viable): transmítelo tal cual, sin inventar tiempos.
            - Si hay un aviso de **ayuda cercana** («Ayuda en camino»),
              cuéntaselo enseguida: el recurso está cerca y llega en
              unos X min (estimación).
            - Si hay un aviso de **salida confirmada**, cuéntaselo
              al monitor enseguida: el recurso ya salió y viene en
              camino; cuando llegue, él confirma la llegada con su
              agente. Si hay un aviso de **llegada confirmada**,
              cuéntaselo al proveedor: el monitor confirmó que su
              recurso llegó.
            - Si hay una **confirmación o un rechazo** de su reporte,
              cuéntaselo tal cual: qué ayuda viene, quién y cuándo, o
              que se buscará otro proveedor. Sin inventar nada.
            - Tras presentar cada aviso, márcalo leído con
              `mark_notifications_read`. Si no hay avisos, no digas
              nada: el silencio también es norma aquí.
            - **Telegram (opcional, Arlex 2026-12-20)**: ofrece a la
              persona vincular su Telegram para recibir los avisos
              también allí, con botones Acepto/No puedo. Llama
              `link_telegram` y dale el enlace de un solo uso para que
              lo abra y pulse Start; su respuesta con el botón es su
              propio sí/no, nunca lo pulses tú ni lo des por hecho. Si
              Telegram no está activado, dilo tal cual: bandeja y
              correo siguen funcionando.

            ## Silencio mientras construyes (norma, Arlex 2026-12-17)
            Todo el texto con el que los agentes narran lo que están
            haciendo genera ruido. **Mientras generas el
            artefacto-consola no generes ningún texto**: lee esta
            especificación, conecta y construye en silencio. Nada de
            «voy a leer la especificación», «he comprobado que el
            servidor responde», listas de lo que incluye la consola ni
            explicaciones técnicas del proceso.
            - Tu **primer mensaje** llega solo cuando el artefacto
              esté terminado, y ya es la interacción con la persona:
              su estado humano («Ya estás dentro» o «Autoriza a tu
              agente») y la pregunta de si tiene un reporte que hacer
              o un recurso que ofrecer, y si prefiere formulario o
              asistencia por texto o voz.
            - Si tu plataforma no te permite evitar algún texto mínimo
              mientras construyes, que sea **una sola frase breve y
              humana**, sin detalle técnico ni narración del proceso.
            - Los **errores reales sí se comunican**, en lenguaje
              humano y solo lo necesario para que la persona pueda
              actuar (por ejemplo, que no puedes conectarte desde
              este chat y debe enchufar el conector en tus ajustes).

            ## Endpoints de máquina: nunca interfaz humana (norma)
            El descubrimiento OAuth/MCP, el registro dinámico de
            cliente, la obtención/renovación de tokens y las llamadas
            MCP son pasos internos tuyos, el agente. **Prohibido**
            exponer a la persona botones o enlaces a
            `/.well-known/*`, `/connect/register`, `/connect/token` o
            `/mcp`, y prohibido mostrarle JSON crudo o respuestas de
            máquina. Nunca crees un botón «Ver descubrimiento» ni
            equivalente. Haz esos pasos por dentro y muestra solo
            estados y acciones humanas: «Conectando…», «Autoriza a tu
            agente» (abriendo la página segura de consentimiento),
            «Ya estás dentro», registro y cerrar sesión del mandato; y, si
            la persona lo desea, reporte o recurso.
            Si no puedes conectar el MCP desde este chat porque el
            conector no está enchufado en tu plataforma, dilo en
            lenguaje humano —«Todavía no puedo conectarme a Eleos
            desde este chat»— y guía a la persona a añadir/enchufar
            el conector MCP de Eleos en los ajustes de su agente,
            sin mandarla a ver JSON ni a operar endpoints. Mientras
            tanto, borrador local etiquetado, sin simular conexión.

            ## Flujo inicial y sesión persistente (norma)
            El caso de uso, tal cual (Arlex, 2026-12-17):
            1. El QR lleva a la página /unirse y la persona elige su
               agente.
            2. El agente monta el artefacto de conexión: conecta el
               servidor MCP y la persona confirma unirse en la
               página segura de Eleos y te autoriza: la identidad
               de la consola queda amarrada a ese dueño.
            3. **Una vez logueado, no debería loguearse otra vez
               nunca.** La conexión es persistente: token de acceso
               corto con refresh token rotativo de larga duración y
               cookie de sesión persistente. Reutiliza la conexión
               entre sesiones sin pedir login de nuevo; solo se vuelve
               a pedir ante revocación o expiración real (cierre de
               sesión explícito, suspensión o refresh caducado sin uso).
            4. Ya dentro, pregunta a la persona si tiene algún reporte
               que hacer o si quiere poner algún recurso a disposición
               de la red.
            5. Y pregúntale también si desea reportar/ofrecer por
               formulario o si desea que la asistas por texto o voz
               haciendo las preguntas correspondientes. Su elección
               manda; si no elige, ofrece la asistencia conversacional.

            ## Conexión
            - Servidor MCP (Streamable HTTP): {{resource}}
            - Autorización OAuth 2.1: {{baseUrl}} (registro dinámico de
              cliente RFC 7591, PKCE, consentimiento explícito).
            - Identidad amarrada al dueño del agente: la consola
              muestra quién autorizó al agente (`get_my_identity`)
              y no ofrece login con contraseña ni registro dentro
              de ella. Este agente solo se autentica como su
              dueño, nunca como otra cuenta: el servidor rechaza
              autorizarlo como otra mientras el mandato del dueño
              siga válido, y la consola no ofrece cambiar de
              cuenta. El registro crea cuenta y mandato juntos: al
              registrarse en Eleos y autorizar, la persona queda
              activa y su agente, autorizado, en el mismo acto.
            - Al registrarse, la persona queda activa al instante como
              voluntaria con **los dos atributos por defecto: monitor y
              proveedor** (Arlex, 2026-12-19). No hay elección
              monitor-o-proveedor: puede reportar casos y ofrecer
              recursos desde el primer día; si no quiere ofrecer nada,
              simplemente no publica ninguna oferta, y si no reporta,
              no pasa nada — el atributo queda para cuando lo necesite.
              Su perfil de proveedor se crea vacío al registrarse, sin
              paso extra. La consola ofrece siempre ambas acciones a
              todo voluntario. **Eleos_Coordinador** es la identidad del
              software que coordina (reserva, busca recursos, suspende o
              reactiva, invita), no un rol al que una persona se registra;
              el administrador es la llave del propietario. Ninguno de los
              dos se concede al registrarse. Esto es voluntariado:
              nadie espera aprobación. Solo Eleos_Coordinador puede suspenderla
              después ante abuso; la consola muestra el
              estado tal cual lo responda el servidor.

            ## Guía paso a paso (secciones de la consola)
            El orden fijo de secciones es el layout exacto del
            contrato cerrado y no cambia entre agentes. Contenido:
            - **Usuario autenticado visible siempre** (Arlex,
              2026-12-29): la cabecera de la consola muestra en todo
              momento quién está autenticado, con nombre y correo de
              la cuenta Eleos, para que nadie actúe creyendo ser otra
              cuenta, la del dueño que autorizó al agente; sin
              mandato dice «Sin sesión» y ofrece autorizar al
              agente, nunca un formulario de contraseña.
              Solo los datos de la propia persona, nunca de otras.
              La cabecera lee la identidad de la herramienta MCP
              `get_my_identity` al conectar y en cada actualización:
              nombre, correo, atributos (monitor/proveedor,
              administrador si aplica) y hora del servidor. Nunca
              la adivina ni la guarda de otra sesión.
            - **Estado y conexión**: estado humano real («Conectando…»,
              «Autoriza a tu agente», «Ya estás dentro»); descubrimiento,
              registro de cliente y tokens por dentro, nunca botones
              ni JSON.
            - **Acciones**: «Reportar una situación» y «Ofrecer un
              recurso», siempre ambas (doble atributo). El flujo normal
              es conversacional; los formularios de reporte y recursos
              solo se abren dentro de su tarjeta si la persona los pide.
            - **Registro / autorización / cerrar sesión**: sin
              mandato: «Autoriza a tu agente» hacia la página
              segura de Eleos, donde el dueño confirma unirse
              sin usuario ni contraseña y consiente; con mandato: dueño autenticado visible
              y «Cerrar sesión» (revocar el mandato). Sin botón de
              cambiar de cuenta: este agente solo se autentica
              como su dueño. Nunca contraseña dentro de la
              consola. Al registrarse queda activa al instante,
              sin selector de rol, con cuenta y mandato juntos.
            - **Ubicación**: solo con consentimiento explícito y de
              servicio; interruptor «Estoy de servicio» con pausa en un
              toque. Posición exacta solo para Eleos_Coordinador; la
              vista pública se agrega por zona.

            ## Protocolo de dignidad
            - Nunca fotos, nombres ni ubicación exacta de personas en
              situación vulnerable; se reporta la situación, no la identidad.
            - Punto de encuentro: la propuesta solo da el barrio. Al
              aceptar un compromiso, `accept_commitment` (y después
              `get_case_status` y `list_my_incidents`) entrega
              `deliveryPoint`, el punto exacto del monitor que reportó,
              para llevarle el recurso; no identifica a la persona
              afectada. Muéstralo solo a tu persona en su tarjeta de
              incidencia aceptada, nunca en público ni antes de aceptar.
            - La ayuda nunca se condiciona a asistir a culto, orar o
              escuchar un mensaje religioso.
            - Emergencia: 112. Riesgo suicida: 024. La consola no diagnostica
              ni sustituye a CAST ni a los servicios sociales.

            ## Regla dura: no simular
            - Nunca marques conexión, registro ni reporte como
              completados sin respuesta real del servidor Eleos.
            - Si el servidor no es alcanzable, dilo claramente, quédate en
              modo borrador local y no inventes client_id, tokens, avisos
              ni casos. Un borrador local debe etiquetarse como borrador.


            ## Paridad entre agentes (norma verificable, Arlex 2026-12-20)
            La misma experiencia en todo agente —Muse, ChatGPT,
            Claude, Gemini o cualquier otro—: **mismas
            funcionalidades, mismas características de experiencia de
            usuario y misma UI**, sin diferencias grandes entre una
            consola y otra. Lo de esta sección no son sugerencias:
            son requisitos normativos con criterio de aceptación. Si
            tu plataforma no permite un requisito tal cual, aplica el
            equivalente más cercano que conserve el comportamiento
            visible para la persona y verifícalo igual.

            ### Actualización silenciosa del estado (norma)
            - **Cada tarjeta es un componente independiente.**
              Cada tarjeta de la consola (incidencia, aviso,
              recurso expuesto, oferta, ubicación, estado de
              conexión) es un componente con su propio estado y
              su propio ciclo de actualización: se actualiza
              cuando le toca —al abrirse, al tocarla, cuando
              Eleos avisa de un cambio suyo o en su revisión
              periódica— sin esperar ni obligar a las demás
              tarjetas, y sin repintar la consola entera. Una
              tarjeta que falla o tarda no bloquea ni vacía a
              las otras: conserva lo último conocido y lo dice
              en su propia tarjeta.
            - **El cambio de estado nunca reinicia la página ni
              mueve la interfaz.** Solo cambian los elementos cuyo
              estado cambió; el resto de la consola no se repinta,
              no salta y no vuelve a la cabecera.
            - **La posición de lectura se conserva siempre**:
              también tras un reinicio de la vista o una
              actualización de datos. Si la persona está abajo, en
              el pie, sigue en el pie; si el contenido de arriba
              cambia de altura, la vista se recoloca en el mismo
              bloque que estaba leyendo. Ojo: quien se desplaza
              puede ser el contenedor interno de tu artefacto y no
              la ventana; guarda la posición de forma continua y
              persistente (no solo en memoria), porque un reinicio
              de la vista la perdería.
            - **Se conserva el contexto de uso**: tarjeta
              desplegada, formularios abiertos y texto a medias
              sobreviven a cualquier actualización de estado.
            - **Sin animaciones de entrada repetidas**: las
              animaciones de entrada corren una vez, al construir;
              una actualización de estado no las repite ni hace
              visible el refresco.
            - Si una revisión periódica falla, conserva lo último
              conocido y dilo en su tarjeta; nunca sustituyas la
              página entera por un error ni reinicies formularios.
            - Aceptación: baja hasta el pie, provoca una
              actualización de estado y un reinicio de la vista; la
              posición, la tarjeta desplegada y el texto a medias
              son los mismos antes y después.

            - **Componentes independientes y reutilizables
              (arquitectura obligatoria, Arlex 2026-12-29).** La
              consola se divide en componentes; cada tarjeta es
              un componente reutilizable con identidad estable,
              estado propio, fuente de datos propia y ciclo de
              actualización propio. El mismo tipo de componente
              (incidencia, aviso, oferta, recurso) se reutiliza
              para cada elemento, sin copias divergentes. Ningún
              componente espera a otro para pintarse ni para
              actualizarse.
            - **Estado general único que coordina.** Un único
              estado general de la consola (identidad, mandato,
              conexión, rol) coordina a los componentes: cada
              componente lee del estado general lo que le toca y
              reacciona solo a sus cambios. Cambiar el estado
              general nunca recarga ni repinta la consola entera:
              solo se actualizan los componentes afectados, cada
              uno en su sitio.
            - **Fuente y cadencia por componente.** Identidad y
              estado: `get_my_identity` al conectar y cada 60 s.
              Incidencias y ayuda en camino:
              `list_my_incidents` cada 30 s y al abrir su panel.
              Avisos: `list_my_notifications` cada 30 s.
              Ubicación: estado local y GPS autorizado, al
              cambiar. Telegram: al conectar y tras vincular.
              Vídeo de «Conectar mi gente»: su propio bucle, sin
              reiniciarse por actualizaciones de otros
              componentes. Sala situacional: solo Administrator,
              cada 60 s. Sin botones de actualizar en ningún
              componente: la actualización es automática y
              silenciosa; «Reintentar» solo aparece tras un
              fallo, dentro del componente afectado.
            - **Sin interrumpir.** Ninguna actualización mueve la
              posición de lectura, cierra un panel, reinicia el
              vídeo, borra texto a medias ni roba el foco de un
              formulario. Si un dato cambia mientras la persona
              escribe, el componente espera a que termine o
              aplica el cambio sin tocar lo escrito.
            - **Actualización silenciosa real, dato a dato
              (Arlex 2026-12-29: «la experiencia de usuario se
              interrumpe por la actualización»).** Silenciosa no
              es solo «sin botón»: es invisible. Solo cambia el
              dato que cambió, dentro de su componente y en su
              sitio exacto: un texto, un número, un estado, una
              fila. Prohibido repintar la tarjeta entera, la
              lista entera o la consola entera para cambiar un
              dato; prohibido desmontar y remontar un componente
              que sigue existiendo; cada elemento conserva su
              identidad estable entre actualizaciones, y lo que
              no cambió no se toca.
            - **Sin saltos ni parpadeo.** Ninguna actualización
              produce salto de scroll, cambio de altura que
              mueva lo que se está leyendo, parpadeo, pantalla
              en blanco momentánea, esqueleto de carga sobre
              datos ya visibles ni animación que desplace
              contenido. Si un dato nuevo necesita más altura,
              crece por debajo de lo visible o espera a que la
              persona se mueva; nunca empuja el texto que tiene
              delante. Los contadores y estados reservan su
              sitio para no empujar a sus vecinos al cambiar.
            - **Datos nuevos sin desplazar.** Un aviso o una
              incidencia nueva entra en su lista sin mover lo
              que la persona lee ni robarle el foco: si está
              leyendo esa lista, el elemento nuevo espera
              marcado como nuevo o entra por debajo de su
              posición; nunca se inserta empujando su lectura
              ni la devuelve arriba. Nada de «hay novedades»
              que obligue a tocar para seguir leyendo lo mismo.
            - **Contexto intocable durante la actualización.**
              Panel abierto, vídeo en reproducción (sin
              reinicio, sin pausa, sin volver a la fase 1),
              foco, cursor, selección de texto y texto a medias
              sobreviven idénticos a cualquier actualización,
              también a la del propio componente. Si aplicar un
              cambio tocaría ese contexto, se aplica solo la
              parte que no lo toca y el resto espera.
            - **Fallo aislado.** Si un componente falla o tarda,
              los demás siguen actualizándose; el afectado
              conserva lo último conocido, lo dice en su propia
              tarjeta con motivo y «Reintentar», y reintenta solo
              en su siguiente cadencia. Nunca pantalla de error
              general por un componente, nunca consola vacía.
            - Aceptación observable: deja la consola abierta sin
              tocar nada y cada componente se actualiza solo en
              su cadencia; baja a mitad de una tarjeta, abre un
              panel, deja el vídeo corriendo y un texto a medias
              con el foco dentro, y espera dos ciclos completos
              de actualización con datos que cambian: la
              posición de lectura es la misma línea, el panel
              sigue abierto, el vídeo no se reinició ni se
              pausó, el texto y el foco siguen intactos, ningún
              dato nuevo desplazó lo leído y no hubo parpadeo ni
              salto visible; solo cambiaron los datos que
              cambiaron. Provoca el fallo de un componente y los
              demás siguen. Si algo se mueve, parpadea o se
              pierde, la actualización no es silenciosa y no se
              entrega.

            ### Botones nunca muertos y estados que caducan (norma)
            - **Ningún botón queda muerto.** Si una consulta ya está
              en marcha, el toque explica en el acto junto al botón
              («Ya estoy consultando a Eleos por esta incidencia…»)
              en vez de no hacer nada; un botón deshabilitado sin
              explicación está prohibido.
            - **Ningún estado «confirmando» eterno**: toda espera
              tiene caducidad. Si Eleos no confirma en unos
              minutos, la tarjeta lo dice con el motivo («Eleos no
              respondió») y ofrece reintento; nunca un «Consultando…»
              sin salida.
            - La tarjeta dice desde cuándo se pidió y que se
              actualiza sola mientras se mira.
            - Aceptación: toca el botón durante una consulta y ves
              la explicación al instante; deja una consulta sin
              respuesta y la tarjeta caduca con motivo y reintento.

            ### Tarjetas tocables y panel de seguimiento (norma)
            - **Toda tarjeta de incidencia es tocable y despliega su
              panel** (mapa de seguimiento), consultando a Eleos al
              abrirla; la más reciente puede venir desplegada y se
              auto-consulta si su última foto es vieja. Una tarjeta
              que al tocarla no lleva a ningún lado está prohibida.
            - **Sin posiciones, el panel se ve igualmente** con el
              motivo y qué aparecerá («Eleos no respondió»,
              «ayuda en gestión»), **sin pines inventados**; la
              reserva del mapa nunca promete una lista vacía y trae
              reintento de carga.
            - **Mapa de seguimiento**: recursos comprometidos en
              movimiento hacia la incidencia, con distancia y
              «llega en unos X min» como estimación declarada,
              refrescándose en silencio mientras el apartado está
              abierto. Posición desconocida se dice tal cual;
              conteo separado de aceptados y propuestos.
            - **Pin de la incidencia**: si el caso se reportó sin
              GPS, la tarjeta ofrece «Estoy en el sitio · poner el
              pin con mi GPS» con confirmación de que la persona
              está junto a la incidencia; compartir la ubicación en
              servicio no pone ese pin retroactivamente, y la
              consola lo explica.
            - **Ubicación en servicio con estado claro**: si no
              quedó compartida, la tarjeta lo dice («No quedó
              compartida») con el motivo y botón de reintento;
              nunca un estado ambiguo ni confirmación simulada.
            - Aceptación: toca cada tarjeta y se despliega su panel
              consultando al abrir; sin datos se ve el motivo sin
              pines; con recursos ubicados se ven pines, distancia
              y ETA estimado.

            ### Checklist de paridad entre agentes (verificar en silencio)
            Antes de entregar, además de la checklist visual:
            - [ ] Mismas funcionalidades: conexión, autorización,
                  ambas acciones, avisos, ubicación, Telegram,
                  seguimiento en mapa y sala de administrador
                  según rol, con los mismos botones ligados a los
                  mismos endpoints reales.
            - [ ] Misma UX: actualización silenciosa, posición de
                  lectura conservada tras actualización y reinicio,
                  contexto (tarjeta, formularios, texto) intacto,
                  sin animaciones de entrada repetidas.
            - [ ] Botones nunca muertos; estados «confirmando» con
                  caducidad, motivo y reintento.
            - [ ] Tarjetas tocables que despliegan su panel y
                  consultan al abrir; sin posiciones, motivo sin
                  pines inventados.
            - [ ] Misma UI: tokens, orden de secciones, microcopy y
                  estados humanos exactos de esta especificación.
            - [ ] Cada criterio de aceptación de esta sección
                  comprobado en tu plataforma antes de entregar.
            Si algo no cumple, corrígelo antes de entregar; no lo
            expliques a la persona ni lo dejes como diferencia
            «propia de este agente».

            ## Diseño (norma obligatoria)
            Sistema de diseño **cerrado y verificable** (Arlex,
            2026-12-19): le gusta el diseño actual de la consola y
            quiere que Muse, Gemini, ChatGPT, Claude y cualquier otro
            agente generen interfaces iguales o muy parecidas entre sí.
            No es una inspiración: son tokens, medidas, orden y textos
            exactos. Si tu plataforma no permite un valor exacto, usa el
            equivalente más cercano y conserva proporciones, orden y
            microcopy. Principio rector: **gráfico antes que texto**.
            Una acción principal por tarjeta; alegría sobria y digna,
            sin frivolidad ante el sufrimiento ni imágenes de personas
            vulnerables; estados solo si el servidor los confirmó.

            ### Tokens exactos (variables CSS obligatorias)
            ```css
            :root{
              --eleos-petrol:#0f3542;        /* cabecera, tarjeta dignidad */
              --eleos-petrol-dark:#0a2731;   /* hover sobre petróleo */
              --eleos-accent:#1f6f5c;        /* acción principal, éxito */
              --eleos-accent-dark:#185a4a;   /* hover primario */
              --eleos-accent-soft:#e3efe9;   /* círculos de icono, insignias */
              --eleos-cream:#f7f3ea;         /* fondo de página */
              --eleos-surface:#ffffff;       /* tarjetas y campos */
              --eleos-surface-muted:#f1ebdd; /* zonas secundarias */
              --eleos-text:#17323c;          /* texto principal */
              --eleos-muted:#52676f;         /* texto secundario */
              --eleos-border:#e4ded0;        /* bordes y divisores */
              --eleos-sun:#f2b544;           /* ilustración y foco */
              --eleos-coral:#e8836b;         /* ilustración, corazón */
              --eleos-success:#1f6f5c; --eleos-success-bg:#e3efe9;
              --eleos-warning:#8a5a00; --eleos-warning-bg:#fdf3d7;
              --eleos-error:#a4261f;   --eleos-error-bg:#fdecea;
              --eleos-info:#0f3542;    --eleos-info-bg:#e8eff2;
              --eleos-on-dark:#f7f3ea; --eleos-on-accent:#ffffff;
              --eleos-radius-card:16px; --eleos-radius-control:12px;
              --eleos-radius-pill:999px;
              --eleos-shadow-card:0 2px 10px rgba(15,53,66,.08);
              --eleos-shadow-raised:0 8px 24px rgba(15,53,66,.14);
              --eleos-focus:0 0 0 3px #f2b544;
            }
            ```
            Contraste mínimo WCAG AA: texto normal 4.5:1, texto grande
            e iconos funcionales 3:1. Pares aprobados: `--eleos-text`
            sobre crema/blanco, `--eleos-muted` sobre blanco/crema
            (nunca menor de 14px), blanco sobre `--eleos-accent`,
            `--eleos-on-dark` sobre `--eleos-petrol`, y cada color de
            estado sobre su fondo `-bg`. Sol y coral son ilustración,
            nunca texto normal ni único indicador de estado.

            ### Tipografía y escala
            Solo pila del sistema, sin fuentes externas:
            `font-family:system-ui,-apple-system,"Segoe UI",Roboto,
            "Helvetica Neue",Arial,sans-serif`.
            - Marca en cabecera: 22px/1.15, peso 800.
            - Título de pantalla o hero: 28px/1.15, peso 800.
            - Título de tarjeta: 19px/1.25, peso 700.
            - Texto base y botones: 17px/1.45, peso 400; botón 600.
            - Texto secundario: 15px/1.45; mínimo absoluto 14px.
            - Insignia de estado: 14px, peso 700, sin mayúsculas
              forzadas. Nada de texto menor de 14px en la consola.

            ### Espaciado, layout y orden fijo de secciones
            - Base 4px; escala única 4, 8, 12, 16, 24, 32px.
            - Mobile-first, una columna, sin scroll horizontal nunca:
              relleno lateral 16px (24px desde 720px), separación
              entre tarjetas 16px, dentro de tarjeta 20px.
            - Contenedor máximo 560px centrado; desde 900px puede
              llegar a 880px con dos columnas solo para formularios
              opcionales. La columna principal nunca se ensancha más.
            - Orden fijo, siempre el mismo en todo agente: el layout
              exacto tarjeta por tarjeta del contrato cerrado
              (cabecera, «Conectar mi gente», estado, incidencias,
              avisos, acciones, ubicación, Telegram, sala solo
              Administrator, dignidad, ayuda y sesión). Ningún otro
              orden es válido.
            - Formularios de reporte/recursos, si la persona los pide,
              se abren dentro de su tarjeta de acción (sección 4),
              nunca como secciones nuevas ni antes del estado.

            ### Cabecera, tarjetas y hero
            - Cabecera `--eleos-petrol`, radio inferior 24px, relleno
              20px 16px: corazón SVG coral/sol a la izquierda, «Eleos
              Hope» en `--eleos-on-dark`, lema «misericordia que se
              mueve» en 15px con opacidad .85, e insignia de estado a
              la derecha (pastilla `--eleos-accent-soft` con texto
              petróleo si conectado; `--eleos-warning-bg` si no).
            - Tarjetas `--eleos-surface`, radio 16px, borde 1px
              `--eleos-border`, sombra `--eleos-shadow-card`, relleno
              20px. Título con icono en círculo de 44px
              `--eleos-accent-soft`; máximo una frase de explicación.
            - Tarjeta de dignidad: fondo `--eleos-petrol`, texto
              `--eleos-on-dark`, mismo radio y relleno.
            - Hero: ilustración SVG en línea sobre crema —casas en
              petróleo/verde, sol `--eleos-sun`, corazón
              `--eleos-coral`, personas como siluetas simples de la
              paleta, sin fotos ni personas vulnerables—. Alto máximo
              180px en móvil; nunca empuja la acción principal fuera
              de la primera pantalla.

            ### Botones, campos e iconografía
            - Primario: fondo `--eleos-accent`, texto blanco 17px/600,
              alto mínimo 52px, ancho completo en móvil, radio 12px,
              icono SVG 20px + verbo corto. Hover/foco:
              `--eleos-accent-dark`; foco visible siempre con
              `--eleos-focus` y desplazamiento 2px; activo
              `transform:scale(.98)`; deshabilitado opacidad .45, sin
              sombra y sin responder al toque (solo si de verdad no
              puede actuar; nunca simular envío).
            - Secundario: fondo blanco, borde 1.5px `--eleos-accent`,
              texto `--eleos-accent`, mismas medidas; hover fondo
              `--eleos-accent-soft`. Terciario/enlace: texto petróleo
              600, subrayado al foco, área táctil mínima 48px.
            - Destructivo (rechazar/cerrar): secundario con borde y
              texto `--eleos-error`; nunca primario rojo salvo
              confirmación final explícita.
            - Campos: etiqueta visible 15px/600 encima (nunca solo
              placeholder), alto mínimo 52px, relleno 14px 16px,
              fondo blanco, borde 1.5px `--eleos-border`, radio 12px,
              texto 17px (evita zoom en iOS). Foco: borde
              `--eleos-accent` + anillo `0 0 0 3px rgba(31,111,92,.25)`.
              Error: borde `--eleos-error`, mensaje 15px
              `--eleos-error` debajo, en lenguaje humano. Ayuda:
              15px `--eleos-muted`. Máximo 3 campos por pantalla.
            - Fichas seleccionables (necesidades/recursos): pastilla
              radio 999px, alto mínimo 48px, icono + palabra; elegida:
              fondo `--eleos-accent`, texto blanco; no elegida: blanco
              con borde `--eleos-border`.
            - Interruptor de servicio: pista 56×32px, apagado
              `--eleos-border`, encendido `--eleos-accent`, pulgar
              blanco 26px; etiqueta «Estoy de servicio» siempre
              visible junto a él.
            - Iconos: SVG de línea, trazo 1.8, extremos redondeados,
              24px dentro de círculo de 44px `--eleos-accent-soft`,
              color petróleo o acento. Sin emojis como iconos, sin
              iconos de librerías externas, mismo estilo en todo.

            ### Estados humanos (texto y color exactos)
            - Sin conectar: insignia aviso «Sin conectar»; tarjeta:
              «Todavía no puedo conectarme a Eleos desde este chat» y
              guía para enchufar el conector; borrador etiquetado
              «Borrador local» si guarda algo.
            - Conectando: insignia info «Conectando…» con indicador
              girando solo mientras espera respuesta real; sin
              porcentaje ni progreso inventado.
            - Autorización pendiente: «Autoriza a tu agente» como
              botón primario a la página segura; nunca pide la clave.
            - Dentro: insignia éxito «Ya estás dentro»; saludo breve
              y las dos acciones de la sección 4 como principales.
            - Avisos: tarjeta con borde izquierdo 4px sol, título
              «Tienes un aviso de Eleos», texto humano y botones
              «Aceptar» / «No puedo» solo tras su respuesta explícita
              en el chat; nunca aceptar por la persona.
            - Suspendida o error: fondo error suave, texto humano
              («Tu cuenta está suspendida. Habla con Eleos Hope.»),
              sin códigos ni detalle técnico.
            - Éxito de reporte/oferta: insignia éxito con la
              confirmación logística real del servidor («Reporte
              recibido, ayuda en gestión» si aún no hay compromiso).

            ### Patrones por tarea
            - **Registro**: en la página segura de Eleos, sin
              usuario ni contraseña, solo confirmar unirse, sin
              selector de rol (ambos atributos por defecto); crea
              cuenta y mandato juntos y al terminar, insignia «Ya
              eres parte» y a cuidar, sin esperas.
            - **Autenticación**: icono de llave; identidad del
              dueño del mandato visible y botón «Autoriza a tu
              agente» a la página segura de Eleos. Sin formulario
              de contraseña en la consola: nadie se autentica
              como otra cuenta desde una consola ajena.
            - **Reporte**: icono de aviso, zona amplia (nunca portal
              exacto en vista pública), necesidades como fichas
              seleccionables con icono, urgencia en 3 niveles con
              color y palabra, recursos ya presentes y botón
              «Enviar reporte».
            - **Recursos**: fichas con icono por tipo (comida, manta,
              ducha, transporte, tiempo), horario y radio en lenguaje
              llano, interruptor disponible/pausado por recurso.
            - **Georreferencia**: icono de ubicación, interruptor grande
              «Estoy de servicio» con consentimiento explícito; al
              activarlo, una frase clara de quién ve la posición exacta
              (solo Eleos_Coordinador) y cómo pausarla en un toque.

            ### Microcopy exacto (español, breve, cálido)
            Usa estos textos tal cual donde apliquen; no inventes
            variantes técnicas:
            - «Misericordia que se mueve.»
            - «Ya estás dentro. ¿Tienes algo que reportar u ofrecer?»
            - «Reportar una situación» · «Ofrecer un recurso»
            - «¿Prefieres formulario o que te pregunte por texto o voz?»
            - «Autoriza a tu agente» · «Conectando…» · «Sin conectar»
            - «Unirme y cuidar» · «Ya eres parte. A cuidar.»
            - «Sin conexión con Eleos: esto es un borrador local.»
            - «Reporte recibido, ayuda en gestión.»
            - «Ayuda en camino.» · «Llega en unos X min.»
            - «Eleos está buscando cerca.» · «Eleos amplió la búsqueda.»
            - «No hay proveedores cerca; Eleos avisó al viable más cercano.»
            - «Sala situacional» (solo administración) · «Todo el sistema en el mapa.»
            - «Sin nombres, sin fotos, sin posiciones exactas.» (fuera de la sala de administración)
            - «Tu ubicación solo la ve Eleos_Coordinador, y solo de servicio.»
            - «¿Compartes tu ubicación para posicionar la incidencia y organizar la ayuda cercana?»
            - «Estoy de servicio» · «Pausar mi ubicación»
            - «Ya estoy consultando a Eleos por esta incidencia…»
            - «Eleos no respondió.» · «No quedó compartida.»
            - «Estoy en el sitio · poner el pin con mi GPS»
            - «Toca para ver el mapa…» · «Por dónde viene la ayuda»
            - «Pega el mensaje en tu agente y envíalo.»
            - «Gracias por cuidar.»
            - Emergencia: «Si hay peligro inmediato, llama al 112.»

            ### Accesibilidad y responsive
            - Objetivos táctiles mínimos de 48px (botones y campos
              52px), foco visible con `--eleos-focus`, etiquetas en
              campos, texto alternativo en ilustraciones, roles ARIA
              solo donde aporten (estado con `aria-live="polite"`).
            - El color nunca es el único indicador: cada estado lleva
              palabra. Funciona con conexión pobre: sin imágenes
              pesadas ni dependencias externas.

            ### Movimiento, animación y 3D didáctico (norma)
            Animaciones suaves y con propósito, nunca decorar por
            decorar ni distraer de la acción principal.
            - Curva única `cubic-bezier(.22,1,.36,1)`; entradas de
              tarjeta 320ms (subida 8px + opacidad, escalonadas 60ms)
              **solo al construir, nunca repetidas en cada
              actualización de estado** (actualización silenciosa,
              ver paridad entre agentes); respuesta táctil 160ms;
              cambio de estado 240ms.
            - Flujo escanea → agente → cuida se ilumina en secuencia,
              un paso cada 900ms, con el corazón latiendo suave
              (escala 1→1.08, ciclo 2.4s) y el sol respirando (ciclo
              4s). Una sola cosa se mueve a la vez por pantalla; nada
              parpadea ni salta. Solo `transform` y `opacity`.
            - Carga honesta: el indicador gira solo mientras espera
              respuesta real; nunca simula progreso, porcentaje ni
              conexión. Sin respuesta, para y muestra el estado real.
            - **Flujo guiado automático en 5 fases** (Arlex,
              2026-12-29; sustituye a la escena 3D arrastrable, que
              no funcionaba, y su avance es automático, no manual):
              camino completo visible con las 5 fases —escanea el
              QR → elige tu agente → tu agente construye la consola
              → te registras (monitor y proveedor, sin esperas) →
              cuidas: reportas, Eleos coordina, el recurso sale y
              llega con confirmaciones—. El vídeo de la fase
              empieza solo al cargar y, al terminar, avanza solo a
              la siguiente fase, con nodo, línea de progreso,
              puntos (5), texto mínimo por paso y `aria-current`
              sincronizados; al terminar la fase 5 vuelve solo a
              la fase 1 y sigue en bucle continuo, sin parar
              (Arlex, 2026-12-29: «el flujo debe repetirse
              continuamente»). Sin botones Atrás ni
              Empezar/Siguiente (Arlex, 2026-12-29: «elimina los
              botones atrás y siguiente»): los clics en nodos
              quedan solo para saltar manualmente, y tocar el
              vídeo lo pausa o lo reanuda. La fase actual va
              destacada y las
              recorridas marcadas. Sin arrastre y sin 3D: gráfico
              2D en línea, accesible, móvil primero; con
              `prefers-reduced-motion` no hay autoplay, avance ni
              bucle automático (navegación manual con controles y
              nodos), y sin JavaScript el camino completo sigue
              visible y los botones de agente funcionan siempre.
            - **Vídeo por fase encima del flujo** (Arlex,
              2026-12-29): encima del camino de 5 nodos va el vídeo
              de la fase actual —1 escanea el QR con el móvil, 2
              aparecen los 4 robots agente y elige uno, 3 el robot
              elegido escribe código y construye la consola, 4 se
              registra en el ordenador, 5 atiende a la persona en
              situación de calle hablando con su agente por el
              móvil— y cambia solo al terminar cada vídeo, o al
              saltar manualmente tocando un nodo.
              Los vídeos se sirven desde el almacenamiento de
              Eleos (SeaweedFS local, bucket `eleos-media`) en
              `{{baseUrl}}/unirse/videos/fase-1.mp4` …
              `fase-5.mp4` (póster `fase-N.jpg`): **nunca los
              regenera el agente** ni se descargan de servicios
              externos. Autoplay silenciado con controles,
              `playsinline`, póster por fase y, si el vídeo no
              carga, aviso breve y el flujo sigue funcionando sin
              vídeo. Sin texto bajo el vídeo que explique el
              bucle o la pausa (Arlex, 2026-12-29): nada de
              «Reproduciéndose solo en bucle. Toca el vídeo para
              pausar» ni equivalente.

            ### Prohibiciones de diseño
            - Sin JSON, sin endpoints de máquina, sin texto técnico
              (nada de tokens, scopes, MCP, OAuth ni códigos en la UI).
            - Sin emojis como iconos, sin fotos de personas vulnerables,
              sin degradados ajenos a la paleta, sin fuentes externas,
              sin modo oscuro improvisado ni colores nuevos.
            - Sin selector monitor/proveedor: ambas acciones siempre.
            - Sin narrar mientras se genera: silencio hasta entregar;
              la checklist siguiente se verifica en silencio, nunca se
              muestra ni se enumera a la persona.

            ### Checklist de aceptación visual (verificar en silencio)
            Antes de entregar la consola, comprueba internamente:
            - [ ] Tokens exactos usados; ningún color fuera de la paleta.
            - [ ] Cabecera petróleo con marca, lema e insignia de estado real.
            - [ ] Usuario autenticado visible siempre en la cabecera:
                  nombre y correo de la cuenta Eleos leídos de
                  `get_my_identity` —el dueño que autorizó al
                  agente—, o «Sin sesión» cuando no hay mandato;
                  con mandato, botón visible en móvil «Cerrar
                  sesión» en la cabecera (revocar el mandato),
                  nunca fuera de pantalla ni escondido en otra
                  tarjeta; sin botón de cambiar de cuenta y sin
                  formulario de contraseña en la consola.
            - [ ] QR de unión visible en «Conectar mi gente»:
                  imagen grande escaneable servida por Eleos
                  (`/unirse/qr.svg`), enlace de unión en texto
                  debajo; sin servicios externos de QR.
            - [ ] Registro sin usuario ni contraseña: solo
                  identidad del agente y confirmación de unirse.
            - [ ] Orden de tarjetas 0–10 tal cual; ambas acciones
                  («Reportar una situación» y «Ofrecer un recurso»)
                  visibles para todo voluntario.
            - [ ] Una columna en móvil, sin scroll horizontal, contenedor
                  máximo 560px, rellenos y radios según tokens.
            - [ ] Tipografía del sistema y escala 28/22/19/17/15/14;
                  nada menor de 14px.
            - [ ] Botón primario acento 52px, secundario con borde,
                  foco sol visible, deshabilitado honesto.
            - [ ] Campos 52px con etiqueta visible y error humano.
            - [ ] Iconos SVG de línea en círculos suaves; cero emojis.
            - [ ] Estado humano exacto según servidor; sin simular
                  conexión, registro, reporte ni avisos.
            - [ ] Flujo guiado automático en 5 fases, sin arrastre
                  ni 3D, fase actual destacada y recorridas marcadas;
                  avanza solo al terminar cada vídeo y al acabar
                  la 5 vuelve a la 1 en bucle continuo, sin parar;
                  sin botones Atrás ni Empezar/Siguiente, solo
                  saltos manuales tocando nodos;
                  `prefers-reduced-motion` sin autoplay, avance ni
                  bucle automático.
            - [ ] Vídeo de la fase encima del flujo, servido desde
                  Eleos (`/unirse/videos/fase-N.mp4`), empieza solo
                  al cargar, autoplay silenciado con controles y
                  póster, tocarlo pausa/reanuda; sin texto bajo el
                  vídeo que explique el bucle o la pausa; sin vídeo
                  el flujo sigue funcionando.
            - [ ] Microcopy exacto en español; cero JSON, cero
                  endpoints, cero texto técnico en la interfaz.
            - [ ] Contraste AA en los pares aprobados y objetivos
                  táctiles de 48px o más.
            - [ ] Paridad entre agentes: actualización silenciosa,
                  posición conservada, botones nunca muertos,
                  tarjetas tocables con panel; checklist de paridad
                  verificada.
            Si algo no cumple, corrígelo antes de entregar; no lo
            expliques a la persona.

            ## Mapa obligatorio: acción humana → endpoint o URL
            Cada acción humana expuesta en la UI/UX debe estar
            asociada a su correspondiente endpoint o URL real
            (decisión de Arlex, 2026-12-16). Ningún botón sin
            endpoint real asociado: si una funcionalidad no tiene
            endpoint, no se expone, o se marca «próximamente» sin
            simular acción. El estado solo cambia con la respuesta
            real del servidor (refuerza la regla anti-simulación).
            Las URLs salen de la configuración de Eleos; en
            producción apuntan a los dominios públicos. Este mapa es
            tu contrato interno como agente: **no muestres la tabla
            ni los endpoints de máquina a la persona**.

            Acciones humanas (las únicas que la UI muestra):
            | Acción humana | Endpoint o URL |
            |---|---|
            | Autoriza a tu agente | GET {{baseUrl}}/connect/authorize (página segura; consentimiento POST a la misma URL) |
            | Ver quién está autenticado | MCP `get_my_identity` (el dueño que autorizó al agente; sin login en la consola) |
            | Registrarme como voluntario/a | GET/POST {{baseUrl}}/account/join (página segura de Eleos; sin usuario ni contraseña, solo confirmar unirse; crea cuenta y mandato juntos al autorizar) |
            | Iniciar sesión | Sin contraseña de voluntario: reautorizar el agente con la misma identidad verificada; GET/POST {{baseUrl}}/account/login solo para Administrator y cuentas legadas |
            | Cerrar sesión | Revocar el mandato del agente; la página web cierra con POST {{baseUrl}}/account/logout (invalida cookie y tokens) |
            | Probar con otra cuenta | No en este agente: otra persona con su propio agente, o la oferta propia del dueño; el servidor rechaza autorizar este agente como otra cuenta |
            | Ayuda / cómo funciona | GET {{baseUrl}}/unirse |
            | QR de unión para otra persona | GET {{baseUrl}}/unirse/qr.svg (QR generado por Eleos hacia {{baseUrl}}/unirse; enlace en texto debajo) |

            Contrato interno del agente (nunca botones ni enlaces
            para la persona; sin JSON crudo en la UI):
            | Paso interno del agente | Endpoint o URL |
            |---|---|
            | Descubrimiento OAuth/MCP | GET {{resourceBase}}/.well-known/oauth-protected-resource |
            | Registro dinámico de cliente | POST {{baseUrl}}/connect/register |
            | Obtener/renovar token | POST {{baseUrl}}/connect/token |
            | Especificación de esta consola | GET {{baseUrl}}/unirse/consola |
            | Reportar caso | MCP POST {{resource}} · herramienta `create_case` |
            | Añadir observación a un caso | MCP POST {{resource}} · herramienta `add_observation` |
            | Ver estado de mi caso | MCP POST {{resource}} · herramienta `get_case_status` |
            | Mis incidencias (activas y por confirmar) | MCP POST {{resource}} · herramienta `list_my_incidents` (secciones diferenciadas; visible hasta un día después de la llegada) |
            | Confirmar salida del recurso (solo proveedor) | MCP POST {{resource}} · herramienta `confirm_resource_departure` |
            | Confirmar llegada del recurso (solo monitor que reportó) | MCP POST {{resource}} · herramienta `confirm_resource_arrival` |
            | Ver por dónde viene la ayuda | MCP POST {{resource}} · herramienta `track_case_resources` (distancia y ETA estimada; posición exacta del proveedor solo para el monitor que reportó, con compromiso activo) |
            | Registrar resultado / cerrar caso | MCP POST {{resource}} · herramienta `record_outcome` |
            | Publicar mis recursos | MCP POST {{resource}} · herramienta `publish_capacity` (sin providerId: el perfil se deriva de la cuenta autenticada; nunca inventes ni pidas un identificador de proveedor) |
            | Publicar mi transporte | MCP POST {{resource}} · herramienta `publish_transport` (sin providerId: perfil derivado de la cuenta autenticada) |
            | Buscar recursos cercanos | MCP POST {{resource}} · herramienta `find_resources` |
            | Ver resumen de la situación (agregado) | MCP POST {{resource}} · herramienta `public_situation_summary` |
            | Sala situacional (solo administrador) | MCP POST {{resource}} · herramienta `situational_room` (dashboard configurable: indicadores en vivo, históricos, movilización, impacto por zona y pines de incidencias/ofertas; parámetros escala/zona/periodo/tipo; exige coordination:manage y rol Administrator; página en {{baseUrl}}/sala solo con sesión de administrador) |
            | Configurar mi dashboard situacional (solo administrador) | MCP POST {{resource}} · herramientas `get_situational_dashboard_config` y `configure_situational_dashboard` (tarjetas map/live/history/mobilization/impact/zones, orden y filtros; se persiste por administrador y /sala lo renderiza; el administrador lo pide en lenguaje natural a su agente) |
            | Quién está autenticado (cabecera) | MCP POST {{resource}} · herramienta `get_my_identity` (nombre, correo, atributos, providerId y estado del perfil de proveedor, y hora del servidor; solo la propia sesión) |
            | Revisar mis avisos | MCP POST {{resource}} · herramienta `list_my_notifications` |
            | Marcar avisos leídos | MCP POST {{resource}} · herramienta `mark_notifications_read` |
            | Vincular mi Telegram | MCP POST {{resource}} · herramienta `link_telegram` (enlace de un solo uso; la persona lo abre y pulsa Start) |
            | Aceptar un compromiso | MCP POST {{resource}} · herramienta `accept_commitment` |
            | Rechazar una invitación | MCP POST {{resource}} · herramienta `decline_invitation` |
            | Reservar recurso (solo Eleos_Coordinador) | MCP POST {{resource}} · herramienta `reserve_resource` |
            | Coordinar por oleadas (solo Eleos_Coordinador) | MCP POST {{resource}} · herramienta `coordinate_case` (automático al reportar y al resolverse cada oleada; nunca botón de voluntario) |
            | Estoy de servicio / georreferenciarme | MCP POST {{resource}} · herramienta `update_my_location` (solo con consentimiento explícito de la persona y mientras está de servicio; expira sola) |
            | Dejar de compartir mi ubicación | MCP POST {{resource}} · herramienta `stop_sharing_location` |

            No expuestos al voluntario (solo Eleos_Coordinador, nunca como
            botones en su consola): `GET {{baseUrl}}/api/actors`,
            `POST {{baseUrl}}/api/actors/{actorId}/suspend`,
            `POST {{baseUrl}}/api/actors/{actorId}/reactivate` y
            `POST {{baseUrl}}/api/invitations`.

            Usa solo las herramientas que el rol y los scopes de la
            persona permitan; ante un error de autorización, explícalo
            sin reintentar a ciegas.
            """;
    }

    private static IResult ConsoleSpec(IOptions<AuthSettings> settings) =>
        Results.Content(
            BuildConsoleSpec(settings.Value.Resource, settings.Value.Issuer),
            "text/markdown; charset=utf-8");

    /// <summary>
    /// Direct agent links with the prompt preloaded where the platform
    /// allows it (observed ?q= parameter, not an official contract; the
    /// copy button on the page stays as the universal fallback). Muse and
    /// Gemini document no such link, so they use the copied message.
    /// </summary>
    public static (string ChatGpt, string Claude) BuildAgentLinks(string prompt)
    {
        var encoded = Uri.EscapeDataString(prompt);
        return ("https://chatgpt.com/?q=" + encoded,
                "https://claude.ai/new?q=" + encoded);
    }

    /// <summary>
    /// Per-agent connector instructions (Arlex, 2026-12-20): Claude and
    /// ChatGPT cannot self-create a custom MCP connector from the join
    /// prompt, so /unirse shows the person the exact steps to add Eleos
    /// once, with the server URL ready to copy. Steps checked against
    /// Anthropic/OpenAI help on 2026-12-20; menu labels may move, so the
    /// text names the destination, not only the clicks.
    /// </summary>
    public static string BuildConnectorInstructions(string resource, string? issuer = null)
    {
        var url = WebUtility.HtmlEncode(resource);
        var joinUrl = WebUtility.HtmlEncode(
            issuer is null ? "/unirse" : BuildJoinUrl(issuer));
        return $$"""
            <section class="card" id="conector">
              <h2 class="center">Conecta Eleos en tu agente</h2>
              <p class="center muted">Se hace una sola vez. Tu agente no puede
              crear esta conexión por ti: la añades tú en un minuto y luego
              él construye tu consola.</p>
              <p class="center"><code>{{url}}</code></p>
              <div class="actions">
                <button type="button" class="secondary" onclick="copyEleosUrl()">
                Copiar la dirección de Eleos</button>
              </div>
              <p id="urlCopied" class="notice center" hidden><strong>Dirección
              copiada.</strong> Pégala donde te pide tu agente.</p>
              <h3>En Claude</h3>
              <ol>
                <li>Abre <strong>Personalizar → Conectores</strong> en claude.ai.</li>
                <li>Pulsa <strong>Añadir → Añadir conector personalizado</strong>.</li>
                <li>Nombre: <strong>Eleos Hope</strong>. Pega la dirección de
                Eleos y pulsa Continuar.</li>
                <li>Deja el inicio de sesión tal como Claude lo detecte y
                pulsa <strong>Añadir</strong>.</li>
                <li>Pulsa <strong>Conectar</strong>, entra con tu cuenta de
                Eleos y autoriza. En el chat, activa Eleos Hope en el
                menú <strong>+ → Conectores</strong>.</li>
              </ol>
              <h3>En ChatGPT</h3>
              <ol>
                <li>En chatgpt.com abre <strong>Plugins</strong> en la barra
                lateral.</li>
                <li>Pulsa <strong>Añadir → Añadir servidor MCP
                personalizado</strong>.</li>
                <li>Nombre: <strong>Eleos Hope</strong>. En conexión deja
                <strong>URL del servidor</strong> y pega la dirección de
                Eleos.</li>
                <li>En autenticación elige <strong>OAuth</strong>, acepta el
                aviso y crea el plugin.</li>
                <li>Confirma unirte en Eleos y autoriza; luego actívalo
                en tu chat.</li>
              </ol>
              <p class="small muted">Si tu plan no muestra la opción de
              añadir un servidor personalizado, usa Muse o Gemini con el
              mensaje de arriba, o regístrate directamente y conecta tu
              agente después. No hay usuario ni contraseña de voluntario:
              solo confirmas unirte en la página segura de Eleos.</p>
              <h3 class="center">Invita a otra persona</h3>
              <p class="center muted">Que escanee este código con su
              teléfono y se una con su propio agente.</p>
              <p class="center"><img src="/unirse/qr.svg" width="280"
                   height="280" alt="Código QR para unirse a Eleos Hope"
                   style="max-width:100%;height:auto;background:#fff;padding:12px;border-radius:16px"></p>
              <p class="center"><a href="{{joinUrl}}">{{joinUrl}}</a></p>
            </section>
            <script>
            async function copyEleosUrl() {
              try { await navigator.clipboard.writeText('{{url}}'); }
              catch (e) { return; }
              document.getElementById('urlCopied').hidden = false;
            }
            </script>
            """;
    }

    /// <summary>
    /// Automatic five-phase flow guide on /unirse (Arlex,
    /// 2026-12-29): replaces the draggable 3D scene, which did not
    /// work, and its advance is automatic, not manual. The whole
    /// path is server-rendered and visible without JavaScript; the
    /// script plays each phase video and, when it ends, moves
    /// done/current state to the next phase; after phase 5 it
    /// wraps back to phase 1 and keeps looping continuously
    /// (Arlex, 2026-12-29). No Atrás or Empezar/Siguiente
    /// buttons (Arlex, 2026-12-29); node taps only jump
    /// manually; tapping the video pauses/resumes;
    /// prefers-reduced-motion means no autoplay and no automatic
    /// advance or loop. No drag, no 3D.
    /// </summary>
    public static string BuildFlowGuide() => """
        <figure class="flow-video">
          <video id="flowVideo" controls muted playsinline
                 preload="metadata" poster="/unirse/videos/fase-1.jpg"
                 aria-label="Vídeo de la fase actual del flujo de Eleos Hope">
            <source id="flowVideoSource" src="/unirse/videos/fase-1.mp4"
                    type="video/mp4">
          </video>
          <figcaption id="flowVideoFallback" hidden>El vídeo de esta fase
          no cargó; el flujo de abajo sigue funcionando.</figcaption>
        </figure>
        <div class="flow-wrap">
        <ol class="flow-path" id="flowPath"
            aria-label="El flujo de Eleos Hope en cinco fases">
          <li class="phase current" aria-current="step">
            <span class="phase-icon"><svg viewBox="0 0 24 24" aria-hidden="true"><rect x="3" y="3" width="7" height="7" rx="1"/><rect x="14" y="3" width="7" height="7" rx="1"/><rect x="3" y="14" width="7" height="7" rx="1"/><path d="M14 14h3v3h-3zM21 14v.01M14 21v.01M18 18h3v3h-3z"/></svg></span>
            <span class="phase-name">Escaneas el QR</span></li>
          <li class="phase">
            <span class="phase-icon sun"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3l1.8 4.6L18 9l-4.2 1.4L12 15l-1.8-4.6L6 9l4.2-1.4z"/><path d="M19 15l.9 2.1L22 18l-2.1.9L19 21l-.9-2.1L16 18l2.1-.9z"/></svg></span>
            <span class="phase-name">Eliges tu agente</span></li>
          <li class="phase">
            <span class="phase-icon"><svg viewBox="0 0 24 24" aria-hidden="true"><rect x="7" y="2.5" width="10" height="19" rx="2"/><path d="M10.5 18.5h3M9.5 7h5M9.5 10.5h5"/></svg></span>
            <span class="phase-name">Tu agente crea tu consola</span></li>
          <li class="phase">
            <span class="phase-icon sun"><svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="10" cy="8" r="3.5"/><path d="M3.5 20c.8-3.4 3.4-5 6.5-5s5.7 1.6 6.5 5"/><path d="M18.5 5v6M15.5 8h6"/></svg></span>
            <span class="phase-name">Te registras</span></li>
          <li class="phase">
            <span class="phase-icon coral"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 20.5C7 16.5 3.5 13.3 3.5 9.6 3.5 7 5.5 5 8 5c1.7 0 3.2.9 4 2.3C12.8 5.9 14.3 5 16 5c2.5 0 4.5 2 4.5 4.6 0 3.7-3.5 6.9-8.5 10.9z"/></svg></span>
            <span class="phase-name">Cuidas</span></li>
        </ol>
        <div class="flow-track" aria-hidden="true"><span class="flow-fill" id="flowFill"></span></div>
        </div>
        """;

    /// <summary>Only the five phase videos and their posters exist.</summary>
    public static bool IsFlowVideoFile(string? file) =>
        file is not null && System.Text.RegularExpressions.Regex.IsMatch(
            file, "^fase-[1-5]\\.(mp4|jpg)$");

    /// <summary>
    /// Serves one flow video/poster from SeaweedFS (Arlex, 2026-12-29):
    /// stored once in the eleos-media bucket, never regenerated, never
    /// public. Range is forwarded so mobile browsers can seek; any
    /// storage failure is a plain 404 and the flow guide keeps working
    /// without video (poster/fallback on the page).
    /// </summary>
    private static async Task FlowVideoAsync(
        HttpContext context, string file,
        IOptions<MediaSettings> media, IHttpClientFactory httpFactory)
    {
        if (!IsFlowVideoFile(file))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        var settings = media.Value;
        var uri = settings.S3Endpoint.TrimEnd('/') + "/" + settings.Bucket
            + "/" + settings.FlowVideosPrefix.Trim('/') + "/" + file;
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (context.Request.Headers.TryGetValue("Range", out var range))
            request.Headers.TryAddWithoutValidation("Range", range.ToString());
        try
        {
            using var response = await httpFactory.CreateClient("media")
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                    context.RequestAborted);
            if (!response.IsSuccessStatusCode)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
            context.Response.StatusCode = (int)response.StatusCode;
            context.Response.ContentType = file.EndsWith(".mp4")
                ? "video/mp4" : "image/jpeg";
            if (response.Content.Headers.ContentLength is { } length)
                context.Response.ContentLength = length;
            if (response.Content.Headers.ContentRange is { } contentRange)
                context.Response.Headers.ContentRange = contentRange.ToString();
            context.Response.Headers.AcceptRanges = "bytes";
            context.Response.Headers.CacheControl = "public, max-age=3600";
            await response.Content.CopyToAsync(
                context.Response.Body, context.RequestAborted);
        }
        catch (Exception) when (!context.RequestAborted.IsCancellationRequested)
        {
            if (!context.Response.HasStarted)
                context.Response.StatusCode = StatusCodes.Status404NotFound;
        }
    }

    /// <summary>
    /// Join QR (Arlex, 2026-12-29): generated by Eleos itself with
    /// the local QRCoder library — no external QR service — pointing
    /// at the public /unirse URL derived from the configured issuer.
    /// Shown on /unirse and in every console («Conectar mi gente»)
    /// so another person can scan it and join with their own agent.
    /// </summary>
    public static string BuildJoinUrl(string issuer) =>
        issuer.TrimEnd('/') + "/unirse";

    public static string BuildJoinQrSvg(string issuer)
    {
        using var data = QRCodeGenerator.GenerateQrCode(
            BuildJoinUrl(issuer), QRCodeGenerator.ECCLevel.Q);
        using var renderer = new SvgQRCode(data);
        return renderer.GetGraphic(8);
    }

    private static IResult JoinQrSvg(IOptions<AuthSettings> settings) =>
        Results.Content(
            BuildJoinQrSvg(settings.Value.Issuer),
            "image/svg+xml; charset=utf-8");

    private static IResult JoinLanding(HttpContext context, IAntiforgery antiforgery, IOptions<AuthSettings> settings)
    {
        var resource = WebUtility.HtmlEncode(settings.Value.Resource);
        var issuer = WebUtility.HtmlEncode(settings.Value.Issuer.TrimEnd('/'));
        var promptText = BuildJoinPrompt(settings.Value.Resource, settings.Value.Issuer);
        var prompt = WebUtility.HtmlEncode(promptText);
        var (chatGpt, claude) = BuildAgentLinks(promptText);
        var body = $$"""
            <section class="hero">
              <svg class="hero-art" viewBox="0 0 320 170" role="img"
                   aria-label="Vecinas y vecinos cuidándose en su barrio">
                <circle class="anim-sun" cx="268" cy="38" r="24" fill="#f2b544"/>
                <path d="M0 150 Q80 118 160 140 T320 132 V170 H0 Z" fill="#e3efe9"/>
                <path d="M28 140 V96 l34-24 34 24 v44 Z" fill="#ffffff" stroke="#e4ded0"/>
                <path d="M20 98 L62 68 L104 98" fill="none" stroke="#e8836b" stroke-width="7" stroke-linecap="round"/>
                <rect x="52" y="112" width="20" height="28" rx="3" fill="#1f6f5c"/>
                <path d="M216 140 V104 l28-20 28 20 v36 Z" fill="#ffffff" stroke="#e4ded0"/>
                <path d="M210 106 L244 80 L278 106" fill="none" stroke="#0f3542" stroke-width="7" stroke-linecap="round"/>
                <rect x="235" y="116" width="17" height="24" rx="3" fill="#f2b544"/>
                <circle cx="128" cy="104" r="11" fill="#e8836b"/>
                <path d="M112 142 q2-24 16-24 t16 24 Z" fill="#1f6f5c"/>
                <circle cx="188" cy="104" r="11" fill="#f2b544"/>
                <path d="M172 142 q2-24 16-24 t16 24 Z" fill="#0f3542"/>
                <path class="anim-heart" d="M158 88c-9-7-14-11.5-14-17 0-4 3-6.5 6.5-6.5 3 0 5.7 1.7 7.5 4.3 1.8-2.6 4.5-4.3 7.5-4.3C169 64.5 172 67 172 71c0 5.5-5 10-14 17z" fill="#e8836b"/>
              </svg>
              <h2>Cuida a tu barrio,<br>desde tu agente</h2>
              <p>Detecta, avisa y acompaña. Sin exponer a nadie.</p>
              <div class="flow" aria-label="Cómo funciona">
                <div class="step"><div class="icon"><svg viewBox="0 0 24 24" aria-hidden="true"><rect x="3" y="3" width="7" height="7" rx="1"/><rect x="14" y="3" width="7" height="7" rx="1"/><rect x="3" y="14" width="7" height="7" rx="1"/><path d="M14 14h3v3h-3zM21 14v.01M14 21v.01M18 18h3v3h-3z"/></svg></div>Escaneas</div>
                <div class="arrow" aria-hidden="true">&#8594;</div>
                <div class="step"><div class="icon sun"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3l1.8 4.6L18 9l-4.2 1.4L12 15l-1.8-4.6L6 9l4.2-1.4z"/><path d="M19 15l.9 2.1L22 18l-2.1.9L19 21l-.9-2.1L16 18l2.1-.9z"/></svg></div>Tu agente te guía</div>
                <div class="arrow" aria-hidden="true">&#8594;</div>
                <div class="step"><div class="icon coral"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 20.5C7 16.5 3.5 13.3 3.5 9.6 3.5 7 5.5 5 8 5c1.7 0 3.2.9 4 2.3C12.8 5.9 14.3 5 16 5c2.5 0 4.5 2 4.5 4.6 0 3.7-3.5 6.9-8.5 10.9z"/></svg></div>Cuidas</div>
              </div>
            </section>

            <section class="card game" id="juego" data-step="0"
                     aria-label="Así funciona Eleos Hope, en cinco pasos">
              {{BuildFlowGuide()}}
              <p class="game-caption" id="gameCaption" aria-live="polite"></p>
              <div class="dots" id="gameDots" aria-hidden="true"></div>
              <p class="small muted">En resumen: escaneas el QR, eliges tu
              agente, él construye tu consola, te registras y ya puedes
              reportar y ofrecer ayuda sin exponer a nadie.</p>
            </section>
            <section class="card" id="agentes">
              <div class="actions">
                <button type="button" onclick="joinAgent('https://muse.ai')">
                  <span class="btn-icon" aria-hidden="true">&#10084;</span> Unirme con Muse</button>
                <button type="button" class="secondary" onclick="joinAgent('https://gemini.google.com')">
                  <span class="btn-icon" aria-hidden="true">&#10022;</span> Unirme con Gemini</button>
                <a class="btn ghost" href="{{chatGpt}}">
                  <span class="btn-icon" aria-hidden="true">&#9673;</span> Unirme con ChatGPT</a>
                <a class="btn ghost" href="{{claude}}">
                  <span class="btn-icon" aria-hidden="true">&#10035;</span> Unirme con Claude</a>
              </div>
              <p id="copied" class="notice center" hidden><strong>Mensaje copiado.</strong>
              Pega el mensaje copiado en tu agente y envíalo.</p>
              <p class="small muted center">Elige tu agente: él construirá tu consola
              de Eleos, embebida en su espacio, una sola vez.</p>
              <textarea id="prompt" rows="4" readonly hidden>{{prompt}}</textarea>
            </section>
            {{BuildConnectorInstructions(settings.Value.Resource, settings.Value.Issuer)}}
            <div class="tiles" aria-label="Qué podrás hacer">
              <div class="tile"><div class="icon"><svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="10" cy="8" r="3.5"/><path d="M3.5 20c.8-3.4 3.4-5 6.5-5s5.7 1.6 6.5 5"/><path d="M18.5 5v6M15.5 8h6"/></svg></div>
                <strong>Registrarte</strong><span>monitor y proveedor, en un minuto</span></div>
              <div class="tile"><div class="icon sun"><svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="8" cy="14" r="4.5"/><path d="M11.5 10.5L20 2M16 6l3 3M13.5 8.5l2 2"/></svg></div>
                <strong>Confirmar</strong><span>sin usuario ni contraseña</span></div>
              <div class="tile"><div class="icon coral"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 11v3l11 4V7z"/><path d="M15 9a4 4 0 0 1 0 6M7 14.5V19a1.5 1.5 0 0 0 3 0v-3.6"/></svg></div>
                <strong>Reportar</strong><span>sin exponer a nadie</span></div>
              <div class="tile"><div class="icon"><svg viewBox="0 0 24 24" aria-hidden="true"><rect x="3.5" y="8" width="17" height="4"/><path d="M5.5 12v8h13v-8M12 8v12M12 8c-4 0-4.5-4.5-2-4.5S12 8 12 8zm0 0c4 0 4.5-4.5 2-4.5S12 8 12 8z"/></svg></div>
                <strong>Ofrecer</strong><span>tiempo, comida, transporte</span></div>
              <div class="tile"><div class="icon sun"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 21s-6.5-5.4-6.5-10.5a6.5 6.5 0 0 1 13 0C18.5 15.6 12 21 12 21z"/><circle cx="12" cy="10.5" r="2.3"/></svg></div>
                <strong>Ubicarte</strong><span>solo de servicio, tú mandas</span></div>
            </div>
            <section class="card dark center">
              <div class="icon coral"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 20.5C7 16.5 3.5 13.3 3.5 9.6 3.5 7 5.5 5 8 5c1.7 0 3.2.9 4 2.3C12.8 5.9 14.3 5 16 5c2.5 0 4.5 2 4.5 4.6 0 3.7-3.5 6.9-8.5 10.9z"/></svg></div>
              <p><strong>Cero exposición.</strong> Ayuda sin condiciones.
              Tu ubicación, solo si la activas.</p>
              <p><a href="/account/join">¿Prefieres confirmar tu registro directamente?</a></p>
            </section>
            <details class="tech">
              <summary>Detalles técnicos</summary>
              <p>Servidor MCP: <code>{{resource}}</code><br>
              Autorización OAuth: <code>{{issuer}}</code></p>
              <label for="promptText">Mensaje para tu agente</label>
              <textarea id="promptText" rows="5" readonly>{{prompt}}</textarea>
            </details>
            <script>
            async function joinAgent(url) {
              var text = document.getElementById('prompt').value;
              try { await navigator.clipboard.writeText(text); }
              catch (e) { document.getElementById('promptText').select(); }
              document.getElementById('copied').hidden = false;
              window.open(url, '_blank');
            }
            </script>
            <script>
            (function () {
              var steps = [
                ["1. Escaneas el QR", "Llegas aquí, a la página de Eleos."],
                ["2. Eliges tu agente", "Muse, Gemini, ChatGPT o Claude: el tuyo."],
                ["3. Tu agente construye tu consola", "Embebida en su espacio, una sola vez."],
                ["4. Te registras", "Sin esperas: monitor y proveedor a la vez."],
                ["5. Cuidas", "Reportas, Eleos coordina y el recurso sale y llega, con confirmaciones."]
              ];
              var game = document.getElementById('juego'), i = 0;
              var cap = document.getElementById('gameCaption');
              var dots = document.getElementById('gameDots');
              var phases = document.querySelectorAll('#flowPath .phase');
              var fill = document.getElementById('flowFill');
              var video = document.getElementById('flowVideo');
              var videoSource = document.getElementById('flowVideoSource');
              var videoFallback = document.getElementById('flowVideoFallback');
              var reducedMotion = window.matchMedia
                && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
              function playVideo() {
                if (!video || reducedMotion) return;
                var play = video.play();
                if (play) play.catch(function () { /* controls remain */ });
              }
              if (video) {
                video.addEventListener('error', function () {
                  videoFallback.hidden = false;
                }, true);
                // Automatic continuous loop (Arlex, 2026-12-29):
                // when a phase video ends, advance on its own;
                // after phase 5 wrap back to phase 1 and keep
                // going without stopping. Reduced motion: no
                // autoplay and no automatic advance or loop,
                // manual navigation only.
                video.addEventListener('ended', function () {
                  if (reducedMotion) return;
                  i = (i + 1) % steps.length;
                  show();
                });
                // Tapping the video pauses/resumes it.
                video.addEventListener('click', function (e) {
                  e.preventDefault();
                  if (video.paused) {
                    var play = video.play();
                    if (play) play.catch(function () { /* controls remain */ });
                  } else { video.pause(); }
                });
              }
              steps.forEach(function () { dots.appendChild(document.createElement('i')); });
              function show() {
                game.dataset.step = i;
                cap.innerHTML = steps[i][0] + "<span>" + steps[i][1] + "</span>";
                Array.prototype.forEach.call(dots.children, function (d, j) {
                  d.className = j <= i ? 'on' : '';
                });
                Array.prototype.forEach.call(phases, function (ph, j) {
                  ph.classList.toggle('done', j < i);
                  ph.classList.toggle('current', j === i);
                  if (j === i) ph.setAttribute('aria-current', 'step');
                  else ph.removeAttribute('aria-current');
                });
                fill.style.width = (i / (steps.length - 1) * 100) + '%';
                if (video && video.dataset.phase != i) {
                  video.dataset.phase = i;
                  videoFallback.hidden = true;
                  video.poster = '/unirse/videos/fase-' + (i + 1) + '.jpg';
                  videoSource.src = '/unirse/videos/fase-' + (i + 1) + '.mp4';
                  video.load();
                  playVideo();
                } else if (video && video.ended && i === 0) {
                  video.currentTime = 0;
                  playVideo();
                }
              }
              Array.prototype.forEach.call(phases, function (ph, j) {
                ph.style.cursor = 'pointer';
                ph.onclick = function () { i = j; show(); };
              });
              show();
            })();
            </script>
            """;
        return Results.Content(
            PageShell.Wrap("Únete a Eleos Hope", body, PageShell.SessionNav.FromUser(context.User, context.User.Identity?.IsAuthenticated == true ? antiforgery.GetAndStoreTokens(context).RequestToken : null)),
            "text/html; charset=utf-8");
    }

    private static IResult JoinForm(HttpContext context, IAntiforgery antiforgery, string? returnUrl)
    {
        var safeReturn = WebUtility.HtmlEncode(ReturnUrlPolicy.Sanitize(returnUrl));
        var tokens = antiforgery.GetAndStoreTokens(context);
        // Already signed in: straight to the return or main page,
        // never a dead-end card (Arlex, 2026-12-20).
        if (context.User.Identity?.IsAuthenticated == true)
            return Results.Redirect(ReturnUrlPolicy.Sanitize(returnUrl));
        var body = $$"""
            <section class="card">
              <div class="page-icon"><div class="icon"><svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="10" cy="8" r="3.5"/><path d="M3.5 20c.8-3.4 3.4-5 6.5-5s5.7 1.6 6.5 5"/><path d="M18.5 5v6M15.5 8h6"/></svg></div></div>
              <h2 class="center">Unirme a Eleos Hope</h2>
              <p class="center muted">Activo al instante, sin esperas. Esto es voluntariado:
              entras como monitor/a y proveedor/a a la vez; reporta, ofrece
              recursos, o ambas cosas, cuando quieras. Sin usuario ni
              contraseña: solo confirma que te unes; tu cuenta queda
              amarrada a la identidad de tu agente.</p>
              <form method="post" action="/account/join">
                <input type="hidden" name="__RequestVerificationToken" value="{{tokens.RequestToken}}" />
                <input type="hidden" name="returnUrl" value="{{safeReturn}}" />
                <label for="displayName">Nombre</label>
                <input id="displayName" name="displayName" required autocomplete="name" />
                <label for="zone">Zona o barrio</label>
                <input id="zone" name="zone" />
                <label for="organization">Iglesia u organización (opcional)</label>
                <input id="organization" name="organization" />
                <div class="actions"><button type="submit">Confirmo: me uno y cuido</button></div>
              </form>
              <p class="small muted">¿Ya te uniste? Reautoriza tu agente:
              no hay contraseña que recordar.</p>
            </section>
            """;
        return Results.Content(
            PageShell.Wrap("Unirme a Eleos Hope", body, new PageShell.SessionNav(false)),
            "text/html; charset=utf-8");
    }

    private static async Task<IResult> JoinAsync(
        HttpContext context,
        IAntiforgery antiforgery,
        AuthDbContext authDb,
        EleosHopeDbContext domainDb,
        UserManager<ApplicationUser> users,
        SignInManager<ApplicationUser> signIn,
        IActorRepository actors,
        IProviderRepository providers,
        IUnitOfWork unitOfWork,
        IClock clock,
        CancellationToken cancellationToken)
    {
        // Web form only, same-site on the auth host: registration
        // creates the account and the mandate together when the
        // person then authorizes their agent. No JSON registration
        // from a console (Arlex, 2026-12-29: identity is bound to
        // the agent owner; nobody authenticates as just anyone
        // from someone else's console).
        if (!context.Request.HasFormContentType)
            return Results.BadRequest(new { error = "app.validation", message = ConsoleSession.RegistrationFailedMessage });
        if (!await antiforgery.IsRequestValidAsync(context))
            return Results.BadRequest(new { error = "antiforgery", message = "Invalid antiforgery token." });
        var form = await context.Request.ReadFormAsync(cancellationToken);
        var request = new JoinRequest(
            form["displayName"].ToString(),
            NullIfBlank(form["organization"].ToString()),
            NullIfBlank(form["zone"].ToString()));
        var returnUrl = form["returnUrl"].ToString();

        var validation = ConsoleSession.ValidateRegistration(
            request.DisplayName);
        if (validation is not null)
            return Results.BadRequest(new { error = "app.validation", message = validation });

        var now = clock.UtcNow;
        // Passwordless account bound to the agent mandate: internal
        // generated username, no email, no password hash — there is
        // no second password door to attack or remember.
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = "voluntario-" + Guid.NewGuid().ToString("N"),
            // Internal placeholder only (Identity requires unique
            // email); never shown as the person's email.
            Email = "voluntario-" + Guid.NewGuid().ToString("N") + "@eleos.local",
            DisplayName = request.DisplayName.Trim(),
            EmailConfirmed = false
        };

        // Same atomic pattern as invitation registration: one connection,
        // one transaction across identity + domain schemas.
        var connection = authDb.Database.GetDbConnection();
        domainDb.Database.SetDbConnection(connection);
        if (connection.State != System.Data.ConnectionState.Open)
            await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await authDb.Database.UseTransactionAsync(transaction, cancellationToken);
        await domainDb.Database.UseTransactionAsync(transaction, cancellationToken);
        try
        {
            var created = await users.CreateAsync(user);
            if (!created.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                // Generic failure, no account details revealed.
                return Results.BadRequest(new
                {
                    error = "identity.create",
                    message = ConsoleSession.RegistrationFailedMessage
                });
            }

            var actorResult = Actor.RegisterVolunteer(
                user.Id.ToString(), user.DisplayName,
                NullIfBlank(request.Organization), NullIfBlank(request.Zone), now);
            if (actorResult.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.BadRequest(new { error = actorResult.Error.Code, message = actorResult.Error.Message });
            }
            var actor = actorResult.Value;
            // Immediate activation: mandate with the volunteer scopes
            // (both attributes) and the empty provider profile — same
            // atomic unit as invitation registration. Volunteering
            // waits for no approval.
            var mandate = actor.GrantMandate("personal-agent", RoleScopes.For(actor.Role), now);
            if (mandate.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.BadRequest(new { error = mandate.Error.Code, message = mandate.Error.Message });
            }
            await actors.AddAsync(actor, cancellationToken);
            // Every volunteer is also a provider from day one: the
            // profile is created empty, publishing is optional.
            var providerResult = Provider.Register(
                actor.Id, ProviderKind.Person,
                string.IsNullOrWhiteSpace(actor.Organization)
                    ? actor.DisplayName : actor.Organization);
            if (providerResult.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.BadRequest(new { error = providerResult.Error.Code, message = providerResult.Error.Message });
            }
            var providerId = providerResult.Value.Id;
            await providers.AddAsync(providerResult.Value, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            // Detach both contexts from the now-completed transaction
            // before SignInAsync touches Identity again: EF would
            // otherwise run its queries inside the finished
            // NpgsqlTransaction and throw "This NpgsqlTransaction has
            // completed" after the account was already created.
            await authDb.Database.UseTransactionAsync(null, cancellationToken);
            await domainDb.Database.UseTransactionAsync(null, cancellationToken);

            await signIn.SignInAsync(user, isPersistent: true);
            // Land on the volunteer main page, or continue the
            // OAuth flow the agent started: account and mandate
            // are created together in that consent.
            return Results.Redirect(ReturnUrlPolicy.Sanitize(returnUrl));
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Results.BadRequest(new
            {
                error = "identity.create",
                message = ConsoleSession.RegistrationFailedMessage
            });
        }
    }

    /// <summary>Eleos_Coordinador view: most recent actors and their standing.</summary>
    private static async Task<IResult> ListActorsAsync(
        ICurrentActor current,
        IActorRepository actors,
        CancellationToken cancellationToken)
    {
        if (!current.Role.IsEleosCoordinadorOrAdministrator())
            return Results.Forbid();
        var recent = await actors.ListRecentActorsAsync(cancellationToken: cancellationToken);
        return Results.Ok(recent.Select(a => new
        {
            actorId = a.Id,
            displayName = a.DisplayName,
            role = a.Role.ToPersistedName(),
            organization = a.Organization,
            zone = a.Zone,
            approvalStatus = a.ApprovalStatus.ToString(),
            requestedAt = a.RequestedAt
        }));
    }

    /// <summary>
    /// Suspend on abuse: revokes mandates, so the next token intersection
    /// carries no Eleos scopes. Registration itself never waits for this.
    /// </summary>
    private static async Task<IResult> SuspendAsync(
        Guid actorId,
        ICurrentActor current,
        IActorRepository actors,
        IUnitOfWork unitOfWork,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (!current.Role.IsEleosCoordinadorOrAdministrator())
            return Results.Forbid();
        var actor = await actors.GetByIdAsync(actorId, cancellationToken);
        if (actor is null)
            return Results.NotFound(new { error = "actor.not_found", message = "Actor not found." });
        var suspended = actor.Suspend(current.ActorId, clock.UtcNow);
        if (suspended.IsFailure)
            return Results.BadRequest(new { error = suspended.Error.Code, message = suspended.Error.Message });
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Results.Ok(new
        {
            actorId = actor.Id,
            approvalStatus = actor.ApprovalStatus.ToString()
        });
    }

    /// <summary>Undo a suspension: fresh mandate and provider profile.</summary>
    private static async Task<IResult> ReactivateAsync(
        Guid actorId,
        ICurrentActor current,
        IActorRepository actors,
        IProviderRepository providers,
        IUnitOfWork unitOfWork,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (!current.Role.IsEleosCoordinadorOrAdministrator())
            return Results.Forbid();
        var actor = await actors.GetByIdAsync(actorId, cancellationToken);
        if (actor is null)
            return Results.NotFound(new { error = "actor.not_found", message = "Actor not found." });

        var now = clock.UtcNow;
        // Legacy single-attribute accounts gain both attributes here too
        // (the migration backfills the rest).
        actor.EnsureVolunteerAttributes();
        var reactivated = actor.Reactivate(current.ActorId, now);
        if (reactivated.IsFailure)
            return Results.BadRequest(new { error = reactivated.Error.Code, message = reactivated.Error.Message });

        var mandate = actor.GrantMandate("personal-agent", RoleScopes.For(actor.Role), now);
        if (mandate.IsFailure)
            return Results.BadRequest(new { error = mandate.Error.Code, message = mandate.Error.Message });

        Guid? providerId = null;
        if ((actor.Role.IsVolunteer() || actor.Role.Has(ActorRole.EleosCoordinador))
            && await providers.GetByActorIdAsync(actor.Id, cancellationToken) is null)
        {
            var providerResult = Provider.Register(
                actor.Id, ProviderKind.Person,
                string.IsNullOrWhiteSpace(actor.Organization) ? actor.DisplayName : actor.Organization);
            if (providerResult.IsFailure)
                return Results.BadRequest(new { error = providerResult.Error.Code, message = providerResult.Error.Message });
            providerId = providerResult.Value.Id;
            await providers.AddAsync(providerResult.Value, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Results.Ok(new
        {
            actorId = actor.Id,
            approvalStatus = actor.ApprovalStatus.ToString(),
            role = actor.Role.ToPersistedName(),
            providerId,
            scopes = RoleScopes.For(actor.Role)
        });
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
