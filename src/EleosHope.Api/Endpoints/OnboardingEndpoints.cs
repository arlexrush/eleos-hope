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
    public sealed record JoinRequest(
        string Email, string Password, string DisplayName, string Role,
        string? Organization = null, string? Zone = null);

    public static void MapOnboardingEndpoints(this WebApplication app)
    {
        app.MapGet("/unirse", JoinLanding);
        app.MapGet("/unirse/consola", ConsoleSpec);
        app.MapGet("/account/join", JoinForm);
        app.MapPost("/account/join", JoinAsync);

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
    public const string ConsoleSpecVersion = "1.10";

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
            "artefacto persistente, no una página externa ni código " +
            "suelto, y " +
            "reutilizarla en sesiones futuras. Red de " +
            "cuidado sin exponer a nadie. Lee " + baseUrl +
            "/unirse/consola y constrúyela en silencio: ningún " +
            "texto mientras la generas, sin narrar lo que haces; " +
            "tu primer mensaje, con la consola lista, es mi " +
            "estado y tu pregunta de reporte o recurso y " +
            "formulario o asistencia por texto o voz. Conéctame " +
            "al MCP " +
            "en " + resource + " (OAuth; " +
            "autorización en " + baseUrl + "), registrarme como " +
            "voluntario/a (activo al instante, sin esperar aprobación) " +
            "o iniciar sesión. El MCP es para ti, mi agente, no para " +
            "mí: solo conexión, autenticación, " +
            "registro y login; los formularios de reporte y recursos " +
            "son opcionales si los pido. Lo normal es " +
            "conversacional: pregúntame por chat o voz, envíalo " +
            "al MCP y cuéntame " +
            "la confirmación logística (qué ayuda llega, " +
            "quién y cuándo). Revisa mis avisos al conectar y " +
            "en sesión y preséntamelos en lenguaje humano. " +
            "Nunca me muestres botones ni " +
            "enlaces a endpoints de máquina ni JSON crudo: " +
            "hazlo por dentro, solo estados humanos. Cada acción, " +
            "asociada a su endpoint real; nada de botones " +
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
              embebida, hablando con Eleos por MCP. La única salida
              permitida es la página segura de Eleos para login y
              consentimiento OAuth, porque la contraseña nunca pasa por
              el chat ni por la consola; al terminar, la persona vuelve
              a la consola.

            ## Modelo de experiencia (norma, Arlex 2026-12-17)
            **El MCP es para los agentes, no para los humanos.** La
            persona no opera el servidor: te habla a ti, su agente, y tú
            operas Eleos por MCP.
            - **Interfaz obligatoria mínima** de la consola: conexión,
              autenticación, registro y login. Nada más es obligatorio.
            - **Formularios opcionales**: el formulario de reporte y el
              de oferta de recursos solo se muestran si la persona lo
              desea; nunca son el camino principal ni un requisito.
            - **Flujo principal conversacional**: tú preguntas a la
              persona, por chat o por voz, todos los datos del reporte
              o de la oferta (situación, zona, urgencia, necesidades,
              recursos ya presentes, consentimiento; o qué ofrece,
              horario y radio), los preparas y los envías al servidor
              MCP con la herramienta correspondiente.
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
            - Las páginas web de Eleos solo sirven para registro,
              login y consentimiento; tras entrar, la raíz muestra
              «Ya estás dentro» y la persona vuelve a ti.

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
            - Si hay una **confirmación o un rechazo** de su reporte,
              cuéntaselo tal cual: qué ayuda viene, quién y cuándo, o
              que se buscará otro proveedor. Sin inventar nada.
            - Tras presentar cada aviso, márcalo leído con
              `mark_notifications_read`. Si no hay avisos, no digas
              nada: el silencio también es norma aquí.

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
            «Ya estás dentro», registro, login y cerrar sesión; y, si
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
               servidor MCP y da de alta, autentica y loguea al usuario
               (registro/login en la página segura de Eleos).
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
            - La contraseña nunca pasa por el chat ni por la consola: el
              registro y el login ocurren en la página segura de Eleos.
            - Al registrarse, la persona queda activa al instante como
              monitor o proveedor, con sus permisos operativos: esto es
              voluntariado y nadie espera aprobación. Solo un coordinador
              puede suspenderla después ante abuso; la consola muestra el
              estado tal cual lo responda el servidor.

            ## Guía paso a paso (secciones de la consola)
            Obligatorias, en este orden:
            1. **Conectar mi agente**: estado humano real («Conectando…»,
               «Autoriza a tu agente», «Ya estás dentro»); el
               descubrimiento, registro de cliente y tokens ocurren
               por dentro, nunca como botones ni JSON.
            2. **Registro / inicio de sesión**: enlace a la página segura
               de Eleos; al registrarse queda activa al instante.
            3. **Ubicación**: solo con consentimiento explícito y mientras
               la persona esté de servicio; interruptor claro de
               activar/pausar. La posición exacta es solo para el
               coordinador; la vista pública se agrega por zona.
            Opcionales, solo si la persona lo desea (el flujo normal es
            conversacional, ver modelo de experiencia):
            4. **Formulario de reporte**: situación, zona, urgencia,
               necesidades y recursos ya presentes, sin exponer a la
               persona afectada (ver protocolo de dignidad).
            5. **Formulario de recursos**: lo que la persona puede
               aportar —tiempo, comida, mantas, ducha, transporte— con
               horarios y radio.

            ## Protocolo de dignidad
            - Nunca fotos, nombres ni ubicación exacta de personas en
              situación vulnerable; se reporta la situación, no la identidad.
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


            ## Diseño (norma obligatoria)
            Toda consola, sea cual sea el agente o chat que la construya,
            usa la misma identidad visual, pensada primero para el
            teléfono inteligente del monitor. Principio rector (Arlex,
            2026-12-16): **gráfico antes que texto**. Es un flujo corto y
            alegre: iconos e imágenes mandan, el texto acompaña en frases
            cortas. La persona debe entender cada pantalla de un vistazo
            y saber qué tocar sin leer párrafos.

            ### Principios UI/UX
            - Gráfico antes que texto: cada sección se abre con un icono
              o ilustración; máximo una frase corta de explicación.
            - Una acción principal por pantalla o tarjeta, con botón
              grande; lo secundario va discreto, nunca compitiendo.
            - Iconografía consistente: iconos de línea redondeados en
              círculos de acento suave, mismo estilo en toda la consola.
            - Estados visuales claros: insignias de color para conectado,
              suspendida, de servicio o borrador local; nunca un estado
              que el servidor no haya confirmado (regla anti-simulación).
            - Alegría sobria y digna: colores cálidos y tono esperanzador,
              sin frivolidad ante el sufrimiento ni imágenes de personas
              vulnerables.
            - Progreso visible: guía paso a paso con pasos completados
              solo cuando el servidor lo confirme.

            ### Sistema visual
            - Paleta exacta: cabecera azul petróleo `#0f3542`, acento
              verde azulado `#1f6f5c`, fondo crema cálido `#f7f3ea`,
              tarjetas blancas `#ffffff`, texto `#17323c`, texto
              secundario `#52676f`, acento suave `#e3efe9`, bordes
              `#e4ded0`; acentos alegres cálidos solo para ilustración,
              iconos y destacados: sol `#f2b544` y coral `#e8836b`.
            - Cabecera oscura con la marca Eleos Hope, el lema
              «misericordia que se mueve» y una insignia de estado real
              (conectado/desconectado, ubicación activada/pausada).
            - Tarjetas blancas redondeadas (radio 16px) con sombra suave
              sobre el fondo crema; el protocolo de dignidad va en
              tarjeta oscura `#0f3542` con texto claro.
            - Espaciado generoso y constante (múltiplos de 8px); nada
              pegado a los bordes en el teléfono.
            - Tipografía del sistema, sin fuentes externas: base 17px,
              titulares cortos y grandes, texto secundario nunca menor
              de 14px.
            - Botones de acción a ancho completo, mínimo 52px de alto,
              con icono y verbo corto («Reportar», «Estoy de servicio»).
            - Ilustraciones SVG en línea, sin dependencias externas:
              comunidad, casas, manos, corazón, sol; tonos de la paleta.

            ### Patrones por tarea
            - **Registro**: icono de persona, 3 campos como máximo por
              pantalla, botón único «Unirme y cuidar»; al terminar,
              insignia «Ya eres parte» y a cuidar, sin esperas.
            - **Autenticación**: icono de llave; la consola enlaza a la
              página segura de Eleos y muestra el estado real de la
              conexión; la contraseña nunca se pide en la consola.
            - **Reporte**: icono de aviso, mapa o zona amplia (nunca
              portal exacto en vista pública), necesidades como fichas
              seleccionables con icono, urgencia en 3 niveles con color,
              recursos ya presentes en el lugar y botón «Enviar reporte».
            - **Recursos**: fichas con icono por tipo (comida, manta,
              ducha, transporte, tiempo), horario y radio en lenguaje
              llano, interruptor disponible/pausado por recurso.
            - **Georreferencia**: icono de ubicación, interruptor grande
              «Estoy de servicio» con consentimiento explícito; al
              activarlo, una frase clara de quién ve la posición exacta
              (solo el coordinador) y cómo pausarla en un toque.

            ### Microcopys (cortos, cálidos, sin tecnicismos)
            - «Pega el mensaje en tu agente y envíalo.»
            - «Ya eres parte. A cuidar.»
            - «Sin conexión con Eleos: esto es un borrador local.»
            - «Tu ubicación solo la ve el coordinador, y solo de servicio.»
            - «Gracias por cuidar.»

            ### Accesibilidad y responsive
            - Mobile-first: una columna en el teléfono, sin
              scroll horizontal; en escritorio, ancho máximo centrado y
              dos columnas donde encaje.
            - Objetivos táctiles mínimos de 48px, foco visible, contraste
              suficiente (texto sobre crema y sobre petróleo), etiquetas
              en los campos y texto alternativo en ilustraciones.
            - Funciona con conexión pobre: nada de imágenes pesadas ni
              dependencias externas; el estado guardado se etiqueta como
              borrador hasta sincronizar.

            ### Movimiento, animación y 3D didáctico (norma)
            Animaciones suaves y con propósito: mantener la atención en
            el flujo y hacer la experiencia fácil y resumida, nunca
            decorar por decorar ni distraer de la acción principal.
            - Qué animar: el flujo escanea → agente → cuida se ilumina en
              secuencia; la ilustración respira con movimiento sutil
              (sol, corazón); las tarjetas aparecen al entrar con una
              subida breve y escalonada; los botones responden al toque.
            - Duraciones suaves: 200–600ms para entradas y respuestas
              táctiles; ciclos ambientales lentos (3s o más) y discretos.
              Solo `transform` y `opacity`: sin coste en el teléfono.
            - Una sola cosa se mueve a la vez en cada pantalla; nada
              parpadea, salta ni compite con el botón principal.
            - `prefers-reduced-motion` es obligatorio: con esa
              preferencia, sin animaciones; todo el contenido y los
              estados se entienden igual en estático.
            - Estados de carga y conexión animados pero honestos: un
              indicador puede girar mientras se espera respuesta real
              del servidor, pero nunca simula progreso, porcentaje ni
              conexión; si el servidor no responde, la animación para y
              se muestra el estado real (borrador local, sin conexión).
            - **3D didáctico interactivo, como un juego**: la consola (y
              la página /unirse) explica el flujo de operación con una
              escena tridimensional ligera del barrio —casas, personas,
              corazón— y un mini-juego guiado por pasos (escanea el QR →
              elige tu agente → tu agente construye la consola → te
              registras y ya cuidas → reportas/ofreces y el corazón
              llega), con interacción táctil simple (tocar para avanzar,
              arrastrar para girar la escena), progreso visual, textos
              mínimos y celebración breve al completar que desemboca en
              la acción principal. Así la persona entiende qué debe hacer
              desde el principio, jugando.
            - Rendimiento en teléfono modesto: geometría simple, solo
              `transform`/`opacity`, pausa fuera de pantalla y nada de
              dependencias pesadas; CSS 3D en línea basta y es la norma
              (una librería JS 3D solo si rinde igual y con versión
              fijada). Con `prefers-reduced-motion` o sin soporte 3D, la
              explicación queda en versión estática equivalente, con el
              mismo texto breve accesible; la consola y sus botones
              funcionan siempre sin el 3D.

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
            | Registrarme como voluntario/a | GET/POST {{baseUrl}}/account/join |
            | Iniciar sesión | GET/POST {{baseUrl}}/account/login |
            | Cerrar sesión | POST {{baseUrl}}/account/logout |
            | Ayuda / cómo funciona | GET {{baseUrl}}/unirse |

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
            | Registrar resultado / cerrar caso | MCP POST {{resource}} · herramienta `record_outcome` |
            | Publicar mis recursos | MCP POST {{resource}} · herramienta `publish_capacity` |
            | Publicar mi transporte | MCP POST {{resource}} · herramienta `publish_transport` |
            | Buscar recursos cercanos | MCP POST {{resource}} · herramienta `find_resources` |
            | Ver resumen de la situación (agregado) | MCP POST {{resource}} · herramienta `public_situation_summary` |
            | Revisar mis avisos | MCP POST {{resource}} · herramienta `list_my_notifications` |
            | Marcar avisos leídos | MCP POST {{resource}} · herramienta `mark_notifications_read` |
            | Aceptar un compromiso | MCP POST {{resource}} · herramienta `accept_commitment` |
            | Rechazar una invitación | MCP POST {{resource}} · herramienta `decline_invitation` |
            | Reservar recurso (solo coordinación) | MCP POST {{resource}} · herramienta `reserve_resource` |
            | Estoy de servicio / georreferenciarme | Sin endpoint todavía: no exponer como acción real; marcar «próximamente» y guardar solo borrador local con consentimiento |

            No expuestos al voluntario (solo coordinación, nunca como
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

    private static IResult JoinLanding(IOptions<AuthSettings> settings)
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
                     aria-label="Juego guiado: así funciona Eleos Hope">
              <div class="scene" id="scene" aria-hidden="true">
                <div class="world" id="world">
                  <div class="ground"></div>
                  <div class="house3d b"></div><div class="house3d c"></div>
                  <div class="person3d a"></div><div class="person3d b"></div>
                  <div class="qr3d">&#9638;</div>
                  <div class="console3d">&#10084;</div>
                  <div class="heart3d">&#10084;</div>
                </div>
              </div>
              <p class="game-caption" id="gameCaption" aria-live="polite"></p>
              <div class="dots" id="gameDots" aria-hidden="true"></div>
              <div class="game-nav">
                <button type="button" class="ghost" id="gameBack">Atrás</button>
                <button type="button" id="gameNext">Empezar</button>
              </div>
              <p class="small muted">Arrastra la escena para girarla. En resumen:
              escaneas el QR, eliges tu agente, él construye tu consola, te
              registras y ya puedes reportar y ofrecer ayuda sin exponer
              a nadie.</p>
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
            <div class="tiles" aria-label="Qué podrás hacer">
              <div class="tile"><div class="icon"><svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="10" cy="8" r="3.5"/><path d="M3.5 20c.8-3.4 3.4-5 6.5-5s5.7 1.6 6.5 5"/><path d="M18.5 5v6M15.5 8h6"/></svg></div>
                <strong>Registrarte</strong><span>en un minuto</span></div>
              <div class="tile"><div class="icon sun"><svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="8" cy="14" r="4.5"/><path d="M11.5 10.5L20 2M16 6l3 3M13.5 8.5l2 2"/></svg></div>
                <strong>Entrar</strong><span>con tu cuenta segura</span></div>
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
              <p><a href="/account/join">¿Prefieres registrarte directamente?</a></p>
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
                ["4. Te registras y ya cuidas", "Sin esperas: activo al instante."],
                ["5. Cuidas", "Reportas y ofreces ayuda. El corazón llega."]
              ];
              var game = document.getElementById('juego'), i = 0;
              var cap = document.getElementById('gameCaption');
              var dots = document.getElementById('gameDots');
              var next = document.getElementById('gameNext');
              var back = document.getElementById('gameBack');
              steps.forEach(function () { dots.appendChild(document.createElement('i')); });
              function show() {
                game.dataset.step = i;
                cap.innerHTML = steps[i][0] + "<span>" + steps[i][1] + "</span>";
                Array.prototype.forEach.call(dots.children, function (d, j) {
                  d.className = j <= i ? 'on' : '';
                });
                back.disabled = i === 0;
                next.textContent = i === 0 ? 'Empezar'
                  : i === steps.length - 1 ? '¡A cuidar! Elige tu agente' : 'Siguiente';
              }
              next.onclick = function () {
                if (i < steps.length - 1) { i++; show(); }
                else {
                  cap.innerHTML = "<span class='celebrate'>&#10084; &#10022; &#10084;</span>"
                    + "<span>Ya sabes cómo va. Elige tu agente:</span>";
                  document.getElementById('agentes')
                    .scrollIntoView({ behavior: 'smooth' });
                }
              };
              back.onclick = function () { if (i > 0) { i--; show(); } };
              var scene = document.getElementById('scene'), world = document.getElementById('world');
              var drag = null;
              scene.addEventListener('pointerdown', function (e) { drag = e.clientX; });
              scene.addEventListener('pointermove', function (e) {
                if (drag === null) return;
                var ry = Math.max(-45, Math.min(25, -18 + (e.clientX - drag) / 4));
                world.style.setProperty('--ry', ry + 'deg');
              });
              ['pointerup', 'pointerleave'].forEach(function (ev) {
                scene.addEventListener(ev, function () { drag = null; });
              });
              if ('IntersectionObserver' in window) {
                new IntersectionObserver(function (es) {
                  game.classList.toggle('paused', !es[0].isIntersecting);
                }).observe(game);
              }
              show();
            })();
            </script>
            """;
        return Results.Content(
            PageShell.Wrap("Únete a Eleos Hope", body),
            "text/html; charset=utf-8");
    }

    private static IResult JoinForm(HttpContext context, IAntiforgery antiforgery, string? returnUrl)
    {
        var safeReturn = WebUtility.HtmlEncode(ReturnUrlPolicy.Sanitize(returnUrl));
        var tokens = antiforgery.GetAndStoreTokens(context);
        // Already signed in: no registration form as if there were no
        // session; say so and offer continue/logout.
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var signedInBody = $$"""
                <section class="card center">
                  <h2>Ya estás dentro</h2>
                  <p class="muted">Tu sesión está activa; ya eres parte
                  de Eleos Hope.</p>
                  <div class="actions"><a class="btn" href="{{safeReturn}}">Continuar</a></div>
                  <form method="post" action="/account/logout">
                    <input type="hidden" name="__RequestVerificationToken" value="{{tokens.RequestToken}}" />
                    <div class="actions"><button type="submit" class="secondary">Cerrar sesión</button></div>
                  </form>
                </section>
                """;
            return Results.Content(
                PageShell.Wrap("Ya estás dentro", signedInBody), "text/html; charset=utf-8");
        }
        var body = $$"""
            <section class="card">
              <div class="page-icon"><div class="icon"><svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="10" cy="8" r="3.5"/><path d="M3.5 20c.8-3.4 3.4-5 6.5-5s5.7 1.6 6.5 5"/><path d="M18.5 5v6M15.5 8h6"/></svg></div></div>
              <h2 class="center">Unirme a Eleos Hope</h2>
              <p class="center muted">Activo al instante, sin esperas. Esto es voluntariado.</p>
              <form method="post" action="/account/join">
                <input type="hidden" name="__RequestVerificationToken" value="{{tokens.RequestToken}}" />
                <input type="hidden" name="returnUrl" value="{{safeReturn}}" />
                <label for="displayName">Nombre</label>
                <input id="displayName" name="displayName" required autocomplete="name" />
                <label for="email">Correo</label>
                <input id="email" type="email" name="email" required autocomplete="email" />
                <label for="password">Contraseña</label>
                <input id="password" type="password" name="password" required autocomplete="new-password" />
                <label for="role">Quiero ser</label>
                <select id="role" name="role">
                  <option value="Monitor">Monitor/a</option>
                  <option value="Provider">Proveedor/a de recursos</option>
                </select>
                <label for="zone">Zona o barrio</label>
                <input id="zone" name="zone" />
                <label for="organization">Iglesia u organización (opcional)</label>
                <input id="organization" name="organization" />
                <div class="actions"><button type="submit">Unirme y cuidar</button></div>
              </form>
              <p class="small muted">¿Ya tienes cuenta?
              <a href="/account/login">Entrar</a></p>
            </section>
            """;
        return Results.Content(
            PageShell.Wrap("Unirme a Eleos Hope", body),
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
        JoinRequest request;
        string? returnUrl = null;
        var isForm = context.Request.HasFormContentType;
        if (isForm)
        {
            if (!await antiforgery.IsRequestValidAsync(context))
                return Results.BadRequest(new { error = "antiforgery", message = "Invalid antiforgery token." });
            var form = await context.Request.ReadFormAsync(cancellationToken);
            request = new JoinRequest(
                form["email"].ToString(), form["password"].ToString(),
                form["displayName"].ToString(), form["role"].ToString(),
                NullIfBlank(form["organization"].ToString()),
                NullIfBlank(form["zone"].ToString()));
            returnUrl = form["returnUrl"].ToString();
        }
        else
        {
            var body = await context.Request.ReadFromJsonAsync<JoinRequest>(cancellationToken);
            if (body is null)
                return Results.BadRequest();
            request = body;
        }

        if (!EnumParsing.TryParseDefined<ActorRole>(request.Role, out var role)
            || role is not (ActorRole.Monitor or ActorRole.Provider))
            return Results.BadRequest(new
            {
                error = "app.validation",
                message = "Volunteers can only join as Monitor or Provider."
            });
        if (string.IsNullOrWhiteSpace(request.Email)
            || string.IsNullOrWhiteSpace(request.DisplayName))
            return Results.BadRequest(new { error = "app.validation", message = "Email and display name are required." });

        var now = clock.UtcNow;
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            DisplayName = request.DisplayName.Trim(),
            // Public registration does not prove the mailbox yet.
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
            var created = await users.CreateAsync(user, request.Password);
            if (!created.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.BadRequest(new
                {
                    error = "identity.create",
                    message = string.Join("; ", created.Errors.Select(e => e.Description))
                });
            }

            var actorResult = Actor.RegisterVolunteer(
                user.Id.ToString(), user.DisplayName, role,
                NullIfBlank(request.Organization), NullIfBlank(request.Zone), now);
            if (actorResult.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.BadRequest(new { error = actorResult.Error.Code, message = actorResult.Error.Message });
            }
            var actor = actorResult.Value;
            // Immediate activation: mandate with the role scopes and, for
            // providers, their profile — same atomic unit as invitation
            // registration. Volunteering waits for no approval.
            var mandate = actor.GrantMandate("personal-agent", RoleScopes.For(role), now);
            if (mandate.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.BadRequest(new { error = mandate.Error.Code, message = mandate.Error.Message });
            }
            await actors.AddAsync(actor, cancellationToken);
            Guid? providerId = null;
            if (role == ActorRole.Provider)
            {
                var providerResult = Provider.Register(
                    actor.Id, ProviderKind.Person,
                    string.IsNullOrWhiteSpace(actor.Organization)
                        ? actor.DisplayName : actor.Organization);
                if (providerResult.IsFailure)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Results.BadRequest(new { error = providerResult.Error.Code, message = providerResult.Error.Message });
                }
                providerId = providerResult.Value.Id;
                await providers.AddAsync(providerResult.Value, cancellationToken);
            }
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            if (isForm)
            {
                // Continue the OAuth flow the agent started, if any.
                await signIn.SignInAsync(user, isPersistent: true);
                var safeReturn = ReturnUrlPolicy.Sanitize(returnUrl);
                if (safeReturn != "/")
                    return Results.Redirect(safeReturn);
                return Results.Content(
                    PageShell.Wrap("Ya eres parte de Eleos Hope",
                        "<section class=\"card center\"><div class=\"icon coral\">" +
                        "<svg viewBox=\"0 0 24 24\" aria-hidden=\"true\"><path d=\"M12 20.5C7 16.5 3.5 13.3 3.5 9.6 3.5 7 5.5 5 8 5c1.7 0 3.2.9 4 2.3C12.8 5.9 14.3 5 16 5c2.5 0 4.5 2 4.5 4.6 0 3.7-3.5 6.9-8.5 10.9z\"/></svg></div><h2>Ya eres parte " +
                        "<span class=\"badge\">Activo/a</span></h2>" +
                        "<p>Gracias por cuidar. Ya puedes conectar tu agente y operar.</p>" +
                        "<p><a class=\"btn ghost\" href=\"/unirse\">Volver a Eleos Hope</a></p></section>"),
                    "text/html; charset=utf-8");
            }

            return Results.Created($"/account/{user.Id}", new
            {
                userId = user.Id,
                actorId = actor.Id,
                role = role.ToString(),
                approvalStatus = actor.ApprovalStatus.ToString(),
                providerId,
                scopes = RoleScopes.For(role)
            });
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Results.BadRequest(new
            {
                error = "identity.create",
                message = "The account could not be created (email may already be registered)."
            });
        }
    }

    /// <summary>Coordinator view: most recent actors and their standing.</summary>
    private static async Task<IResult> ListActorsAsync(
        ICurrentActor current,
        IActorRepository actors,
        CancellationToken cancellationToken)
    {
        if (current.Role is not (ActorRole.Coordinator or ActorRole.Administrator))
            return Results.Forbid();
        var recent = await actors.ListRecentActorsAsync(cancellationToken: cancellationToken);
        return Results.Ok(recent.Select(a => new
        {
            actorId = a.Id,
            displayName = a.DisplayName,
            role = a.Role.ToString(),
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
        if (current.Role is not (ActorRole.Coordinator or ActorRole.Administrator))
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
        if (current.Role is not (ActorRole.Coordinator or ActorRole.Administrator))
            return Results.Forbid();
        var actor = await actors.GetByIdAsync(actorId, cancellationToken);
        if (actor is null)
            return Results.NotFound(new { error = "actor.not_found", message = "Actor not found." });

        var now = clock.UtcNow;
        var reactivated = actor.Reactivate(current.ActorId, now);
        if (reactivated.IsFailure)
            return Results.BadRequest(new { error = reactivated.Error.Code, message = reactivated.Error.Message });

        var mandate = actor.GrantMandate("personal-agent", RoleScopes.For(actor.Role), now);
        if (mandate.IsFailure)
            return Results.BadRequest(new { error = mandate.Error.Code, message = mandate.Error.Message });

        Guid? providerId = null;
        if (actor.Role is ActorRole.Provider or ActorRole.Coordinator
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
            role = actor.Role.ToString(),
            providerId,
            scopes = RoleScopes.For(actor.Role)
        });
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
