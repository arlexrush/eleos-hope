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
    public const string ConsoleSpecVersion = "4.13";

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
            "Eres mi agente. Mi consola la sirve Eleos en " + baseUrl +
            "/consola: preséntamela dentro de tu entorno, embebida " +
            "si puedes mostrar una URL o como enlace «Mi consola»; " +
            "no construyas interfaz ni una copia. Lee " + baseUrl +
            "/unirse/consola y síguela literal: si algo no está en " +
            "la especificación, no lo inventes, pregúntame. Tu " +
            "primer mensaje es mi estado, mi consola y tu pregunta " +
            "de reporte o recurso. Conéctame al MCP en " + resource +
            " (OAuth) y regístrame (activo al instante, sin esperar " +
            "aprobación; monitor y proveedor): solo te autenticas " +
            "como tu dueño, sin usuario ni contraseña. El MCP es " +
            "para ti, mi agente, no para mí. Tú quedas para el " +
            "chat: pregúntame por chat o voz qué reportar u " +
            "ofrecer, envíalo y dame la confirmación logística. " +
            "Asegura por chat, sin interfaz, mi correo vigilado " +
            "solo para avisos de Eleos, o Telegram sin correo " +
            "vigilado; revisa mis avisos y avísame sin que pregunte. " +
            "Nunca me muestres endpoints de máquina ni JSON crudo: " +
            "solo estados humanos. REGLA DURA: nunca marques " +
            "conexión, registro ni reporte completados sin " +
            "respuesta real de Eleos; si no responde, dilo, " +
            "borrador local y no inventes client_id, tokens ni " +
            "avisos. " + baseUrl + "/unirse";
    }

    /// <summary>
    /// Canonical, versioned specification of the console Eleos
    /// serves itself and of what the personal agent does around it. Served as markdown so any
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
            # Consola Eleos Hope — app mínima (v{{ConsoleSpecVersion}})

            Decisión de Arlex (2026-12-31): «la consola deja mucho de
            desear, se actualiza repetidamente e interrumpe la
            experiencia de usuario… necesito que parezca una app, la
            autenticacion no se puede estar actualizando tan
            repetidamente, en el encabezado solo dejaria logo y
            usuario autenticado, algo como uber eats, que cuando
            aparezca el reporte aparezca el flujo y como va
            avanzando… una vez confirmada la salida del recurso
            aparezca el mapa con la ruta del origen al destino, tanto
            monitor como proveedor deben saber los detalles de
            direccion y que recursos van en camino. Por ahora no debe
            tener mas nada.» Corrección de Arlex (2026-12-31 01:47):
            «Pues que al mapa aparezca luego de emitido un reporte».
            El mapa nace con el reporte; la ruta sigue naciendo al
            confirmar la salida.

            La v2.0 sustituyó el layout de tarjetas 0–10 de v1.x.
            La v2.1 añade el canal de avisos proactivos que el
            agente asegura por chat durante el alta —correo
            conectado y vigilado, o Telegram obligatorio sin él—,
            sin interfaz nueva en consola ni página.
            La v3.0 cambia quién sirve la interfaz. Decisión de
            Arlex (2026-12-31): «este tipo de consola por
            especificaciones no funciona». La consola la sirve
            Eleos desde su propio servidor, en {{baseUrl}}/consola,
            una sola e idéntica para todos, junto a la página
            {{baseUrl}}/unirse. El agente ya no construye interfaz:
            ni artefacto, ni HTML, ni tarjetas, ni consola propia.
            Presenta la consola de Eleos dentro de su entorno
            —embebida si su plataforma permite mostrar una URL, o
            como enlace claro «Mi consola» a {{baseUrl}}/consola—
            y queda para el chat: reportar, ofrecer, avisar por
            correo vigilado o Telegram y confirmar. Si su entorno
            no puede embeberla, lo dice y da el enlace; nunca
            reconstruye una copia ni simula la consola en el chat.
            La consola servida es una app mínima: encabezado fijo,
            la vista de flujo y navegación inferior con cuatro
            páginas —Consola, Recursos, Reportes y Página—.
            La v3.1 (Arlex, 2026-12-31 03:04 y 03:06) añade
            Recursos, catálogo paginado de recursos disponibles
            tipo ecommerce con imágenes y ficha del proveedor, y
            Reportes, reportes emitidos ordenados también por
            distancia. La v3.2 (Arlex, 2026-12-31 03:31: «hay
            que implementarlo, porque el flujo lo requiere»)
            hace el mapa real: teselas de OpenStreetMap y ruta
            real según el vehículo, con degradación honesta si
            el servicio de rutas no responde. La v3.3 (Arlex,
            2026-12-31 03:34) aprueba la solución completa: la
            sesión sobrevive al embebido con un pase temporal de
            un solo uso ligado al mandato del dueño, que la
            consola canjea dentro del marco; si la plataforma no
            permite embeber, enlace arriba del todo.
            La v3.4 (Arlex, 2026-12-31 20:29, slice 1 de la
            ontología universal de incidencias) clasifica cada
            incidencia por capa —individuo, familia, emergencia
            y sanitaria, catástrofe— y tipo de evento, con
            variables tipadas por tipo y el idioma donde nace la
            incidencia; la consola muestra capa y tipo con las
            etiquetas del servidor y el agente clasifica al
            reportar con `create_case`, sin diagnóstico nunca:
            del malestar emocional se captura la señal y el
            riesgo, no una evaluación.
            La v3.5 (Arlex, 2027-01-01, slice 2 de la
            ontología) hace el reporte guiado por el agente:
            antes de preguntar, el agente pide el catálogo con
            `get_incident_catalog`, clasifica lo que cuenta el
            monitor en un solo tipo de evento y pregunta solo
            las variables de ese tipo —las requeridas siempre,
            las opcionales solo si ayudan a atender— sin leer
            el catálogo en voz alta ni inventar valores que la
            persona no dio. La consola muestra tipo, capa y
            variables capturadas con las etiquetas del
            servidor; las variables solo las ven el monitor que
            reportó y el proveedor que aceptó, nunca un
            proveedor apenas propuesto ni la página de
            Reportes.
            La v3.6 (Arlex, 2027-01-01, slice 3 de la
            ontología) completa la capa familia: la familia
            puede autorreportarse por un miembro y, si varios
            miembros reportan el mismo evento del hogar con
            necesidades distintas, el servidor busca relaciones
            y unifica todas las necesidades en un solo reporte,
            sin duplicar ni perder ninguna y sin fusionar
            hogares distintos; si la relación es dudosa, no
            fusiona y marca el reporte como posible duplicado.
            Cada decisión queda en la auditoría de
            unificación. El agente dice a su persona lo que la
            respuesta confirma —«unified» si su reporte se
            unió al del hogar—, nunca lo supone.
            La v3.7 (Arlex, 2027-01-01, slice 4 de la
            ontología) completa la capa emergencia y
            sanitaria, con los servicios sociales de cada
            localidad: los actores oficiales son miembros de
            la red por territorio y competencia geográfica,
            con perfil institucional verificado —declararlo
            no basta— y la coordinación es por capas: la
            incidencia de emergencia se reporta a actores de
            su capa y su zona, no a todo el que esté cerca.
            Con riesgo inmediato, la derivación oficial del
            territorio va primero, sin retrasarla por
            preguntas ni oleadas; Eleos acompaña y nunca
            sustituye a los servicios oficiales ni reparte
            números de teléfono como coordinación.
            La v3.8 (Arlex, 2027-01-01, slice 5 de la
            ontología) completa la capa catástrofe: alerta y
            prevención, impacto en curso, post-impacto,
            reunificación solo por derivación —Eleos nunca
            publica listas de personas—, reconstrucción y
            guerras y conflictos sin posiciones de actores
            armados. La coordinación es por capas con
            actores institucionales verificados por
            territorio. Las alertas externas de predicción
            —sismológicas, climatológicas, protección
            civil— entran como datos con fuente y territorio
            con `register_external_alert` y se consultan
            con `list_external_alerts`; Eleos nunca inventa,
            repuntúa ni extiende una alerta, y sin fuente
            conectada la importación no simula nada.
            La v3.9 (Arlex, 2027-01-01, revisión Copilot
            PR #62-#68) endurece lo anterior: la unificación
            familiar exige asociación verificada —la cercanía
            nunca fusiona ni concede acceso a datos de otro
            hogar—, la competencia territorial oficial es
            contención direccional estricta —la geografía
            ausente nunca prueba cobertura—, y las capas que
            atienden no confirman recepción oficial: solo un
            compromiso real la confirma, y solo donde exista
            un actor institucional verificado de ese
            territorio en la red.
            La v4.0 (Arlex, 2027-01-01, vínculo
            monitor-familia): al reportar un evento de
            familia el agente pregunta siempre el vínculo
            del monitor con la familia —miembro del hogar,
            familiar, vecino o monitor externo— y lo pasa
            en `familyLink`; sin vínculo, Eleos rechaza el
            reporte familiar. Declararse miembro no
            verifica a nadie: unifica con acceso solo el
            reportero ya vinculado al reporte del hogar.
            Si miembros de la familia ya reportaron el
            mismo evento, Eleos suma los requerimientos
            del monitor externo directo al reporte de la
            familia, sin duplicar la incidencia, le
            informa de que su reporte se sumó y solo le
            informará del resultado de su reporte con
            `get_my_family_contribution_result`: sin
            detalles ni información de la familia, sin
            punto exacto y sin variables del hogar.
            La v4.1 (Arlex, 2027-01-01, correcciones
            Copilot PR #70) cierra cuatro huecos: un
            destino que omite un nivel de competencia
            territorial no está probado dentro de ella;
            un reporte familiar sin `layer` sigue la
            misma unificación segura serializada; la
            importación de alertas no suelta su cierre
            hasta persistir; y la unificación conserva
            cantidades y notas, verificado en tests.
            La v4.2 (Arlex, 2027-01-01, correcciones
            Copilot PR #73) separa búsqueda de permiso:
            listar alertas externas es una búsqueda
            parcial —buscar solo por región encuentra la
            alerta que también nombra su localidad—,
            mientras registrarla sigue exigiendo la
            competencia territorial estricta; y en la
            importación, una alerta rechazada no tapa a
            la válida posterior con la misma fuente y
            referencia.
            La v4.3 (Arlex, 2027-01-01, corrección
            Copilot PR #75) aclara el contrato de
            `list_external_alerts`: es búsqueda parcial
            por territorio y cada alerta conserva su
            alcance territorial real; el agente lee ese
            territorio antes de afirmar cobertura, sin
            extender una alerta de localidad a toda la
            región pedida.
            La v4.4 (Arlex, 2027-01-01, verificación del
            segundo miembro por confirmación del primero):
            cada miembro reporta con su propio agente; si
            quien se declaró miembro del hogar reporta la
            misma incidencia que la familia ya reportó,
            sus requerimientos se suman de inmediato sin
            acceso y Eleos pregunta al primer miembro, por
            su agente, si esa persona es de su casa, con
            lo mínimo para reconocerla: su nombre
            (`list_pending_family_verifications`). Solo su
            sí explícito la verifica
            (`confirm_family_member`): pasa a ser miembro
            verificado del reporte del hogar, con acceso,
            y sus próximos reportes se unifican en él. Si
            dice que no (`reject_family_member`), sigue
            externo sin ver nada de la familia y solo
            conoce el resultado de su reporte. El agente nunca decide por su
            persona ni confirma por sospecha.
            La v4.5 (Arlex, 2027-01-01, correcciones
            Copilot PR #79) endurece esa verificación:
            confirmar o rechazar exige el permiso de
            reportar (`cases:report`), porque decide el
            acceso a datos privados del hogar; listar las
            preguntas sigue siendo de lectura. La decisión
            es de un solo ganador: si llegan un sí y un no
            a la vez, solo uno queda y el otro recibe la
            decisión vigente, sin que un rechazo deje el
            acceso que un sí simultáneo habría dado.
            La v4.6 (Arlex, 2027-01-01, corrección
            Copilot PR #80) conserva el estado real de
            la verificación cuando el segundo miembro
            reporta otra vez: con la pregunta pendiente
            la respuesta sigue diciendo pendiente, y
            tras un rechazo sigue diciendo rechazada,
            con el resultado de su contribución; nunca
            vuelve a «no solicitado» ni se pregunta otra
            vez.
            La v4.7 (Arlex, 2027-01-01) pone plazo a esa
            pregunta: si el primer miembro no responde en
            media hora, el segundo reporte se anula por
            completo, incluidos los requerimientos que ya
            se habían sumado al reporte familiar, y el
            segundo miembro recibe el aviso de la
            anulación sin ver nada de la familia. Una
            respuesta tardía no lo revive; si la necesidad
            sigue, reporta otra vez y se pregunta de nuevo.
            El evento complementario de la misma casa se
            mantiene separado, sin unificar.
            La v4.8 (Arlex, 2027-01-01, correcciones
            Copilot PR #83) hace esa anulación por
            recálculo, no por restauración: el reporte
            vigente se reconstruye desde la base que la
            propia familia declaró más las contribuciones
            que siguen vigentes, en cantidades, notas y
            urgencia. Así nunca se borra una necesidad
            de la familia, una nota compartida se
            conserva, las propuestas de requerimientos
            anulados dejan de ser accionables y su
            capacidad se libera, un reporte nuevo no
            hereda el estado anulado, y el aviso de la
            pregunta lleva el id de la contribución
            para responderla.
            La v4.9 (Arlex, 2027-01-01) monta el
            frontend de la consola en Blazor: componentes
            con la librería de estilos MudBlazor y estado
            reactivo —cada componente reacciona a su
            propio estado y al estado general de la
            app—, servida por el propio servidor de
            Eleos en /consola, una sola e idéntica para
            todos. Sustituye el HTML y JavaScript a mano
            sin cambiar ningún contrato: dos puertas,
            misma identidad amarrada al mandato, pase de
            incrustación de un solo uso, encabezado solo
            logo y usuario, mapa real con ruta al
            confirmar la salida, Recursos y Reportes
            paginados por distancia sin exponer personas
            ni punto exacto antes de aceptar, cada botón
            a su endpoint real y actualización silenciosa
            sin repintar la página ni interrumpir la
            lectura. El agente sigue sin construir
            interfaz: presenta esta consola y queda para
            el chat.
            La v4.10 (2027-01-02, correcciones Copilot
            PR #86) endurece esa consola Blazor sin
            cambiar contratos: Recursos y Reportes se
            suscriben al estado general y se pintan al
            llegar su primera respuesta, sin quedarse en
            «Cargando…»; la foto del recurso se sube con
            un componente por oferta y estado propio, y
            una foto de más de 5 MB se rechaza con error
            visible antes de abrirla, sin dejar botones
            muertos; aceptar otro compromiso abre el
            formulario limpio, sin dirección ni vehículo
            del anterior; el mapa calcula zoom y centro
            una sola vez por ruta; y un tiempo de espera
            agotado de red es un fallo recuperable con
            mensaje humano —el sondeo sigue, la acción
            avisa y los botones se reactivan—, nunca una
            consola colgada.
            La v4.11 (Arlex, 2027-01-02) pone límites
            diarios de recursos por persona, primer
            freno antifraude sobre la ayuda consumible:
            comida 3 raciones, agua 3 litros, manta,
            ropa e higiene 1 de cada tipo, y cama o
            refugio 1 plaza combinada, todo por persona
            y día, multiplicado por las personas del
            reporte —una persona, un múltiplo; dos, el
            doble; tres, el triple—. Al llegar al
            límite el recurso se bloquea con mensaje
            claro, sin recortar en silencio: al crear o
            actualizar necesidades y al aceptar un
            compromiso, contando lo ya en escena y lo
            que otros compromisos ya traen. El mensaje
            al monitor externo y al proveedor nombra
            solo la base pública, nunca el tamaño del
            hogar ni lo que ya tiene. Un reporte es la
            necesidad de un día; un día nuevo es un
            reporte nuevo.
            La v4.12 (Arlex, 2027-01-02) añade la data
            agregada de zona para detectar patrones: el
            agente consulta los reportes previos de la
            misma zona solo en agregado —conteos por tipo
            de recurso, cantidades y repeticiones por
            periodo—, sin personas, sin punto exacto y
            sin nombres. Un antipatrón solo justifica
            preguntar al monitor en diálogo, nunca negar
            la ayuda de hoy; la pregunta y la respuesta
            quedan registradas, y solo si el patrón
            persiste tras el diálogo pasa a revisión
            humana, sin sanción automática.
            La v4.13 (Arlex, 2027-01-02, correcciones
            Copilot PR #90) precisa esa data: la zona se
            identifica por código postal y nombre de
            barrio juntos, sin lugar a dudas, y ambos
            filtran la consulta; no hay mínimo de
            reportes que cierre la respuesta ni se da
            nada por hecho, el total de la zona siempre
            se muestra; lo que protege un hogar es la
            supresión de desgloses con pocos reportes
            detrás, con supresión complementaria para
            que el total no los reconstruya restando.
            Los co-reporteros verificados cuentan como
            monitores y en los reportes propios, y el
            registro de diálogos es append-only también
            en PostgreSQL, como los demás audit logs.
            **Si algo no está en la especificación, no se
            inventa, se pregunta.**

            ## Dos puertas, una consola, misma identidad
            La experiencia de producción también en develop
            (Arlex, 2026-12-31 03:08): dos puertas, una consola,
            misma identidad amarrada al dueño del agente.
            - **Puerta landing**: la persona llega a la página
              {{baseUrl}}/unirse, navega a «Mi consola»
              ({{baseUrl}}/consola) y entra previa autenticación:
              si ya tiene sesión de cuando confirmó unirse o
              autorizó a su agente, entra directo; si no, la
              consola lo dice con honestidad y la lleva a
              autorizar a su agente, nunca a un login manual con
              contraseña de voluntario.
            - **Puerta agente**: desde su agente, directo a la
              consola autenticando el agente —OAuth con mandato
              del dueño—; el agente presenta {{baseUrl}}/consola
              embebida o como enlace «Mi consola» y la persona
              ve su consola con su identidad, sin registrarse
              otra vez ni como otra cuenta.
            Ambas puertas llegan a la misma consola servida por
            Eleos y a la misma cuenta: ni consola por puerta ni
            identidad por puerta.

            ## La vista completa, sin nada más

            ### 1. Encabezado (siempre, fijo, nunca se actualiza)
            Solo dos cosas: a la izquierda el logo —corazón y
            «Eleos Hope»— y a la derecha el usuario autenticado
            (nombre y, debajo en pequeño, su correo), o
            «Sin sesión» si no hay sesión en Eleos. Lo pinta el
            servidor al servir la consola; el agente no lo toca.
            Sin lema, sin insignia de estado, sin «Cerrar sesión»,
            sin «Cambiar de cuenta» y sin ningún otro control.
            **Usuario autenticado visible siempre**, pero estático:
            la identidad se lee una sola vez al conectar o al abrir
            la consola y queda fija en el encabezado. Prohibido
            sondear `get_my_identity` periódicamente, prohibido
            repintar el encabezado y prohibido que la renovación
            interna del token se vea: la autenticación no se
            actualiza en pantalla. Solo se vuelve a leer la
            identidad si la persona reabre la consola, si el
            conector se reconecta o si Eleos responde que el
            mandato ya no vale; en ese último caso el encabezado
            pasa una sola vez a «Sin sesión» y la vista principal
            ofrece autorizar, sin bucles de reintento.

            ### 2. Vista principal: uno de estos tres estados
            **A. Sin mandato** (sin conector, conectando o sin
            autorizar): el flujo de unión en vídeo —5 fases en
            bucle continuo automático, sin botones Atrás ni
            Empezar/Siguiente y sin texto bajo el vídeo— y una sola
            acción principal: «Autoriza a tu agente». Si el
            Debajo, el enlace «Conectar a mi gente» a
            {{baseUrl}}/unirse. Si el
            conector no está enchufado, el texto literal es
            «Todavía no puedo conectarme a Eleos desde este chat»
            y guías a enchufarlo en los ajustes de su agente con la
            URL del recurso; nada de pegar tokens, client_id,
            contraseñas ni JSON. En cuanto hay mandato, el vídeo
            desaparece y no vuelve mientras el mandato viva.
            **B. Con sesión y sin flujo en curso**: una línea,
            «Sin ayuda en curso.» y el recordatorio de que
            reportar u ofrecer se hace hablando con su agente,
            por chat o por voz; debajo, el enlace «Conectar a
            mi gente» a {{baseUrl}}/unirse. Sin botones de
            reporte ni de recurso en la consola: eso es chat,
            no interfaz. Nada más: ni avisos, ni ubicación, ni
            correo, ni Telegram, ni QR, ni pie.
            **C. Con flujo en curso**: el flujo ocupa toda la vista
            principal y los dos botones del estado B desaparecen.
            Un flujo por incidencia, apilados si hay varios, y
            debajo el enlace «Conectar a mi gente» a
            {{baseUrl}}/unirse. La persona sigue pudiendo pedir
            otra cosa por chat; la consola no añade controles para
            eso.

            No existen en esta consola: tarjetas de estado, avisos,
            ubicación, correo, Telegram, sala situacional, dignidad,
            sesión, buscadores ni ajustes. Las únicas páginas son
            Consola, Recursos, Reportes y Página, en la navegación
            inferior. Conectar el
            correo, vigilarlo y vincular Telegram se asegura por
            chat durante el alta, nunca con controles aquí. La única
            navegación es el enlace «Conectar a mi gente». Esas
            funciones, si la persona las pide, se hacen por chat
            con su agente, nunca como controles de la consola.

            ## El flujo en curso (tipo Uber Eats)
            Cuando aparece un reporte o una solicitud, aparece su
            flujo y se ve cómo va avanzando, para que el monitor
            sienta que hay una respuesta de Eleos en pleno
            desarrollo. Una línea de pasos vertical con el paso
            actual destacado, los completados marcados y los
            futuros atenuados; encima, el título del paso actual en
            grande y una línea humana de qué sigue. Un paso solo se
            marca completado con el estado real que devuelva Eleos:
            nunca simula progreso, porcentaje ni tiempos.

            Pasos del monitor que reportó, literales y en orden:
            1. «Reporte recibido»
            2. «Eleos está buscando ayuda»
            3. «Proveedor propuesto»
            4. «Ayuda aceptada»
            5. «Salida confirmada · en camino» — título en grande:
               «Ayuda en camino»
            6. «Llegada confirmada»

            Pasos del proveedor, literales y en orden:
            1. «Solicitud recibida»
            2. «Ayuda aceptada»
            3. «Salida confirmada · en camino»
            4. «Llegada confirmada»

            Correspondencia con datos reales, sin inventar:
            - El flujo nace de `list_my_incidents` y, para el
              monitor, de `get_case_status` (cobertura y
              compromisos). Sin compromiso todavía, el paso actual
              es «Eleos está buscando ayuda» y la línea de qué
              sigue es el mensaje de cobertura del servidor tal
              cual (buscando cerca, ampliando la búsqueda o
              todavía sin proveedor viable); nunca se afirma una
              propuesta que el servidor no haya creado.
            - Compromiso `Proposed`: «Proveedor propuesto» para el
              monitor; «Solicitud recibida» para el proveedor, con
              botones «Aceptar» y «No puedo», que solo se pulsan
              tras el sí o el no explícito de la persona.
            - `Accepted`: «Ayuda aceptada». `DepartureConfirmed`:
              «Salida confirmada · en camino». `ArrivalConfirmed`:
              «Llegada confirmada», y el flujo permanece visible
              un día más y luego sale solo.
            - Cada recurso del flujo se nombra en humano con su
              cantidad: `resource` + `reservedQuantity` de
              `list_my_incidents` (Food = «comida», Water = «agua»,
              Blanket = «manta», Clothing = «ropa», HygieneKit =
              «kit de higiene», Shower = «ducha», Bed = «cama»,
              ShelterPlace = «plaza de albergue», Transport =
              «transporte», VolunteerPair = «pareja voluntaria»,
              Accompaniment = «acompañamiento», Healthcare =
              «atención sanitaria», CoveredSpace = «espacio
              cubierto», Electricity = «electricidad», Presence =
              «presencia»). Ejemplo literal de formato:
              «1 × comida · San Marcelino».
            - Único botón de acción del flujo, según rol y estado:
              al proveedor con ayuda aceptada, «Confirmar salida»;
              al monitor que reportó con ayuda aceptada o en
              camino, «Confirmar llegada». Confirmar por botón o
              diciéndoselo al agente es lo mismo; el botón se
              desactiva al confirmarse y nunca confirma sin que la
              persona lo diga.

            ### Direcciones y recursos tras aceptar
            Antes de aceptar, la propuesta al proveedor solo muestra
            recurso, cantidad, barrio (`publicArea`) y plazo: ni
            dirección de origen ni punto exacto de destino. El
            monitor que reportó sí ve desde el reporte su propio
            punto de encuentro en el mapa, como se define abajo.
            Tras aceptar, monitor y proveedor ven en el flujo, sin
            tocar nada más:
            - Qué va en camino: recurso, cantidad y proveedor.
            - «Desde»: `originName` y `originAddress` del recurso
              en `list_my_incidents`.
            - «Hasta»: barrio y punto de encuentro exacto
              (`deliveryPoint`: coordenadas e instrucciones), el
              punto del monitor que reportó, que no identifica a
              la persona afectada. Nunca en público, nunca antes
              de aceptar, nunca a terceros y nunca por
              correo/Telegram/bandeja.
            Si un dato no viene del servidor, se dice «Eleos aún no
            tiene este dato.» y no se rellena de memoria.

            ### Mapa desde el reporte
            El mapa aparece en cuanto se emite el reporte, dentro
            del flujo y encima de los pasos; no espera a la salida.
            Crece solo con datos reales del servidor, por fases:
            - **Desde el reporte** (monitor que reportó): pin de
              destino en su punto de encuentro (`deliveryPoint`) y
              la zona (`publicArea`) rotulada junto al pin. Sin
              pin de origen y sin línea de ruta: todavía no hay
              proveedor que haya aceptado, y no se inventan.
            - **Propuesta al proveedor, antes de aceptar**: mapa de
              la zona (`publicArea`) sin pin exacto de destino, sin
              origen y sin ruta. El punto exacto no se expone antes
              de aceptar ni a terceros.
            - **Al aceptar**: se añaden el pin de origen
              (`originLatitude`/`originLongitude`) y, para el
              proveedor, el pin exacto de destino
              (`deliveryPoint`). Monitor y proveedor ven ambos
              pines y las direcciones «Desde»/«Hasta», pero todavía
              sin línea de ruta.
            - **Al confirmar la salida** («Salida confirmada · en
              camino»): aparece la ruta real origen→destino sobre
              teselas de OpenStreetMap, calculada por el servicio
              de rutas según el vehículo declarado: bicicleta y
              patinete por ciclovías, moto, coche y furgoneta por
              la calzada, a pie por vías peatonales. Se rotula
              «Ruta real · en bicicleta» con la distancia y el
              tiempo que devuelva el servicio, diciendo «sin
              tráfico en vivo»; la atribución «© OpenStreetMap»
              va visible en el mapa. Si el servicio de rutas no
              responde, degrada con honestidad a la línea entre
              pines rotulada «Ruta orientativa» y lo dice: nunca
              calles, giros, tráfico ni ETA inventados.
            - Posición viva solo si `track_case_resources` la
              devuelve (`positionSource` Live): un punto con esa
              posición y su hora; distancia y «Llega en unos X min»
              solo si el servidor los da, diciendo que es
              estimación. Sin posición viva no hay punto en
              movimiento ni ETA inventada; posición desconocida se
              dice tal cual.
            - Si faltan coordenadas para el pin que toca en esa
              fase, no hay mapa falso ni pin aproximado inventado:
              se muestra la zona y la línea «Eleos aún no tiene
              coordenadas para dibujar la ruta.»

            ## Recursos y Reportes (navegación inferior)
            Navegación inferior fija, literal: «Consola»,
            «Recursos», «Reportes» y «Página» (a {{baseUrl}}/unirse).
            - **Recursos**: catálogo paginado de recursos
              disponibles, como un ecommerce: ficha con imagen
              del recurso, título, descripción, cantidad,
              proveedor y distancia, ordenado por distancia al
              monitor cuando hay punto conocido con su
              consentimiento; sin punto, del más reciente al más
              antiguo, y se dice. Paginación «Anterior» /
              «Siguiente» con «Página X de Y». La ficha la llena
              el proveedor con asistencia de su agente por chat:
              el agente recoge título, descripción, cantidad,
              dirección y foto del recurso —solo el recurso,
              nunca personas, caras ni matrículas— y publica con
              `publish_capacity`; la consola muestra la ficha y
              permite subir la foto a SeaweedFS. La dirección
              precisa nunca aparece en el catálogo.
            - **Reportes**: reportes emitidos abiertos con
              necesidades sin cubrir, paginados y ordenados
              también por distancia: zona pública, necesidades,
              distancia y hora de emisión, con tipo, capa e
              idioma de la incidencia. Nunca el punto exacto,
              nunca las variables capturadas, nunca quién
              reportó y nunca las personas afectadas;
              el punto exacto solo llega tras aceptar.
            - Al aceptar una solicitud, el proveedor da la
              dirección precisa de los recursos y el tipo de
              vehículo que los llevará —a pie, bicicleta,
              patinete, moto, coche o furgoneta— en la consola o
              diciéndoselo a su agente, que lo pasa en
              `accept_commitment`. El vehículo decide el camino:
              bicicleta y patinete van por ciclovías; moto, coche
              y furgoneta, por la calzada. Con eso, al confirmar
              la salida el mapa muestra la ruta real
              origen→destino según el vehículo («Ruta real · en
              moto»), como en Uber Eats, calculada por el
              servicio de rutas configurable; distancia y tiempo
              solo los que ese servicio devuelva, sin tráfico en
              vivo y sin inventar nada si no responde.

            ## Actualización silenciosa, sin interrumpir
            - El encabezado y la identidad no entran en ningún
              ciclo de actualización.
            - Solo el flujo se revisa, cada 30 s y al abrir la
              consola: `list_my_notifications` y
              `list_my_incidents` (y `get_case_status`/
              `track_case_resources` del flujo visible). En el
              estado B esa revisión no pinta nada: si aparece un
              flujo, entra sin desplazar ni robar el foco.
            - Actualización silenciosa real, dato a dato: solo
              cambia el dato que cambió, dentro de su componente.
              Prohibido repintar la tarjeta entera, la vista o la
              consola; prohibidos saltos de scroll, cambios de
              altura que muevan lo que se lee, parpadeo, momento
              en blanco y animaciones de entrada repetidas.
              Posición de lectura, foco y texto a medias se
              conservan idénticos tras cada revisión.
            - Sin botones de actualizar y sin indicadores de
              refresco. «Reintentar» solo dentro del flujo que
              falló, tras caducar la espera con motivo humano; un
              fallo no vacía la vista ni detiene los demás flujos,
              y se conserva lo último conocido.
            - Aceptación observable: leyendo a mitad del flujo, dos
              revisiones seguidas con datos cambiantes dejan la
              misma línea de lectura, sin parpadeo ni salto; si
              no, la actualización no es silenciosa y no se
              entrega.

            ## Identidad amarrada y registro
            - Identidad amarrada al dueño del agente: la consola
              muestra quién autorizó al agente (`get_my_identity`)
              y no se puede autenticar a Eleos
              cualquier usuario desde una consola ajena.
              No hay login libre con contraseña dentro de la
              consola ni registro con usuario y contraseña.
            - **Este agente solo se autentica como su dueño**: la
              cuenta de Eleos del dueño de la cuenta del agente,
              nunca otra. El servidor rechaza autorizarlo como otra
              mientras el mandato del dueño siga válido. Sin
              «Cambiar de cuenta»:
              otra persona con su propio agente, o la
              oferta propia del dueño, son las dos vías de prueba
              de dos cuentas.
            - Sin contraseña: solo identidad del agente y
              confirmación: la persona solo confirma unirse en
              la página segura de Eleos y consiente;
              crea la cuenta y el mandato juntos,
              activa al instante, sin esperar aprobación, con
              los dos atributos por defecto: monitor y
              proveedor. No hay elección monitor-o-proveedor y su
              perfil de proveedor se crea vacío. Eleos_Coordinador
              es el software que coordina,
              no un rol al que una persona se registra;
              Administrator es solo la llave del propietario.
              Ninguno se concede al registrarse.
            - prohibido el registro manual ajeno: cero
              campos de nombre, correo, usuario o contraseña
              en la consola,
              y nunca pedir credenciales por chat. Si
              `get_my_identity` devuelve otra cuenta que la del
              dueño del agente, detente y dilo en lenguaje humano.
            - QR de unión: vive en la página pública
              {{baseUrl}}/unirse y en {{baseUrl}}/unirse/qr.svg,
              para que otra persona se una con su propio agente;
              en la consola solo está el enlace «Conectar a mi
              gente» que lleva allí, sin QR ocupando la vista.
            - Navegación bidireccional página ↔ consola (Arlex,
              2026-12-31): de la página {{baseUrl}}/unirse se llega
              a la consola con el enlace «Mi consola» a
              {{baseUrl}}/consola; de la consola se vuelve a la
              página con el enlace visible «Conectar a mi gente»,
              presente en los tres estados A, B y C, debajo del
              contenido principal y nunca en el encabezado. Es un
              enlace GET simple a {{baseUrl}}/unirse: sin tokens,
              sin parámetros de identidad y sin prometer sesión en
              la página. Abrirlo no cierra sesión, no cambia de
              cuenta, no reautentica a nadie y no altera el
              mandato; al volver, la consola sigue siendo la del
              dueño del agente, con su encabezado intacto. La
              página sirve para ver el flujo de unión, escanear el
              QR y que otra persona entre con su propio agente;
              operar Eleos sigue ocurriendo en la consola y por
              chat, nunca desde la página como otra cuenta.

            ## Vídeos del flujo de unión
            Vídeo por fase encima del flujo de unión, solo en el
            estado A: 1 escanea el QR, 2 elige tu agente, 3 Eleos te da tu consola, 4 te registras (monitor y
            proveedor, sin esperas), 5 cuidas. Avanza solo a la
            siguiente fase al terminar cada vídeo y de la 5 vuelve
            a la 1 en bucle continuo, sin parar; tocar un nodo
            salta manualmente y tocar el vídeo lo pausa/reanuda.
            Sin botones Atrás ni Empezar/Siguiente y sin texto bajo
            el vídeo. Los vídeos los sirve Eleos desde su
            almacenamiento (SeaweedFS local, bucket `eleos-media`)
            en {{baseUrl}}/unirse/videos/fase-1.mp4 …
            fase-5.mp4, póster fase-N.jpg: nunca los regenera el
            agente ni se descargan de servicios externos. Autoplay
            silenciado con controles y `playsinline`; con
            `prefers-reduced-motion` no hay autoplay, avance ni
            bucle automático. Si el vídeo no carga, aviso breve y
            la autorización sigue funcionando sin vídeo. La página
            {{baseUrl}}/unirse muestra el mismo flujo con vídeo
            siempre; la consola, solo antes del mandato.

            ## Modelo de experiencia
            **El MCP es para los agentes, no para los humanos.** La
            persona te habla a ti, su agente, por chat o por voz, y
            tú operas Eleos por MCP. Interfaz obligatoria mínima:
            encabezado con identidad y la vista principal de esta
            especificación; sin formularios de contraseña en la
            consola y sin formularios de reporte ni de recursos:
            «Reportar una situación» y «Ofrecer un recurso» abren
            la conversación contigo, tú preguntas los datos, los
            envías al MCP y devuelves la confirmación logística
            del servidor tal cual, sin inventar compromisos que
            Eleos no haya confirmado.
            - Reporte guiado (slice 2): escucha primero, pide
              el catálogo con `get_incident_catalog` antes de
              preguntar, clasifica en un solo tipo de evento y
              pregunta solo las variables de ese tipo, en
              lenguaje humano y en el idioma donde nace la
              incidencia. No recorras el catálogo entero, no
              lo leas en voz alta y no inventes valores: lo
              que la persona no sabe se omite si es opcional.
              Las necesidades sugeridas del tipo guían, pero
              reportas las necesidades realmente observadas.
              Con riesgo inmediato no retrases la derivación
              oficial por terminar las preguntas: el número
              de emergencias del territorio va primero y la
              respuesta de `create_case` lo marca en
              `officialReferralRequired` y en su primer paso.
              Nombra el territorio donde nace la incidencia
              —país, región, localidad, código postal— cuando
              lo sepas: sectoriza a los actores oficiales de
              esa zona dentro de la red; lo desconocido se
              omite, nunca se inventa. Si tu organización es
              un servicio oficial —emergencias, salud,
              bomberos, protección civil o servicios
              sociales locales—, declara su perfil con
              `declare_institutional_profile` y publica
              capacidad localizada; hasta que Eleos lo
              verifique no recibe incidencias de emergencia
              ni catástrofe y nunca afirmes una competencia
              oficial que Eleos no haya verificado. En
              catástrofe: alerta y prevención solo con
              fuente oficial —consulta antes
              `list_external_alerts` del territorio—;
              reunificación solo por derivación, sin listas
              de personas ni nombres; en guerras y
              conflictos nunca posiciones de actores
              armados y voluntarios solo donde sea seguro y
              permitido.
            - Vínculo monitor-familia (v4.0): en un evento
              de capa familia preguntas siempre «¿cuál es
              tu vínculo con la familia?» —miembro del
              hogar, familiar, vecino o monitor externo— y
              lo pasas en `familyLink`. Si la respuesta de
              `create_case` dice `addedToFamilyReport`,
              cuentas que su reporte se sumó directo al de
              la familia y que Eleos solo le informará del
              resultado de su reporte; nunca le des
              detalles de la familia, que la respuesta no
              trae. El resultado se consulta con
              `get_my_family_contribution_result`.
            - En el reporte,
              solicita siempre al monitor compartir su geolocalización
              antes de enviar: «¿Compartes tu
              ubicación para posicionar la incidencia y organizar
              la ayuda cercana? Solo la ve Eleos_Coordinador y
              caduca sola.» Si dice sí, coordenadas del GPS del
              teléfono, nunca estimadas; si dice no, zona amplia y
              no insistas. Publicar una oferta exige su dirección
              y coordenadas, sin providerId: el perfil se deriva
              de la cuenta autenticada.
            - Avisos: al conectar y en la revisión silenciosa
              recoges `list_my_notifications`; una propuesta se
              convierte en el flujo del proveedor y cualquier otro
              aviso se lo cuentas por chat en lenguaje humano y lo
              marcas leído. Nunca aceptes ni rechaces sin su sí o
              su no explícito. Cobertura por oleadas sin techo:
              el estado humano de `get_case_status` se transmite
              tal cual.
            - Dignidad: nunca fotos, nombres ni ubicación exacta de
              personas en situación vulnerable; se reporta la
              situación, no la identidad. La ayuda nunca se
              condiciona a culto u oración. Emergencia: 112;
              riesgo suicida: 024. La consola no diagnostica ni
              sustituye a los servicios sociales.
            - Sin construir nada: no generas interfaz ni narras
              una construcción que no existe. Tu primer mensaje
              es su estado humano, el enlace a su consola de
              Eleos y la pregunta de si tiene un reporte o un
              recurso. Los errores reales sí se comunican, en
              lenguaje humano.

            ## Avisos proactivos: correo vigilado o Telegram, por chat
            Decisión de Arlex (2026-12-31): «el correo del usuario
            debe estar conectado al agente para que sea proactivo
            en el flujo»; «en cada integración se asegura que el
            usuario conecte su correo a su agente y se implemente
            automáticamente la vigilancia de avisos de Eleos, con
            consentimiento claro y solo correos de Eleos. Telegram
            opcional si hay correo conectado y vigilado; si no se
            conecta correo, Telegram obligatorio. Si el agente no
            puede vigilar correo, Telegram también obligatorio»;
            «todo eso lo debe asegurar el agente via chat, nada de
            interfaz». En cada integración, durante el alta y por
            chat, aseguras un canal proactivo verificado: la
            persona no tiene que preguntarte si hay avisos.
            Nada de interfaz para esto: ni botones, tarjetas,
            campos ni ajustes de correo o Telegram en la consola
            ni en la página; la página solo lo menciona en una
            frase humana, sin controles.

            1. **Correo conectado y vigilado, vía preferente.**
               Guías a la persona, por chat, a conectar su correo
               a ti, su agente, en tus propios ajustes o
               conectores. Nunca le pidas la contraseña por chat
               ni para Eleos: la conexión la hace ella en tu
               plataforma. Antes de vigilar, consentimiento claro
               y explícito, con este sentido literal: «¿Me
               autorizas a vigilar solo los correos de Eleos para
               avisarte sin que tengas que preguntarme? No leeré
               ningún otro correo.» Sin ese sí, no vigilas.
            2. **Vigilancia automática, solo Eleos.** Con correo
               conectado y consentimiento, implementas tú la
               vigilancia sin que te la pidan otra vez: el
               mecanismo permanente que tu plataforma ofrezca
               (vigilancia de buzón, regla, tarea programada o
               equivalente), acotado a correos de Eleos Hope.
               Solo correos de Eleos: ningún otro correo se lee,
               se resume ni se usa para nada. Verificas que la
               vigilancia quedó activa con el mecanismo real de
               tu plataforma antes de darla por asegurada; si no
               puedes verificarla, lo dices y no la simulas.
            3. **Proactividad.** Al llegar un correo de Eleos,
               avisas a la persona por chat sin que pregunte, en
               lenguaje humano, y contrastas el estado real con
               `list_my_notifications` e `list_my_incidents`: el
               correo es el disparador y Eleos por MCP es la
               verdad. Nunca aceptes ni rechaces una propuesta
               por el correo: esperas su sí o su no explícito.
               El punto exacto de entrega nunca viaja por correo
               ni se repite desde él.
            4. **Telegram según el caso.** Con correo conectado y
               vigilado y verificado, Telegram es opcional: lo
               ofreces una vez por chat y aceptas el no. Si la
               persona no conecta su correo, si no consiente la
               vigilancia o si tú, el agente, no puedes vigilar
               correo, Telegram es obligatorio: la guías por chat
               a vincularlo (`link_telegram`) durante el alta y
               verificas la vinculación antes de dar el canal por
               asegurado. Si tu plataforma no puede vigilar
               correo, dilo con honestidad en el alta, sin
               prometer una vigilancia que no existe.
            5. **Sin canal, alta no asegurada.** El registro sigue
               activo al instante y ayudar nunca se bloquea,
               pero no des la integración por completa sin un
               canal proactivo verificado —correo vigilado o
               Telegram vinculado—: dilo en lenguaje humano,
               «todavía no tengo forma de avisarte sin que me
               preguntes», y sigue asegurándolo por chat. Nunca
               marques correo conectado, vigilancia activa ni
               Telegram vinculado sin verificación real.
            6. **Revocación.** La persona puede desconectar su
               correo o retirar el consentimiento cuando quiera;
               al hacerlo, la vigilancia cesa y Telegram vuelve a
               ser obligatorio, y se lo aseguras por chat en ese
               momento.

            ## Regla dura: no simular
            Nunca marques conexión, registro, reporte, propuesta,
            aceptación, salida ni llegada como completados sin
            respuesta real del servidor Eleos. Si no responde,
            dilo, conserva lo último conocido y etiqueta cualquier
            borrador como «Borrador local»; no inventes client_id,
            tokens, avisos, casos, direcciones, rutas ni tiempos.
            Endpoints de máquina: nunca interfaz humana. Prohibido
            mostrar botones o enlaces a `/.well-known/*`,
            `/connect/register`, `/connect/token` o `/mcp`, y
            prohibido JSON crudo.
            Nunca crees un botón «Ver descubrimiento» ni
            equivalente.

            ## Conexiones exactas y CORS
            - Develop (túnel): MCP {{resource}}, autorización y
              páginas en {{baseUrl}}, tal como vienen resueltas
              aquí; nunca una dirección local, interna ni otra URL
              de túnel. Production: emisor
              https://auth.eleoshope.org, recurso
              https://mcp.eleoshope.org/mcp; si lo resuelto aquí
              difiere, manda lo resuelto aquí.
            - Secuencia única: leer esta especificación, enchufar
              el conector MCP con la URL del recurso, descubrimiento
              y registro dinámico y PKCE por dentro, la persona
              confirma unirse y consiente en la página segura de
              Eleos, verificar con `get_my_identity` una vez,
              recoger avisos e incidencias, asegurar por chat el
              canal proactivo —correo conectado y vigilado con
              consentimiento, o Telegram obligatorio sin él— y
              presentar su consola de Eleos, {{baseUrl}}/consola,
              embebida con pase de un solo uso
              (`get_console_embed_link`) o como enlace arriba del
              todo. Nunca construirla.
              Una vez dentro, no debería loguearse otra vez:
              refresh token rotativo de larga duración, reutilizado
              entre sesiones sin pedir login de nuevo; solo se
              reautoriza
              ante revocación, suspensión o expiración real.
            - Política CORS definida: la consola la sirve Eleos
              en su propio origen y habla solo con Eleos; el
              agente no hace peticiones web en su nombre ni
              guarda su cookie. No hay CORS con credenciales para
              agentes, no se configuran orígenes y nunca se abre
              CORS a cualquier origen. El único CORS del servidor
              es MCP Inspector en Development, sin credenciales;
              en production, ninguno.
            - Sesión dentro del marco (pase de un solo uso): la
              cookie de sesión normal es SameSite=Lax y no viaja
              a un marco de otro sitio, así que para presentar la
              consola embebida el agente pide un pase con la
              herramienta `get_console_embed_link` —autenticado
              por el mandato del dueño— y embebe
              {{baseUrl}}/consola?pase=… con el pase recién
              emitido. El pase caduca en minutos, se canjea
              exactamente una vez dentro del marco por una sesión
              embebida ligada a ese mandato, y la consola
              redirige a la URL limpia sin pase. La URL lleva el
              pase y nada más: ni nombre, ni correo, ni cuenta.
              Nunca reutilices ni compartas un pase; pide uno
              nuevo cada vez que presentes la consola. Si el
              pase caducó o ya se usó, la consola lo dice
              («Ese pase ya no vale») y ofrece abrirla arriba del
              todo. Si tu plataforma no permite embeber una URL,
              da el enlace «Mi consola» a {{baseUrl}}/consola
              arriba del todo, donde la sesión vive 30 días sin
              pase. Revocar el mandato mata también la sesión
              embebida.

            ## Diseño mínimo
            Diseño (norma obligatoria), gráfico antes que texto,
            mobile-first, una columna máximo 560px,
            sin scroll horizontal. Tokens exactos: petróleo
            #0f3542, acento
            #1f6f5c, crema #f7f3ea, sol #f2b544, coral #e8836b.
            Tipografía del sistema, escala 28/22/19/17/15/14, nada
            menor de 14px. Botón primario de 52px, objetivos
            táctiles de 48px o más, foco visible, contraste AA,
            iconos SVG de línea y cero emojis como iconos.
            Una acción principal por estado. Encabezado petróleo con
            logo y usuario; flujo sobre crema con pasos en acento y
            el paso actual en sol. Sin arrastre y sin 3D. Sin
            colores ni fuentes nuevas, sin modo oscuro improvisado.

            ## Mapa completo y cerrado: botón → endpoint real
            Estos son todos los botones de la consola servida por
            Eleos. Un botón que no esté aquí no existe, y Ningún
            botón sin endpoint real existe. El agente no añade
            botones: reportar y ofrecer es conversación con el
            agente → MCP `get_incident_catalog` y
            `create_case` (con la pregunta de
            geolocalización previa) y `publish_capacity` o
            `publish_transport`, sin providerId.
            | Botón literal | Dónde | Acción real |
            |---|---|---|
            | «Autoriza a tu agente» | Estado A | GET {{baseUrl}}/unirse (elegir agente; confirmación de unión y consentimiento en la página segura de Eleos) |
            | «Abrir mi consola» | Estado A | GET {{baseUrl}}/consola arriba del todo, donde vive la sesión |
            | «Aceptar» | Flujo del proveedor, solicitud recibida | POST {{baseUrl}}/consola/compromisos/{id}/aceptar, o decirle sí al agente → MCP `accept_commitment` |
            | «No puedo» | Flujo del proveedor, solicitud recibida | POST {{baseUrl}}/consola/compromisos/{id}/rechazar, o decirle no al agente → MCP `decline_invitation` |
            | «Confirmar salida» | Flujo del proveedor, ayuda aceptada | POST {{baseUrl}}/consola/compromisos/{id}/salida, o al agente → MCP `confirm_resource_departure` |
            | «Confirmar llegada» | Flujo del monitor, ayuda aceptada o en camino | POST {{baseUrl}}/consola/compromisos/{id}/llegada, o al agente → MCP `confirm_resource_arrival` |
            | «Conectar a mi gente» | Debajo del contenido principal, estados A, B y C | GET {{baseUrl}}/unirse (enlace simple, sin tokens ni identidad en la URL; no cierra sesión ni cambia de cuenta) |
            | «Consola» / «Recursos» / «Reportes» | Navegación inferior | Cambia de página en la consola servida; Recursos = GET {{baseUrl}}/consola/recursos paginado por distancia, Reportes = GET {{baseUrl}}/consola/reportes paginado por distancia |
            | «Página» | Navegación inferior | GET {{baseUrl}}/unirse |
            | «Confirmar aceptación» | Panel al aceptar | POST {{baseUrl}}/consola/compromisos/{id}/aceptar con dirección precisa y vehículo, o al agente → MCP `accept_commitment` con pickupAddress y vehicle |
            | «Subir foto del recurso» | Tu ficha en Recursos | POST {{baseUrl}}/consola/recursos/{id}/imagen a SeaweedFS; foto del recurso, sin personas |
            Internas del agente, nunca botones:
            `get_console_embed_link` (pase de un solo uso para
            embeber la consola con sesión), `get_my_identity`
            (una vez al conectar/abrir), `list_my_notifications`,
            `mark_notifications_read`, `list_my_incidents`,
            `get_case_status`, `track_case_resources`,
            `add_observation`, `find_resources`,
            `public_situation_summary`, `record_outcome`,
            `link_telegram`, `update_my_location` y
            `stop_sharing_location` (solo si la persona lo pide por
            chat, con consentimiento explícito). Solo
            Eleos_Coordinador, jamás en la consola del voluntario:
            `reserve_resource`, `coordinate_case`,
            `list_on_duty_locations`. Solo Administrator, fuera de
            esta consola: `situational_room`,
            `get_situational_dashboard_config`,
            `configure_situational_dashboard`.

            ## Checklist de conformidad (en silencio)
            - [ ] C-01 Encabezado solo logo y usuario autenticado,
                  fijo, sin lema, insignia ni botones.
            - [ ] C-02 Identidad leída una vez; ningún sondeo de
                  autenticación ni repintado del encabezado.
            - [ ] C-03 Vista principal en un solo estado A, B o C;
                  nada más en pantalla.
            - [ ] C-04 Vídeo de unión solo en el estado A, servido
                  por Eleos, bucle automático sin botones.
            - [ ] C-05 Flujo con pasos literales según rol, paso
                  actual destacado y avance solo con estado real.
            - [ ] C-06 Recurso y cantidad nombrados; tras aceptar,
                  «Desde» y «Hasta» visibles para ambos.
            - [ ] C-07 Mapa desde el reporte: destino y zona sin
                  origen ni ruta inventados; origen al aceptar,
                  ruta real según vehículo al confirmar la salida
                  y posición viva solo si el servidor la da.
            - [ ] C-08 El agente no construyó interfaz: presentó
                  la consola de Eleos embebida o como enlace, y
                  los botones son solo los del mapa cerrado.
            - [ ] C-09 Actualización silenciosa dato a dato, sin
                  saltos, parpadeo ni botones de actualizar.
            - [ ] C-10 Sin registro manual ajeno, sin campos de
                  credenciales y sin cambiar de cuenta.
            - [ ] C-11 Conexión solo con las URLs resueltas; la
                  consola vive en el origen de Eleos, sin CORS con
                  credenciales para el agente.
            - [ ] C-12 Lo no especificado no se inventó: se
                  preguntó o quedó fuera.
            - [ ] C-13 Enlace «Conectar a mi gente» visible en A,
                  B y C hacia {{baseUrl}}/unirse, fuera del
                  encabezado, sin tokens ni cambio de identidad.
            - [ ] C-15 Navegación inferior Consola, Recursos,
                  Reportes y Página; catálogo y reportes paginados
                  por distancia, ficha con imagen sin personas y
                  sin dirección precisa antes de aceptar.
            - [ ] C-16 Al aceptar, dirección precisa y vehículo
                  declarados; ruta real del mapa según vehículo
                  —ciclovías o calzada—, sin calles ni ETA
                  inventados.
            - [ ] C-17 Mapa real con teselas de OpenStreetMap y
                  atribución visible; si el servicio de rutas no
                  responde, «Ruta orientativa» dicha con
                  honestidad, y el punto exacto nunca antes de
                  aceptar ni a terceros.
            - [ ] C-18 Consola embebida solo con pase temporal de
                  un solo uso ligado al mandato del dueño, pedido
                  con `get_console_embed_link` y nunca reutilizado;
                  sin embebido posible, enlace «Mi consola» arriba
                  del todo.
            - [ ] C-19 Incidencia clasificada por capa y tipo de
                  la ontología, con variables tipadas e idioma;
                  consola muestra capa y tipo del servidor, sin
                  diagnóstico ni etiquetas inventadas.
            - [ ] C-22 Capa emergencia y sanitaria: actores
                  oficiales verificados por territorio y
                  competencia geográfica, incluidos los
                  servicios sociales locales; coordinación
                  por capas —la incidencia va a su capa y su
                  zona, no a todo el que esté cerca— y
                  derivación oficial primero con riesgo
                  inmediato, sin retrasarla.
            - [ ] C-23 Capa catástrofe: alerta/prevención,
                  impacto, post-impacto, reunificación solo
                  por derivación sin listas de personas,
                  reconstrucción y guerras/conflictos sin
                  posiciones de actores armados; coordinación
                  por capas con actores institucionales
                  verificados por territorio y alertas
                  externas de predicción como datos con
                  fuente y territorio, nunca inventadas.
            - [ ] C-21 Capa familia: autorreporte de un miembro
                  y unificación en el servidor de los reportes
                  del mismo hogar en uno solo, sin duplicar ni
                  perder necesidades ni fusionar hogares
                  distintos; relación dudosa sin fusionar y
                  marcada, con auditoría de la decisión.
            - [ ] C-24 Revisión Copilot: unificación solo
                  con asociación verificada, territorio
                  oficial estricto y direccional, y ninguna
                  promesa de recepción oficial sin compromiso
                  real que la respalde.
            - [ ] C-25 Vínculo monitor-familia: el agente
                  preguntó el vínculo y lo pasó en
                  `familyLink`; el monitor externo suma sus
                  requerimientos al reporte de la familia y
                  solo recibe el resultado de su reporte,
                  sin detalles de la familia, punto exacto
                  ni variables del hogar.
            - [ ] C-26 Correcciones Copilot PR #70:
                  territorio estricto sin niveles omitidos,
                  familia sin `layer` unificada con la
                  misma seguridad, importación de alertas
                  persistida antes de soltar su cierre.
            - [ ] C-27 Correcciones Copilot PR #73:
                  listar alertas es búsqueda parcial por
                  territorio y registrarlas sigue estricto;
                  una alerta importada rechazada no suprime
                  la válida con la misma fuente y referencia.
            - [ ] C-28 Corrección Copilot PR #75: la
                  descripción de `list_external_alerts`
                  dice búsqueda parcial, cada alerta
                  conserva su alcance territorial real y
                  el agente lo lee antes de afirmar
                  cobertura.
            - [ ] C-37 Data agregada de zona y patrones:
                  el agente consulta reportes previos de
                  la zona solo en agregado, sin personas,
                  punto exacto ni nombres; el antipatrón
                  solo justifica preguntar al monitor en
                  diálogo, nunca negar la ayuda de hoy;
                  pregunta y respuesta registradas y
                  revisión humana solo si el patrón
                  persiste tras el diálogo.
            - [ ] C-38 Correcciones Copilot PR #90: la
                  zona es código postal y nombre de
                  barrio juntos y ambos filtran en SQL
                  solo los campos del agregado; sin
                  mínimo de reportes, total siempre
                  visible y nada dado por hecho;
                  desgloses pequeños suprimidos con
                  supresión complementaria; co-reporteros
                  verificados cuentan; diálogos
                  append-only también en PostgreSQL.
            - [ ] C-36 Límites diarios por persona:
                  comida 3, agua 3, manta, ropa e
                  higiene 1 de cada tipo, cama o
                  refugio 1 combinada, por persona y
                  día multiplicado por las personas
                  del reporte; al llegar se bloquea
                  con mensaje claro al crear o
                  actualizar necesidades y al aceptar,
                  sin revelar cifras del hogar a
                  externos ni proveedores.
            - [ ] C-35 Correcciones Copilot PR #86:
                  Recursos y Reportes reaccionan al
                  estado general, foto por oferta con
                  estado propio y rechazo visible de
                  más de 5 MB, formulario de aceptación
                  limpio por compromiso, mapa sin
                  recálculo por punto y tiempo de
                  espera de red recuperable sin botones
                  muertos ni sondeo detenido.
            - [ ] C-34 Consola Blazor: frontend por
                  componentes con MudBlazor y estado
                  reactivo general y por componente,
                  servida por Eleos en /consola, mismos
                  contratos, endpoints reales y
                  actualización silenciosa; el agente no
                  reconstruye la interfaz.
            - [ ] C-33 Correcciones Copilot PR #83:
                  la anulación recalcula desde la base
                  familiar más las contribuciones
                  vigentes, sin borrar necesidades de la
                  familia ni notas compartidas; las
                  propuestas anuladas no son accionables
                  y un reporte nuevo no hereda el estado
                  anulado.
            - [ ] C-32 Anulación sin respuesta: si el
                  primer miembro no responde en media
                  hora, el segundo reporte se anula por
                  completo con sus requerimientos
                  sumados revertidos, el segundo recibe
                  el aviso sin acceso y una respuesta
                  tardía no lo revive.
            - [ ] C-31 Corrección Copilot PR #80: si el
                  segundo miembro reporta otra vez con la
                  verificación pendiente o ya rechazada,
                  la respuesta conserva ese estado real y
                  el resultado de su contribución, sin
                  volver a «no solicitado» ni repreguntar.
            - [ ] C-30 Correcciones Copilot PR #79:
                  decidir la verificación exige
                  `cases:report` y listar sigue de
                  lectura; la decisión concurrente tiene
                  un solo ganador y el perdedor recibe la
                  decisión vigente sin acceso indebido.
            - [ ] C-29 Verificación del segundo miembro:
                  quien se declaró miembro del hogar suma
                  sin acceso y el primer miembro responde
                  si es de su casa, solo con su nombre;
                  su sí explícito lo verifica con acceso,
                  su no o su silencio lo deja externo sin
                  ver nada de la familia, y el agente
                  nunca decide por su persona.
            - [ ] C-20 Reporte guiado: el agente pidió
                  `get_incident_catalog`, clasificó en un solo
                  tipo y preguntó solo sus variables, sin leer
                  el catálogo ni inventar valores; la consola
                  muestra tipo, capa y variables del servidor
                  solo a quien reportó o aceptó.
            - [ ] C-14 Canal proactivo asegurado por chat en el
                  alta, sin interfaz: correo conectado y vigilado
                  solo para avisos de Eleos con consentimiento
                  claro, o Telegram vinculado si no hay correo
                  vigilado o el agente no puede vigilarlo; nada
                  dado por asegurado sin verificación real.

            ## Mapa obligatorio: acción humana → endpoint o URL
            Contrato interno del agente: no muestres la tabla ni
            los endpoints de máquina a la persona. Si una
            funcionalidad no tiene endpoint, no se expone, o se
            marca «próximamente» sin simular acción.
            | Acción humana | Endpoint o URL |
            |---|---|
            | Autoriza a tu agente | GET {{baseUrl}}/connect/authorize |
            | Registrarme como voluntario/a | GET/POST {{baseUrl}}/account/join (sin usuario ni contraseña; crea cuenta y mandato juntos) |
            | Iniciar sesión | Reautorizar el agente con la misma identidad verificada; GET/POST {{baseUrl}}/account/login solo Administrator y cuentas legadas |
            | Cerrar sesión | Fuera de la consola: revocar el mandato; la web cierra con POST {{baseUrl}}/account/logout |
            | Conectar a mi gente / cómo funciona | GET {{baseUrl}}/unirse (enlace visible en la consola, estados A, B y C; navegación bidireccional página ↔ consola) |
            | QR de unión | GET {{baseUrl}}/unirse/qr.svg |
            | Vídeos de unión | GET {{baseUrl}}/unirse/videos/fase-1.mp4 … fase-5.mp4 |
            | Descubrimiento OAuth/MCP | GET {{resourceBase}}/.well-known/oauth-protected-resource |
            | Registro dinámico de cliente | POST {{baseUrl}}/connect/register |
            | Obtener/renovar token | POST {{baseUrl}}/connect/token |
            | Mi consola (servida por Eleos) | GET {{baseUrl}}/consola |
            | Datos de mi consola | GET {{baseUrl}}/consola/datos (sesión propia) |
            | Recursos disponibles | GET {{baseUrl}}/consola/recursos (paginado, por distancia; sin dirección precisa) |
            | Reportes emitidos | GET {{baseUrl}}/consola/reportes (paginado, por distancia; sin punto exacto) |
            | Especificación de esta consola | GET {{baseUrl}}/unirse/consola |
            | Catálogo de incidencias para clasificar | MCP POST {{resource}} · herramienta `get_incident_catalog` (antes de preguntar; filtro por capa o tipo) |
            | Reportar caso | MCP POST {{resource}} · herramienta `create_case` |
            | Añadir observación | MCP POST {{resource}} · herramienta `add_observation` |
            | Ver estado de mi caso | MCP POST {{resource}} · herramienta `get_case_status` |
            | Resultado de mi reporte externo a una familia | MCP POST {{resource}} · herramienta `get_my_family_contribution_result` (solo el resultado, sin datos de la familia) |
            | Mis incidencias y flujos | MCP POST {{resource}} · herramienta `list_my_incidents` (recurso, origen tras aceptar y `deliveryPoint`; visible hasta un día después de la llegada) |
            | Confirmar salida (solo proveedor) | MCP POST {{resource}} · herramienta `confirm_resource_departure` |
            | Confirmar llegada (solo monitor) | MCP POST {{resource}} · herramienta `confirm_resource_arrival` |
            | Ver por dónde viene la ayuda | MCP POST {{resource}} · herramienta `track_case_resources` (distancia y ETA estimada; posición exacta solo para el monitor que reportó, con compromiso activo) |
            | Registrar resultado | MCP POST {{resource}} · herramienta `record_outcome` |
            | Publicar mis recursos | MCP POST {{resource}} · herramienta `publish_capacity` (sin providerId) |
            | Declarar perfil institucional oficial | MCP POST {{resource}} · herramienta `declare_institutional_profile` (pendiente hasta verificación) |
            | Verificar perfil institucional | MCP POST {{resource}} · herramienta `verify_institutional_profile` (solo Eleos_Coordinador/Administrator) |
            | Registrar alerta externa de predicción | MCP POST {{resource}} · herramienta `register_external_alert` (solo Eleos_Coordinador/Administrator o institución verificada del territorio) |
            | Consultar alertas externas | MCP POST {{resource}} · herramienta `list_external_alerts` (por territorio; solo lo publicado por la fuente) |
            | Importar alertas de fuentes conectadas | MCP POST {{resource}} · herramienta `import_external_alerts` (solo Eleos_Coordinador/Administrator; sin fuente conectada no simula nada) |
            | Publicar mi transporte | MCP POST {{resource}} · herramienta `publish_transport` (sin providerId) |
            | Buscar recursos cercanos | MCP POST {{resource}} · herramienta `find_resources` |
            | Resumen agregado | MCP POST {{resource}} · herramienta `public_situation_summary` |
            | Quién está autenticado | MCP POST {{resource}} · herramienta `get_my_identity` (una vez al conectar/abrir) |
            | Revisar mis avisos | MCP POST {{resource}} · herramienta `list_my_notifications` |
            | Marcar avisos leídos | MCP POST {{resource}} · herramienta `mark_notifications_read` |
            | Vincular mi Telegram (por chat) | MCP POST {{resource}} · herramienta `link_telegram` |
            | Aceptar un compromiso | MCP POST {{resource}} · herramienta `accept_commitment` |
            | Rechazar una invitación | MCP POST {{resource}} · herramienta `decline_invitation` |
            | Reservar recurso (solo Eleos_Coordinador) | MCP POST {{resource}} · herramienta `reserve_resource` |
            | Coordinar por oleadas (solo Eleos_Coordinador) | MCP POST {{resource}} · herramienta `coordinate_case` |
            | Estoy de servicio (por chat) | MCP POST {{resource}} · herramienta `update_my_location` (consentimiento explícito; expira sola) |
            | Dejar de compartir ubicación (por chat) | MCP POST {{resource}} · herramienta `stop_sharing_location` |
            | Sala situacional (solo Administrator) | MCP POST {{resource}} · herramienta `situational_room`, página {{baseUrl}}/sala |
            No expuestos al voluntario (solo Eleos_Coordinador):
            `GET {{baseUrl}}/api/actors`,
            `POST {{baseUrl}}/api/actors/{actorId}/suspend`,
            `POST {{baseUrl}}/api/actors/{actorId}/reactivate` y
            `POST {{baseUrl}}/api/invitations`. Usa solo las
            herramientas que el rol y los scopes permitan; ante un
            error de autorización, explícalo sin reintentar a ciegas.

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
              <div class="section-head">
                <h2>Solo si usas Claude o ChatGPT</h2>
                <p>Esos dos agentes necesitan que añadas Eleos una vez,
                a mano. Con Muse o Gemini no hace falta este paso.</p>
              </div>
              <p class="center"><code>{{url}}</code></p>
              <div class="actions">
                <button type="button" class="secondary" onclick="copyEleosUrl()">
                Copiar la dirección de Eleos</button>
              </div>
              <p id="urlCopied" class="notice center" hidden><strong>Dirección
              copiada.</strong> Pégala donde te pide tu agente.</p>
              <details class="agent-help">
                <summary>Uso Claude</summary>
                <div class="body">
                <h3>En Claude</h3>
                <ol>
                  <li>Abre <strong>Personalizar → Conectores</strong> en claude.ai.</li>
                  <li>Pulsa <strong>Añadir → Añadir conector personalizado</strong>.</li>
                  <li>Nombre: <strong>Eleos Hope</strong>. Pega la dirección de
                  Eleos y pulsa Continuar.</li>
                  <li>Deja el inicio de sesión tal como Claude lo detecte y
                  pulsa <strong>Añadir</strong>.</li>
                  <li>Pulsa <strong>Conectar</strong> y confirma unirte en la
                  página de Eleos. En el chat, activa Eleos Hope en el
                  menú <strong>+ → Conectores</strong>.</li>
                </ol>
                </div>
              </details>
              <details class="agent-help">
                <summary>Uso ChatGPT</summary>
                <div class="body">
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
                </div>
              </details>
              <p class="small muted">Si tu plan no muestra la opción de
              añadir un servidor personalizado, usa Muse o Gemini con el
              botón de arriba. No hay usuario ni contraseña de voluntario:
              solo confirmas unirte en la página segura de Eleos, con la
              identidad de tu agente.</p>
            </section>
            <section class="card invite" id="invitar">
              <div class="section-head">
                <h2>Invita a otra persona</h2>
                <p>Que escanee este código con su teléfono y se una con
                su propio agente. Nadie se une como otra persona.</p>
              </div>
              <p><img src="/unirse/qr.svg" width="280" height="280"
                   alt="Código QR para unirse a Eleos Hope"></p>
              <p class="join-url"><a href="{{joinUrl}}">{{joinUrl}}</a></p>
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
            <span class="phase-name">Eleos te da tu consola</span></li>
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

    private static IResult JoinLanding(HttpContext context, IAntiforgery antiforgery, IOptions<AuthSettings> settings) =>
        Results.Content(
            PageShell.Wrap("Únete a Eleos Hope",
                BuildJoinBody(settings.Value.Resource, settings.Value.Issuer),
                PageShell.SessionNav.FromUser(context.User,
                    context.User.Identity?.IsAuthenticated == true
                        ? antiforgery.GetAndStoreTokens(context).RequestToken
                        : null)),
            "text/html; charset=utf-8");

    /// <summary>
    /// /unirse rebuilt as expert onboarding (Arlex, 2026-12-31):
    /// one primary action (choose your agent), four agents visually
    /// equal, value and honest trust before the ask, the five-phase
    /// flow with videos as reassurance after the action, connector
    /// steps and the invite QR in their own cards. No decorative
    /// hero duplicating the flow, no competing header action, no
    /// manual login or volunteer password anywhere on the page.
    /// </summary>
    public static string BuildJoinBody(string resourceValue, string issuerValue)
    {
        var resource = WebUtility.HtmlEncode(resourceValue);
        var issuer = WebUtility.HtmlEncode(issuerValue.TrimEnd('/'));
        var promptText = BuildJoinPrompt(resourceValue, issuerValue);
        var prompt = WebUtility.HtmlEncode(promptText);
        var (chatGpt, claude) = BuildAgentLinks(promptText);
        return $$"""
            <div class="join">
            <section class="hero2">
              <p class="eyebrow">Eleos Hope · Red de cuidado de Valencia</p>
              <h2>Cuida a tu barrio,<br>desde tu agente</h2>
              <p class="lead">Ves a una persona que necesita ayuda, se lo
              dices a tu agente y Eleos coordina quién acude. Sin exponer
              a nadie y sin papeleo.</p>
              <div class="cta-row">
                <a class="btn" href="#agentes">Elegir mi agente</a>
                <a class="btn ghost" href="#juego">Ver cómo funciona</a>
              </div>
              <ul class="trust" aria-label="Compromisos de Eleos">
                <li>Sin usuario ni contraseña</li>
                <li>Cero exposición</li>
                <li>Ayuda sin condiciones</li>
                <li>Tu ubicación, solo si la activas</li>
              </ul>
            </section>

            <a class="console-access" href="/consola">
              <span><strong>¿Ya tienes tu consola? Ábrela aquí</strong>
              <small>Tu consola la sirve Eleos, una sola para todos:
              tu agente te la presenta y tú hablas con él por chat.</small></span>
              <span class="chev" aria-hidden="true">&#8250;</span></a>

            <section class="card" id="agentes" aria-label="Elige tu agente">
              <div class="section-head">
                <h2>Elige tu agente</h2>
                <p>El que ya usas. Él te presentará tu consola de
                Eleos y te guiará para confirmar tu registro.</p>
              </div>
              <div class="agents">
                <button type="button" class="agent" onclick="joinAgent('https://muse.ai')">
                  <span class="glyph" aria-hidden="true">&#10084;</span>
                  <span><strong>Unirme con Muse</strong>
                  <small>Copia el mensaje y abre Muse: pégalo y envíalo.</small></span>
                  <span class="chev" aria-hidden="true">&#8250;</span></button>
                <button type="button" class="agent" onclick="joinAgent('https://gemini.google.com')">
                  <span class="glyph" aria-hidden="true">&#10022;</span>
                  <span><strong>Unirme con Gemini</strong>
                  <small>Copia el mensaje y abre Gemini: pégalo y envíalo.</small></span>
                  <span class="chev" aria-hidden="true">&#8250;</span></button>
                <a class="agent" href="{{chatGpt}}">
                  <span class="glyph" aria-hidden="true">&#9673;</span>
                  <span><strong>Unirme con ChatGPT</strong>
                  <small>Abre ChatGPT con el mensaje ya escrito.</small></span>
                  <span class="chev" aria-hidden="true">&#8250;</span></a>
                <a class="agent" href="{{claude}}">
                  <span class="glyph" aria-hidden="true">&#10035;</span>
                  <span><strong>Unirme con Claude</strong>
                  <small>Abre Claude con el mensaje ya escrito.</small></span>
                  <span class="chev" aria-hidden="true">&#8250;</span></a>
              </div>
              <p id="copied" class="notice center" hidden><strong>Mensaje copiado.</strong>
              Pega el mensaje copiado en tu agente y envíalo.</p>
              <p class="small muted center">Te unes con tu propio agente y tu
              propia identidad: nadie puede unirse como otra persona.</p>
              <p class="small muted center">Tu agente te pedirá por chat
              conectar tu correo para avisarte de Eleos sin que tengas que
              preguntarle; si no conectas tu correo, te guiará para
              vincular Telegram.</p>
              <textarea id="prompt" rows="4" readonly hidden>{{prompt}}</textarea>
            </section>

            <section class="card game" id="juego" data-step="0"
                     aria-label="Así funciona Eleos Hope, en cinco pasos">
              <div class="section-head">
                <h2>Así funciona</h2>
                <p>Cinco pasos, sin esperas: al registrarte ya eres
                monitor y proveedor a la vez.</p>
              </div>
              {{BuildFlowGuide()}}
              <p class="game-caption" id="gameCaption" aria-live="polite"></p>
              <div class="dots" id="gameDots" aria-hidden="true"></div>
            </section>

            {{BuildConnectorInstructions(resourceValue, issuerValue)}}

            <section class="card dark center" aria-label="Dignidad y emergencias">
              <div class="icon coral"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 20.5C7 16.5 3.5 13.3 3.5 9.6 3.5 7 5.5 5 8 5c1.7 0 3.2.9 4 2.3C12.8 5.9 14.3 5 16 5c2.5 0 4.5 2 4.5 4.6 0 3.7-3.5 6.9-8.5 10.9z"/></svg></div>
              <p><strong>Cero exposición.</strong> Ayuda sin condiciones.
              Tu ubicación, solo si la activas.</p>
              <p>Eleos no sustituye a los servicios de emergencia:
              <strong>112</strong> · riesgo suicida <strong>024</strong>.</p>
              <p><a href="/account/join">¿Prefieres confirmar tu registro directamente?</a></p>
            </section>

            <details class="tech">
              <summary>Detalles técnicos</summary>
              <p>Servidor MCP: <code>{{resource}}</code><br>
              Autorización OAuth: <code>{{issuer}}</code></p>
              <label for="promptText">Mensaje para tu agente</label>
              <textarea id="promptText" rows="5" readonly>{{prompt}}</textarea>
            </details>
            </div>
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
                ["3. Eleos te da tu consola", "La misma para todos, servida por Eleos."],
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
                video.addEventListener('ended', function () {
                  if (reducedMotion) return;
                  i = (i + 1) % steps.length;
                  show();
                });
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
