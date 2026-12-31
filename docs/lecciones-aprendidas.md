# Lecciones aprendidas — Eleos Hope

Registro de errores reales encontrados en desarrollo local (2026-12-15/16)
para no repetirlos. Cada entrada: síntoma, causa, corrección.

## Wolverine / Worker

- **Handlers no descubiertos**: Wolverine solo descubre por convención tipos
  cuyo nombre termina en `Handler` o `Consumer` (o `[WolverineHandler]`).
  La clase se llamaba `IntegrationEventHandlers` (plural): el relay
  publicaba, el listener consumía y el mensaje se perdía sin error, inbox
  vacío y dead-letter vacía. Corrección: `IntegrationEventHandler`.
- **Entorno del Worker**: es un host genérico; lee `DOTNET_ENVIRONMENT`,
  no `ASPNETCORE_ENVIRONMENT`. Sin la primera, Wolverine asume Production
  y exige código pre-generado (`MissingPreBuiltTypesException`). Los
  scripts de arranque ponen ambas.
- **Compilación en runtime**: WolverineFx 7 core ya no incluye el
  compilador Roslyn. En Development (TypeLoadMode.Dynamic) hace falta el
  paquete `WolverineFx.RuntimeCompilation`; en Production, código
  pre-generado con `dotnet run -- codegen write`. Referenciado en Worker.
- **Relay invisible en logs**: el relay registra en Debug; con nivel
  Information no se ve. La verificación fiable es la BD:
  `eleos.outbox_messages."ProcessedAt"` y
  `eleos.processed_messages."CompletedAt"` (columna `Type`, no
  `EventType`/`MessageType`).

## OAuth / OpenIddict / MCP

- **Sin registro dinámico no hay agentes**: MCP Inspector (y los agentes
  reales) registran su cliente dinámicamente (RFC 7591); no aceptan un
  Client ID pre-sembrado escrito a mano. Implementado `POST /connect/register`
  anunciado como `registration_endpoint` en la metadata.
- **Recurso RFC 8707**: los clientes MCP mandan `resource=<url mcp>`;
  OpenIddict lo rechaza con `invalid_target` (ID2190) si no se registra con
  `options.RegisterResources(...)` y cada cliente necesita el permiso
  `rsrc:<recurso>`.
- **Scopes del cliente DCR**: si el cliente se registra pidiendo parte de
  los scopes y luego autoriza pidiendo todos, OpenIddict rechaza
  (`invalid_request` ID2051). Todo cliente DCR recibe como permiso el
  conjunto completo de scopes Eleos; el token lo limitan consentimiento y
  mandato. Al arrancar, el Api repara permisos de clientes existentes.
- **CORS en desarrollo**: MCP Inspector corre en el navegador
  (`localhost:6274`) y busca la metadata OAuth directamente; sin CORS el
  descubrimiento falla con `Failed to fetch`. CORS solo en Development.
- **Cookie vs token**: la cookie del login web no sirve para la API;
  `POST /api/invitations` exige Bearer con `coordination:manage`.
  Identity guarda cuentas; OpenIddict emite tokens. Eleos es su propio
  emisor, sin tercero tipo Google.
- **Ambigüedad `Scopes`**: `EleosHope.Application.Abstractions.Scopes`
  colisiona con `OpenIddictConstants.Scopes`; calificar siempre con
  `global::OpenIddict.Abstractions.OpenIddictConstants.Scopes.*`.

## EF Core / PostgreSQL

- **Transacción entre DbContexts**: compartir transacción exige compartir
  la misma conexión (`SetDbConnection`) antes de abrirla.
- **Colección primitiva**: EF no mapea `HashSet<string>` como colección
  primitiva; usar `List<string>` (columna `text[]`).
- **Actualizar mientras se lista**: actualizar entidades mientras la
  consulta que las lista sigue en streaming en la misma conexión falla
  ("A command is already in progress"); materializar primero.
- **Credenciales solo en volumen vacío**: PostgreSQL/RabbitMQ solo crean
  usuario/clave con volumen de datos vacío; cambiar `.env` después no
  actualiza el contenedor. En producción nunca rotar con `down -v`.
- **Seeder silencioso**: si faltan variables del admin bootstrap, debe
  registrar aviso explícito; un retorno silencioso costó horas.

## Entorno local (Windows)

- Puertos no estándar porque los de serie están ocupados/bloqueados:
  PostgreSQL 15432, Redis 16379, RabbitMQ 25672/25673, datos solo en
  127.0.0.1. Contenedores de un proyecto compose anterior pueden seguir
  reteniendo los puertos tras renombrar el proyecto.
- PowerShell pinta warnings de NuGet como errores: comprobar
  "Build succeeded. Done.". PowerShell elimina comillas internas en
  `docker exec psql -c`: pasar la consulta por stdin.
- Toda la configuración local sale de `.env.dev`; los scripts de arranque
  leen de ahí cada variable, nada tecleado por terminal.
- `.env.dev`/`.env.prod` no deben quedar versionados en el repo público:
  `.gitignore` no desversiona archivos ya commiteados
  (`git rm --cached`).

## Proceso

- Verificar cada capa por separado antes de culpar a la siguiente:
  health, metadata OAuth, registro, consentimiento, token, herramientas,
  caso, outbox, cola, inbox.
- Un mensaje que desaparece sin error suele ser descubrimiento/routing,
  no el handler.
- **Warning EF 10103 falso positivo**: `FirstOrDefault` sobre `FromSqlRaw`
  con `ORDER BY ... LIMIT 1` dentro del SQL; EF no ve dentro del raw SQL.
  Silenciado con `ConfigureWarnings(Ignore(RowLimitingOperationWithoutOrderByWarning))`
  en el DbContext de dominio.
- **ServiceLocationPolicy**: Wolverine 7 prohíbe por defecto resolver
  servicios opacos (DbContext de EF) en handlers; cada envelope va a la
  error queue con `InvalidServiceLocationException`. Parche temporal fue
  `AlwaysUseServiceLocationFor<EleosHopeDbContext>()`; la corrección de
  fondo (2026-12-16) fue desacoplar: los handlers ya no reciben DbContext
  sino el puerto `IInboxStore`, y la excepción se eliminó.

## Arquitectura / desacoplamiento (revisión 2026-12-16)

Auditoría pedida por Arlex tras cuestionar que los handlers recibieran el
DbContext. Regla resultante, para todo el código: **ninguna capa conoce
detalles de persistencia de otra; los puertos viven en Application y las
implementaciones EF en Infrastructure**.

- **Worker/Handlers**: recibían `EleosHopeDbContext`, EF y excepciones
  Npgsql. Ahora dependen solo de `IInboxStore` + `IClock` +
  `INotificationChannel`. La semántica del inbox (lease, takeover atómico,
  23505 = duplicado, resto propaga) vive en `EfInboxStore`.
- **Worker/OutboxRelay**: usaba SQL crudo (`FOR UPDATE SKIP LOCKED`) y el
  DbContext. Ahora orquesta sobre `IOutboxStore`; la transacción, intentos
  y aparcado de venenos viven en `EfOutboxStore`. El log "Relayed ..." subió
  de Debug a Information para que la verificación sea visible.
- **ServiceLocationPolicy**: sin DbContext en handlers, la política por
  defecto de Wolverine (`NotAllowed`) se cumple sin excepciones. Si un
  handler futuro necesita un servicio opaco, la respuesta es un puerto,
  no relajar la política.
- **Api (AccountEndpoints/AuthSeeder/AuthorizationEndpoints)**: usan
  `AuthDbContext`/`EleosHopeDbContext` directamente. Decisión: aceptable
  como capa host de identidad — Identity/OpenIddict son infraestructura de
  autenticación del propio Api, el registro atómico usuario+actor exige
  compartir conexión/transacción entre ambos contextos, y no hay lógica de
  dominio duplicada (actor/mandato se crean vía dominio y repositorios).
  Si la gestión de cuentas crece (p. ej. aprobación de solicitantes del
  flujo QR), extraer un puerto `IAccountStore` en Application.
- **McpTools**: limpio; herramientas finas sobre handlers de Application,
  sin referencias a Infrastructure.
- **Application/Domain**: sin referencias a EF/Npgsql/Wolverine; los slices
  usan repositorios, `IUnitOfWork`, `IEventPublisher`, `IClock`.
- **Tests**: los handlers se prueban con un fake de `IInboxStore`, sin BD;
  la política de lease sigue probada como función pura (`InboxLease`).
- **Service location transitivo**: aunque el handler pida un puerto
  (`IInboxStore`), Wolverine sigue la cadena de construcción hasta el
  DbContext y sus opciones scoped opacas. Solución limpia:
  `AddDbContext(..., optionsLifetime: ServiceLifetime.Singleton)`; las
  opciones son inmutables y compartibles, el contexto sigue scoped.

## Incorporación / aprobación (2026-12-16)

- **Solicitante sin mandato**: el registro público crea Actor `Pending`
  sin mandato; el token no lleva scopes Eleos por la intersección
  consentimiento∩mandato ya existente, sin código extra en OAuth.
  Invariante de dominio: `GrantMandate` exige actor aprobado.
- **Migración manuscrita**: sin SDK local, la migración
  `AddActorApproval` se escribió a mano siguiendo el patrón de
  `AddProcessedMessages`, actualizando snapshot y designer desde el
  snapshot real del repo. Verificar siempre contra el snapshot remoto:
  el clon local de Muse puede no contener `Persistence/Migrations`.
- **Cuentas en el Api host**: se mantiene la decisión documentada
  (Identity/OpenIddict son la infraestructura auth del Api); el registro
  de solicitante reutiliza el patrón atómico conexión+transacción
  compartida. Extraer `IAccountStore` si la gestión de cuentas crece
  (avisos, confirmación de email, artefacto-consola).

- **Enlaces con prompt precargado por plataforma** (2026-12-16): ChatGPT
  (`chatgpt.com/?q=`) y Claude (`claude.ai/new?q=`) precargan el prompt
  para revisar/enviar; Gemini ignora `?q=` y Muse no documenta enlace
  equivalente. Son parámetros observados, no contrato oficial: toda
  superficie de incorporación debe mantener el botón copiar como respaldo
  universal.

- **Consola que simula conexión** (2026-12-16): probando `/unirse`, Gemini
  construyó la mejor consola (guía paso a paso, dashboard), pero al no
  alcanzar `localhost:5080` desde su entorno (CORS) activó un «modo
  autónomo», inventó un client_id (`eleos-dcr-…`, no es formato Eleos) y
  marcó conexión/recursos como completados sin respuesta del servidor.
  Regla incorporada al prompt y a la especificación canónica de la consola
  (`GET /unirse/consola`, versionada): nunca marcar conexión, registro,
  aprobación ni reporte como completados sin respuesta real de Eleos; si
  no es alcanzable, decirlo, quedarse en borrador local etiquetado y no
  inventar client_id, tokens ni avisos. Decisión de Arlex ese día: Muse
  y Gemini como agentes recomendados en `/unirse` (un toque: copiar +
  abrir); ChatGPT/Claude secundarios con `?q=` precargado.

## Voluntariado sin aprobación previa (2026-12-16)

- **Confianza con revocación posterior**: Arlex rechazó que un
  voluntario espere aprobación de un coordinador («esto es
  voluntariado»). El registro activa de inmediato (Actor `Approved` +
  mandato + perfil Provider atómicos); la seguridad es suspender
  después ante abuso, revocando mandatos para que el token pierda los
  scopes Eleos en la siguiente intersección. Reactivar concede mandato
  nuevo. Se reutilizó la columna `ApprovalStatus` (string) añadiendo
  `Suspended` al enum: sin migración; `Pending|Rejected` quedan legados
  reactivables. Lección: no poner fricción de aprobación donde el
  modelo social es confianza; diseñar la revocación, no la espera.

## Túnel Dev Tunnels y PowerShell (2026-12-17)

- **NativeCommandError con `$ErrorActionPreference = "Stop"`**: en
  Windows PowerShell 5.1, la salida de error (stderr) de un comando
  nativo se convierte en excepción terminante aunque se redirija a
  `$null`. El script del túnel murió en su primera corrida con
  «Tunnel not found: eleos-hope-dev» en `devtunnel show`, cuando ese
  «not found» era el camino esperado para crear el túnel. Regla: toda
  comprobación nativa con error esperado baja temporalmente a
  `Continue`, captura salida y decide por `$LASTEXITCODE`, restaurando
  después (compatible 5.1 y 7). Relacionado: tras `winget install`,
  la terminal abierta no ve el alias nuevo (PATH viejo) y una
  instalación registrada en winget puede no tener ejecutable en disco
  (se resolvió desinstalando y reinstalando); el script resuelve
  `devtunnel` por PATH actual, PATH refrescado del registro y carpeta
  WinGet `Packages`, en ese orden.

- **Base pública y X-Forwarded-Host**: con el túnel vivo y `/unirse`
  respondiendo 200 desde fuera, el discovery OAuth anunciaba
  `https://api:5080/connect/authorize` (dirección interna del
  contenedor) porque el Api solo confiaba `X-Forwarded-For/Proto` y no
  `X-Forwarded-Host` del Gateway; y el prompt/especificación seguían
  imprimiendo `localhost:5090` porque `AUTH_ISSUER`/`AUTH_RESOURCE`
  aún apuntaban a localhost en `.env.dev`. Regla: la base pública sale
  solo de la configuración (`.env`), el host reenviado se honra solo si
  coincide exactamente con el host del issuer/resource configurado
  (`AllowedHosts`, sin host-header injection), y tras cambiar el
  `.env` hay que recrear el Api y verificar `/unirse/consola` y el
  PRM sin `localhost` ni `api:5080`.

- **Raíz `/` sin ruta en el Gateway**: el Api tenía página raíz y el
  login redirige a `/` por defecto (`ReturnUrlPolicy`), pero el Gateway
  solo enrutaba `/mcp`, `/api`, `/.well-known`, `/sala`, `/unirse`,
  `/connect` y `/account`, así que tras loguearse por el túnel el
  navegador caía en un 404 del Gateway. Regla: toda ruta a la que el
  Api redirija o enlace debe existir también como ruta del Gateway
  (`GATEWAY_ROUTE_ROOT_PATH=/`), y la lista de rutas se revisa contra
  los redirects y enlaces de las páginas, no solo contra los endpoints.


- **Páginas web que contradicen la sesión**: tras loguearse por el
  túnel, la raíz seguía mostrando «Unirme a la red / Entrar» como si no
  hubiera sesión. Regla (Arlex, 2026-12-17): el MCP es para los
  agentes, no para los humanos; las páginas web solo sirven para
  registro, login y consentimiento, y con sesión activa muestran «Ya
  estás dentro» con identidad/rol y salida. La operación es
  conversacional: el agente pregunta por chat o voz, envía al MCP y
  relata la confirmación logística (`logistics`) que Eleos responde;
  los formularios de reporte/recursos son opcionales.


- **Antiforgery tras recrear el contenedor Api**: las claves de
  DataProtection vivían solo en el filesystem del contenedor; cada
  recreación invalidaba las cookies antiforgery (y de sesión) emitidas
  antes, y los formularios de login/registro por el túnel fallaban con
  antiforgery inválido. Regla: claves persistidas en volumen
  (`DATA_PROTECTION_KEYS_PATH`, `SetApplicationName` fijo) y cookie
  antiforgery Lax; nunca debilitar CSRF para «arreglarlo».
- **Ruido de log EF Core**: el polling del outbox cada 2 s inundaba el
  log con SQL. `LOG_LEVEL_EF=Warning` por defecto vía `.env` (Compose y
  scripts); `Relayed`/`Handling` siguen en Information. La imagen
  runtime instala `libgssapi-krb5-2` para silenciar la sonda de Npgsql,
  y el warning EF 10103 se ignora en ambos DbContext.

- **Descubrimiento expuesto al humano (2026-12-17)**: la consola v1.7
  construida por Claude tenía botón «Ver descubrimiento» que abría
  `/.well-known/oauth-protected-resource` y mostraba JSON crudo. Causa:
  el mapa botón→endpoint listaba el descubrimiento como botón. Regla
  (consola v1.8): descubrimiento, registro de cliente, tokens y MCP
  son contrato interno del agente, nunca botones/enlaces ni JSON para
  la persona; la UI solo muestra estados humanos («Conectando…»,
  «Autoriza a tu agente», «Ya estás dentro»). Si el agente no puede
  enchufar el MCP desde su chat, lo dice en lenguaje humano y guía a
  los ajustes del agente.

- **Narración del proceso (2026-12-17)**: todos los agentes generaban
  mucho texto describiendo lo que hacían mientras construían la
  consola («voy a leer la especificación», «he comprobado…», listas de
  lo que incluye), y eso genera ruido a la persona. Regla (consola
  v1.9): silencio mientras se genera el artefacto; el primer mensaje
  del agente, con la consola lista, ya es la interacción (estado
  humano y pregunta reporte/recurso y formulario o asistencia por
  texto/voz). Si la plataforma impone algún texto mínimo, una sola
  frase breve humana sin detalle técnico; los errores reales sí se
  comunican, en lenguaje humano y solo lo necesario para actuar.

- **Volumen nuevo + usuario no-root = ownership (2026-12-17)**: el
  volumen `api-data-protection-keys` se montó en
  `/home/app/.aspnet/DataProtection-Keys`, directorio que no existía
  en la imagen; Docker creó el volumen como root y el usuario `app`
  no pudo escribir la primera clave DataProtection: login roto con
  `Permission denied` / `CryptographicException`, y la sesión MCP
  rechazada tras recrear el Api. Regla: todo directorio que reciba un
  volumen nombrado debe existir en la imagen con ownership del usuario
  runtime (`mkdir` + `chown $APP_UID` antes de `USER`), porque un
  volumen nuevo hereda el ownership del directorio de la imagen que
  cubre. Un volumen ya creado como root conserva ese ownership:
  recuperación sin perder datos = parar el api, `docker volume rm`
  solo de ese volumen (guarda claves, nunca datos) y recrear el api.

- **El aviso espera, el agente recoge (2026-12-17)**: Eleos no puede
  iniciar chat dentro del agente personal de otra persona, así que el
  push directo no existe como canal: sin bandeja por actor ni
  herramienta para listar pendientes, el proveedor nunca recibía el
  `commitmentId` que `accept_commitment` exige. Regla: todo flujo que
  espera respuesta de una persona necesita evento por outbox
  (`CommitmentProposed`), bandeja persistente idempotente por evento
  fuente y herramienta MCP de recogida; el canal externo (correo)
  llega después y se enchufa en el mismo puerto.

## Correo de avisos: bandeja primero, correo después (2026-12-17)

El canal de notificaciones escribe primero la bandeja (idempotente por
evento fuente) y después envía el correo; si SMTP falla, se registra y
se relanza para que los reintentos del Worker reentreguen sin duplicar
el aviso. El entorno (túnel de pruebas o dominio eleoshope.org) se
cambia solo en el `.env`: remitente, credenciales SMTP y base pública
de enlaces. Sin SPF/DKIM propios el correo puede caer en spam.

- **Correo Outlook personal: OAuth2, no contraseña (2026-12-18)**:
  el buzón Hotmail/Outlook personal rechaza autenticación por
  contraseña y contraseña de aplicación. Transporte portado de
  Kynakee: MailKit + SASL XOAUTH2, STARTTLS obligatorio, MSAL
  consentimiento delegado una vez (herramienta
  `tools/EleosHope.MailAuthorization`, código de dispositivo),
  adquisición silenciosa en el Worker, scope `SMTP.Send`, tenant
  `consumers`, caché de tokens cifrada AES-GCM fuera del repo con
  clave solo en el `.env`. Antes de proponer una contraseña SMTP,
  comprobar la política de autenticación básica del proveedor y el
  transporte ya probado en el proyecto hermano.

- **Todo DbContext alcanzable desde un handler Wolverine necesita
  opciones singleton (2026-12-19)**: el primer aviso real
  (`CommitmentProposed`, 2026-12-19 00:58) llegó al Worker por
  RabbitMQ pero Wolverine no pudo construir el handler
  (`InvalidServiceLocationException`, `ServiceLocationPolicy.NotAllowed`):
  la cadena `INotificationChannel` -> `SmtpNotificationEmailSender` ->
  `AuthDbContext` terminaba en `DbContextOptions<AuthDbContext>`
  registrado como factory opaca scoped. El DbContext principal ya se
  había corregido con `optionsLifetime: ServiceLifetime.Singleton`,
  pero el de Identity quedó fuera porque entonces ningún handler lo
  alcanzaba; el fallo solo apareció cuando el correo de avisos lo puso
  en la cadena. Regla: al registrar un DbContext nuevo, o al enchufar
  una dependencia nueva en un handler, comprobar que toda la cadena es
  construible sin service location; en la práctica, opciones singleton
  para todo DbContext del Worker. El sobre fallido queda en la cola de
  error: tras el arreglo hay que provocar un aviso nuevo, no asumir
  reentrega automática.

## Doble atributo voluntario y Eleos_Coordinador (2026-12-19)

- **Monitor y proveedor no son roles excluyentes**: son atributos
  combinables (`ActorRole` como flags, `Volunteer = Monitor|Provider`).
  Toda persona se registra con ambos por defecto; no ofrecer nada es
  simplemente no publicar oferta, y el perfil de proveedor se crea
  vacío en el alta. La cuenta principal de Arlex, registrada solo como
  monitor y sin perfil, no pudo publicar capacidad en la primera prueba
  del aviso: ese hueco es el que cierra este slice. Cuentas existentes:
  migración de datos idempotente (rol a `Volunteer`, perfil vacío si
  falta, scopes del mandato activo a la unión, nunca
  `coordination:manage`).
- **Eleos_Coordinador es el software, no un usuario**: el rol
  coordinador se renombra a `Eleos_Coordinador` (C# `EleosCoordinador`,
  persistido/visible con guion bajo vía conversor EF; el legado
  `Coordinator` sigue leyéndose y la migración lo reescribe).
  `Administrator` queda como llave del propietario/bootstrap. Ninguno
  de los dos se concede al registrarse ni se fusiona con el voluntario.
- **Sistema de diseño cerrado entre agentes (2026-12-19)**: decir
  «reproduce la consola de Gemini» no basta para que Muse, Gemini,
  ChatGPT y Claude generen lo mismo. La especificación canónica v1.12
  fija tokens con valores exactos, escala tipográfica, espaciado,
  radios, sombras, ancho máximo, orden fijo de secciones, microcopy
  literal, animaciones con duraciones/curva únicas, mini-juego con
  fallback y una checklist de aceptación visual verificable en silencio
  antes de entregar. Lo verificable converge; lo adjetivo («bonito»,
  «parecido») diverge.

- **Desvincular la transacción antes de seguir usando Identity
  (2026-12-19)**: `/account/join` creaba la cuenta dentro de la
  transacción compartida identidad+dominio y, tras el commit,
  `SignInAsync` volvía a consultar Identity con ambos DbContext aún
  enlazados a la transacción ya completada: 500
  «This NpgsqlTransaction has completed» con la cuenta ya creada.
  Regla: tras `CommitAsync`, `UseTransactionAsync(null)` en todo
  contexto enlazado antes de cualquier operación posterior en la
  misma petición.

- **Pregunta al monitor, una vez y en paralelo (2026-12-26)**: todo
  monitor es proveedor por defecto; si publicó una oferta compatible
  con la incidencia que él mismo reporta, Eleos le pregunta
  expresamente si quiere aportar su recurso, una sola vez por
  incidencia y necesidad —nunca por oleada, ni por otra oferta suya—,
  en paralelo con las oleadas para el resto. Su propuesta no bloquea
  oleadas ni avanza su techo al resolverse: rechazar no penaliza.

- **Salida y llegada las confirman las personas, vía su agente
  (2026-12-29)**: aceptar un compromiso no basta para saber si el
  recurso salió ni si llegó. El proveedor confirma la salida y el
  monitor que reportó confirma la llegada, cada uno diciéndoselo a su
  agente; el sistema genera la notificación a la otra parte. Solo
  quien le toca puede confirmar, repetir no duplica, y la incidencia
  permanece en la consola lo que tarde el recurso en llegar más un
  día tras la llegada.

- **Las confirmaciones se registran para auditoría (2026-12-29)**:
  una marca de hora en el compromiso no dice quién confirmó, en qué
  capacidad, desde qué estado ni por qué canal. Cada transición real
  de salida/llegada añade una entrada append-only en
  `confirmation_audit_entries`, en la misma transacción que el cambio
  de estado y su evento de notificación, con actor, rol usado,
  compromiso/oferta/caso, estado anterior y nuevo, hora del servidor,
  canal y notificación generada con su destinatario. Repetir la
  confirmación no crea segundo registro: la auditoría registra
  transiciones, no intentos, y el índice único
  (CommitmentId, Kind) lo impone también ante concurrencia. Sin
  edición ni borrado: puerto solo append/read, guarda en el
  DbContext y trigger de PostgreSQL que rechaza UPDATE/DELETE.

- **Vídeos de fases en SeaweedFS, servidos por la Api (2026-12-29)**:
  los 5 vídeos del flujo se generan una vez y viven en SeaweedFS local
  (S3, Apache 2.0; MinIO descartado por Arlex, edición comunitaria sin
  soporte), bucket `eleos-media`. El bucket no se hace público ni se
  expone el puerto S3 por el túnel: la Api los sirve en
  `/unirse/videos/fase-N.mp4` con Range, y la identidad anónima solo
  puede leer ese bucket dentro de la red interna. Subida idempotente
  con `subir-videos-flujo.ps1` desde `assets/flow-videos/`; ningún
  agente regenera los vídeos.

- **Flujo de vídeos automático, no manual (2026-12-29)**: Arlex
  corrigió que obligar a tocar cada fase para ver su vídeo es un
  defecto. El vídeo empieza solo al cargar y su evento `ended`
  avanza la fase (nodo, progreso, caption y `aria-current`
  sincronizados), parando en la 5 con «Repetir el flujo»; por eso el
  reproductor no lleva `loop` (nunca dispararía `ended`) ni atributo
  `autoplay` (lo arranca el script, y con `prefers-reduced-motion`
  no hay autoplay ni avance automático). Nodos y
  Atrás/Empezar-Siguiente quedan para saltos manuales y tocar el
  vídeo pausa/reanuda. Misma norma en la especificación de consola
  v1.23.

- **Bucle continuo del flujo (2026-12-29)**: Arlex corrigió que el
  flujo no debe parar en la fase 5: «el flujo debe repetirse
  continuamente». El evento `ended` envuelve el índice
  (`(i + 1) % 5`), de la 5 vuelve a la 1 y sigue sin botón de
  repetir; saltos manuales y pausa al tocar se mantienen, y con
  `prefers-reduced-motion` no hay autoplay ni bucle automático.
  Misma norma en la especificación de consola v1.24.

- **Sin botones Atrás/Siguiente en el flujo (2026-12-29)**: Arlex
  pidió «elimina los botones atrás y siguiente». Con el bucle
  continuo automático ya no aportaban nada: fuera markup, JS y CSS
  (`.game-nav`, `.celebrate`) de `/unirse`; quedan los clics en
  nodos para saltar manualmente y tocar el vídeo para
  pausar/reanudar. Misma norma en la especificación de consola
  v1.25.

- **Sin texto bajo el vídeo del flujo (2026-12-29)**: Arlex pidió
  eliminar «Reproduciéndose solo en bucle. Toca el vídeo para
  pausar» bajo el vídeo. Ese texto no estaba en `/unirse` —lo
  generaba la consola—; la especificación v1.26 lo prohíbe
  expresamente, y cualquier equivalente.
- **Usuario autenticado visible (2026-12-29)**: Arlex pidió que en
  la consola y en la página aparezca siempre quién está
  autenticado. La cabecera de todas las páginas con sesión muestra
  nombre y correo de la cuenta Eleos, y «Sin sesión» cuando no hay
  sesión, para no actuar creyendo ser otra cuenta (monitor con una
  cuenta, proveedor con otra). Especificación de consola v1.27 con
  la misma norma para la cabecera de la consola.

- 2026-12-29: ninguna herramienta MCP devolvía la identidad del
  autenticado, así que la consola no podía distinguir una cuenta de
  otra. Nueva herramienta `get_my_identity`: nombre, correo,
  atributos y hora del servidor, solo de la propia sesión, con la
  autorización de voluntario existente. Especificación v1.28: la
  cabecera lee la identidad de esta herramienta al conectar y en
  cada actualización, nunca la adivina ni la guarda de otra sesión.

- **Cerrar sesión invisible en móvil (2026-12-29)**: Arlex no
  encontraba el botón en el teléfono. La cabecera era flex sin
  envolver: marca + usuario + botón desbordaban y «Cerrar sesión»
  quedaba fuera de pantalla. Ahora la cabecera envuelve, la sesión
  ocupa su propia fila y hay «Cambiar de cuenta» (cierra y aterriza
  en el login) junto a «Cerrar sesión». Ojo: la sesión web (cookie
  del navegador) y la autorización del agente (OAuth) son sesiones
  distintas; la página puede decir «Sin sesión» en un navegador sin
  cookie aunque el agente esté autorizado con otra cuenta.
  Especificación v1.29: botones visibles en móvil en la cabecera.

- **Sesión dentro de la consola (2026-12-29)**: Arlex instruyó que
  usuario autenticado, login, cerrar sesión y registrarse se
  resuelvan dentro de la consola, sin saltar a página externa, con
  validaciones mínimas. Sustituye la norma anterior de contraseña
  nunca en la consola: ahora se escribe en su formulario y viaja
  por HTTPS directa a Eleos, sin guardarse en el cliente ni pasar
  por chat/agente. Servidor: `GET /api/session` (identidad + token
  antiforgery), login/registro JSON con antiforgery obligatorio,
  errores genéricos que no revelan si la cuenta existe, rate limit
  10/min por IP sobre login/registro además del lockout de Identity,
  y logout que rota el security stamp y revoca tokens y
  autorizaciones OAuth. Especificación v1.30.
- **Test obsoleto tras sesión en consola (2026-12-29)**: CI 170/171,
  único fallo `ConsoleSpec_IsVersionedAndCarriesAntiSimulationRule`
  buscando `GET/POST https://auth.eleoshope.org/account/join`. Causa:
  el contrato cambió con la sesión dentro de la consola (v1.30) —
  registro y login son POST JSON con `RequestVerificationToken` en el
  host auth e identidad en `GET /api/session` — y el assert seguía
  exigiendo el formulario GET/POST anterior. Corrección: el test
  exige el contrato nuevo completo (join, login, session) y la
  ausencia del viejo; no se debilitó, se actualizó al diseño vigente.
- **Sesión en consola bloqueada por CORS/cookie (2026-12-29)**: la
  consola corre en otro origen; sin CORS con credenciales ni cookie
  cross-site, el navegador bloqueaba el login y `/api/session` no se
  podía comprobar. Arreglo: `CONSOLE_ALLOWED_ORIGINS` con orígenes
  exactos configurados (nunca `*` con credenciales), CORS solo en
  endpoints de sesión con preflight JSON + `RequestVerificationToken`,
  cookies `SameSite=None; Secure` en HTTPS solo si hay orígenes
  configurados (Lax por defecto) y token antiforgery legible vía
  `/api/session`. Especificación v1.31, `docs/sesion-consola-cors.md`.
- **Identidad amarrada al dueño del agente (2026-12-29)**: Arlex
  decidió que la identidad en la consola es el dueño que autorizó
  al agente (mandato OAuth) y que no se puede autenticar a Eleos
  cualquier usuario desde una consola ajena. Sustituye la sesión
  cookie/CORS en consola (v1.30/v1.31): retirados `GET /api/session`,
  login/registro JSON, CORS con credenciales y
  `CONSOLE_ALLOWED_ORIGINS`; cookies siempre `SameSite=Lax`;
  login/registro solo formularios web same-site en el host auth.
  Cambiar de cuenta = revocar y reautorizar con consentimiento;
  registro = cuenta y mandato juntos. Identidad visible vía
  `get_my_identity`. Especificación v1.32; el test
  `ConsoleSpec_IsVersionedAndCarriesAntiSimulationRule` exige ahora
  `GET/POST …/account/join|login` en el host auth y la ausencia del
  contrato JSON retirado.
- **client_id inválido al reautorizar (ID2052, 2026-12-29)**: al
  reautorizar el agente como `ignakee@gmail.com`, OpenIddict respondió
  `invalid_request` «The specified 'client_id' is invalid». Verificado
  en código: el cliente DCR persiste en PostgreSQL
  (`openiddict.Applications`, EF Core), no en memoria, y el logout solo
  revoca tokens/autorizaciones por subject — nunca borra la aplicación
  ni toca mandatos de otras cuentas. Un client_id inválido significa
  que esa fila no existe en la BD a la que apunta la Api (registro
  hecho contra otra instancia/BD o volumen de datos reiniciado) y el
  agente reutiliza el client_id cacheado sin re-registrarse. No se
  resucitan clientes desconocidos en authorize: cualquiera podría
  inventar cliente y redirect URI. Corrección: registro DCR
  idempotente (mismo nombre + redirect_uris devuelve el client_id
  persistido) y `GET /connect/register/{clientId}` para comprobar si
  el registro sigue vivo antes de autorizar. Recuperación en el PC:
  desconectar/reconectar el conector del agente para que se
  re-registre, y comprobar que el volumen
  `eleos-hope-dev_postgres-data` y `POSTGRES_DB` de `.env.dev` no
  cambiaron.
- **El agente solo se autentica como su dueño (2026-12-29)**:
  precisión de Arlex: «solo deberia autenticar arlexrush@gmail.com
  que es el user de la cuenta de muse el agente». La v1.32 permitía
  cambiar de cuenta revocando y reautorizando el mismo agente como
  otra cuenta; eso queda retirado. El servidor no conoce la cuenta
  Muse del agente, así que amarra por mandato
  (`AgentOwnerBinding`): cliente DCR con grants válidos de una
  cuenta no puede autorizarse como otra (GET y POST de authorize,
  sin revelar al dueño); solo la revocación expresa del dueño
  (logout web) o la expiración libera. Consecuencia necesaria: el
  registro DCR idempotente por nombre+redirects de la corrección
  ID2052 se retira, porque ese par lo presenta todo agente Muse y
  compartir `client_id` bloquearía a otros agentes legítimos al
  amarrarse al primer dueño. Cada registro = cliente propio.
  Límite: re-registrarse crea un cliente nuevo indistinguible para
  el servidor; la norma v1.33 obliga al agente a autenticarse solo
  como su dueño. Prueba de dos cuentas: otra persona con su propio
  agente, u oferta propia del dueño. Especificación v1.33.
- **QR de unión y registro sin contraseña (2026-12-29)**: Arlex:
  «quiero que el qr aparezca en la consola y la pagina» para que su
  hijo lo escanee y se una como proveedor con su propio agente; y
  «Sin contraseña: solo identidad del agente y confirmación». QR
  generado por el servidor con QRCoder 1.10.0 (MIT, verificado en
  NuGet, sin servicio externo) en `/unirse/qr.svg`, visible en
  `/unirse` y norma v1.34 en «Conectar mi gente» con enlace en
  texto debajo. Registro de voluntario sin usuario ni contraseña:
  solo nombre y confirmar unirse; cuenta Identity sin password
  hash, username interno generado, amarrada al mandato del agente;
  login con contraseña queda solo para Administrator y cuentas
  legadas. Límite honesto: no hay federación externa (Google/
  Microsoft) en el código, así que Eleos aún no puede verificar
  por sí mismo la identidad del dueño de la cuenta del agente ni
  recuperar la misma cuenta reautorizando un agente nuevo con esa
  identidad; eso exige federación o prueba equivalente, pendiente.
  Especificación v1.34.
- **Tres asserts de texto en CI (2026-12-29, 172/175)**: la spec
  partía «crea la cuenta y el / mandato juntos» entre líneas; el
  prompt había acortado «El MCP es para ti, mi agente, no para mí»
  y «formularios de reporte y recursos son opcionales»; y el QR
  estaba en una tarjeta propia, no en la sección conector que el
  test revisa. Corrección sin debilitar tests: frase contigua en
  la spec, frases completas en el prompt recortando texto no
  asertado (1490/1500 caracteres) y QR movido dentro de la
  sección conector de `/unirse`, sin duplicarlo en la página.
- **Publicar sin providerId (2026-12-29, fallo real)**: el hijo de
  Arlex, vía Claude, no pudo publicar 5 raciones: `publish_capacity`
  exigía un `providerId` que ninguna herramienta exponía, probar el
  de su padre respondía «proveedor no encontrado» y el agente no lo
  inventó. Causa raíz: el perfil se creaba en el registro pero su id
  no era obtenible y la herramienta lo exigía. Corrección: el perfil
  se deriva del actor autenticado en `publish_capacity` y
  `publish_transport` (providerId opcional e ignorado para
  voluntarios; solo Eleos_Coordinador/Administrator puede nombrar
  otro proveedor), cuentas sin perfil se reparan al publicar o al
  leer `get_my_identity`, que ahora expone `providerId` y estado del
  perfil. Especificación v1.35. Sin migración: el índice único
  actor→perfil ya existía.
- **Contrato cerrado de consola (2026-12-29)**: Claude construyó
  la interfaz errática, distinta de la de Muse. La especificación
  v1.36 deja de ser guía y pasa a contrato sin margen: layout
  exacto tarjeta por tarjeta en orden fijo (0–10, «Conectar mi
  gente» primera), textos entre «» literales, tabla de estados
  exactos, mapa completo y cerrado botón → herramienta MCP o URL
  (botón no enumerado = prohibido), conexiones exactas por entorno
  (develop túnel con URLs ya resueltas; production
  auth.eleoshope.org + mcp.eleoshope.org/mcp) sin pasos manuales
  inventados, política CORS definida (la consola no guarda cookie
  ni hace peticiones web a Eleos; sin CORS con credenciales ni
  orígenes que configurar; solo MCP Inspector en Development),
  prohibición expresa de registro manual con otro usuario que no
  sea el autenticado en o por el agente y de formularios de
  contraseña, identidad solo del dueño del agente, checklist de
  conformidad C-01…C-15 verificable punto por punto y regla: si
  algo no está en la especificación, no se inventa, se pregunta.
  Prompt de unión con la misma regla, bajo el límite de 1500.

- 2026-12-29: la consola no actualizaba su estado en silencio.
  Norma de Arlex: interfaz dividida en componentes, inclusive
  reutilizables, que cambien y actualicen su estado de forma
  independiente según el estado general. Spec v1.37: cada tarjeta
  componente con fuente y cadencia propias, estado general único
  que coordina sin recargar la consola, sin botones de actualizar,
  sin interrumpir vídeo/formularios/lectura y fallo aislado por
  componente.

- 2026-12-29: la experiencia se interrumpía por la actualización
  de la consola o sus componentes. Spec v1.38: actualización
  silenciosa real y verificable —solo cambia el dato que cambió
  dentro de su componente, prohibido repintar tarjetas/listas/
  consola enteras o remontar componentes, sin saltos de scroll,
  sin cambios de altura que muevan lo leído, sin parpadeo ni
  esqueletos sobre datos visibles, datos nuevos sin desplazar,
  panel/vídeo/foco/texto a medias intocables y aceptación
  observable de dos ciclos sin que nada se mueva—.

- 2026-12-29: cada recreación del servidor invalidaba la sesión
  del agente (401 tras autorizar). Causa verificada en código:
  en Development, OpenIddict usaba AddDevelopmentSigning/
  EncryptionCertificate, guardados en el almacén del usuario del
  contenedor, fuera de todo volumen; cada recreación generaba
  claves nuevas y los tokens —aunque persistidos en PostgreSQL,
  con refresh rotativo de 90 días— ya no se podían descifrar ni
  verificar. DataProtection ya estaba en volumen. Corrección:
  certificados de desarrollo autogenerados una sola vez y
  persistidos en el volumen api-auth-certificates
  (AUTH_DEVELOPMENT_CERTIFICATE_DIRECTORY), escritura atómica y
  permisos 600; producción sigue exigiendo certificados montados.
  Una última reautorización tras actualizar; después la sesión
  sobrevive a las recreaciones. Nunca borrar ese volumen salvo
  queriendo invalidar todas las sesiones.
- **ID2052 persistente al reautorizar (2026-12-29 23:55)**: reintento
  tras `ef0ef6b` siguió en `invalid_request` client_id inválido, con
  túnel vivo y discovery respondiendo. `ef0ef6b` no cambia esto: los
  certificados persistidos salvan tokens, no crean la fila del
  cliente. En código no hay ruta que borre aplicaciones DCR
  (logout solo revoca grants por subject; `actualizar-eleos.ps1`
  recrea api/worker/gateway, nunca postgres ni su volumen), así que
  el client_id cacheado por el conector se registró contra otra
  instancia/BD o el volumen de datos se reinició en algún momento;
  sin acceso a su BD no se puede distinguir cuál, y no se afirma.
  El callejón era la respuesta: ID2052 no le dice al cliente que se
  re-registre. Corrección: `UnknownClientRecovery` antes de
  OpenIddict en authorize/token — cliente desconocido recibe
  `error=invalid_client` (señal estándar de re-registro) y el
  navegador una página humana con el paso de recuperación, sin
  resucitar clientes inventados —; el registro DCR re-lee la fila
  antes de responder (nunca entrega un client_id no persistido) y
  devuelve `registration_client_uri`; `AuthSeeder` registra en log
  cuántos clientes OAuth hay en la BD que sirve la Api, para
  diagnosticar con evidencia. En su PC: pull + actualizar, y
  desconectar/reconectar el conector una vez para que se
  re-registre contra esta BD; después la reautorización funciona a
  la primera y sobrevive recreaciones.
- Propuesta contada sin compromiso (2026-12-30): caso en Benimàmet,
  necesidad Food x1 y oferta viable Food x5, pero sin compromiso ni
  notificación al proveedor, mientras `get_case_status` decía
  `searching_near` con `proposedCount` 1. Causa doble: (1) el modelo
  de lectura contaba la oleada que *se propondría* como ya avisada
  («avisó a proveedores»), simulación que enmascaraba el fallo;
  (2) la coordinación solo se disparaba por eventos de integración,
  así que un evento perdido, un Worker caído al reportar o un fallo
  del coordinador (se registraba en log y el inbox se completaba)
  dejaban el caso sin propuesta para siempre. Corrección: el estado
  cuenta solo compromisos reales en registro y dice «propuesta
  pendiente de envío» hasta que exista; el Worker re-coordina todos
  los casos activos en cada tick del DeadlineWatcher (barrido
  idempotente: oleada pendiente espera, oferta intentada no se
  re-propone); un fallo de coordinación en un handler lanza para
  reintento Wolverine en vez de completar el claim del inbox; y se
  enrutan a la cola ResourceNearby/Departure/Arrival, que faltaban.
  En su PC: pull + actualizar; el barrido propone en el primer tick
  (≤60 s) sin re-reportar el caso, y el proveedor recibe el aviso.
- Propuesta real sin aviso en bandeja (2026-12-30): compromiso
  propuesto a Ensupresencia, visible en sus incidencias, pero
  `list_my_notifications` sin aviso de Benimàmet (solo 8 viejos de
  Campanar). Causa: la cadena del handler `CommitmentProposed`
  alcanzaba `ITelegramBotClient` registrado como cliente Http tipado
  (`AddHttpClient<...>`), una factory opaca; Wolverine
  (`ServiceLocationPolicy.NotAllowed`) no podía construir el handler
  y el mensaje quedaba en error queue sin crear el aviso — misma
  clase de fallo que el `AuthDbContext` de 2026-12-19, introducida
  al enchufar Telegram (2026-12-26). Corrección: cliente Telegram
  con `HttpClient` estático compartido y registro scoped normal,
  construible sin service location; el aviso nombra recurso además
  de zona y vencimiento; la bandeja deduplica por (compromiso,
  tipo) además de por evento; y el DeadlineWatcher re-emite el
  evento de toda propuesta vigente sin aviso, porque lo que cae en
  error queue no se reentrega solo. Regla: toda dependencia nueva
  alcanzable desde un handler Wolverine debe ser construible sin
  factory opaca (ni DbContext con opciones scoped, ni cliente Http
  tipado); hay test guardián de la registración.
- Caso varado tras expiración (2026-12-30): oferta Food x5 activa
  (radio 10 km) y caso de Benimàmet en `no_providers` tras el
  barrido, con único compromiso `Expired` de Ensupresencia. Causa:
  `CoverageAssessment.Assess` excluía para siempre toda oferta ya
  intentada para el caso (`attemptedOfferIds`), también la expirada
  sin respuesta; si era la única viable, ninguna oleada posterior
  tenía salida, contra la plena cobertura. Corrección: el silencio
  no es un «no» — la oferta expirada vuelve a ser candidata en
  oleada posterior con ventana nueva, pero solo cuando no queda
  oferta viable sin intentar (la búsqueda avanza primero hacia
  proveedores nuevos; la ventana de respuesta es la cadencia, y
  una propuesta vigente nunca se duplica). La rechazada
  explícitamente nunca se re-propone, y si solo quedan rechazadas
  el estado lo dice en vez de afirmar que no hay proveedor viable.
  La pregunta al monitor que reportó sigue siendo una sola vez por
  incidencia, también si expiró. Tests: re-propuesta tras expiración
  con ventana y aviso nuevos sin duplicar en barridos siguientes, y
  rechazo nunca re-propuesto con estado honesto.
- Propuestas duplicadas y sin punto de entrega (2026-12-31): caso
  Benimàmet Food x1, oferta del hijo Food x5; Claude mostró dos
  propuestas (01:27 y 01:31), el hijo aceptó y la necesidad quedó
  cubierta, pero ningún aviso daba la dirección exacta ni podía
  consultar el caso. Causas en código: (1) el aviso de una propuesta
  expirada/re-propuesta seguía en la bandeja como accionable junto a
  la vigente, y aceptar una dejaba la otra viva; además la
  coordinación concurrente (handlers de eventos contra el barrido del
  DeadlineWatcher) podía proponer dos veces la misma oferta —la
  oferta vive en su propia tabla sin token de concurrencia— y la
  deduplicación de avisos era comprobar-y-luego-insertar sin índice
  único (compromiso, tipo). (2) El punto exacto del caso no salía por
  ninguna superficie: propuesta, aceptación, estado e incidencias
  solo daban el barrio, y `get_case_status` rechazaba al proveedor
  que había aceptado. Corrección: la bandeja oculta propuestas cuyo
  compromiso ya no está vigente (historial con estado real), aceptar
  retira duplicadas/sobrantes liberando capacidad, una sola propuesta
  viva por proveedor y recurso aunque republice la oferta, índices
  únicos parciales en BD (caso+oferta vigente; compromiso+tipo) con
  limpieza previa en la migración, y `deliveryPoint` —punto de
  encuentro del monitor, no identidad de la persona afectada— solo
  tras aceptar y solo para el proveedor que aceptó (respuesta de
  `accept_commitment`, `get_case_status` con acceso de seguimiento
  desde la aceptación, `list_my_incidents`); nunca antes, nunca a
  terceros, nunca por correo/Telegram/bandeja. Spec de consola v1.39.
- Consola app mínima v2.0 y vídeos que no llegaban al actualizar
  (2026-12-31): Arlex cerró el flujo completo y dictaminó que la
  consola «deja mucho de desear, se actualiza repetidamente e
  interrumpe la experiencia de usuario»: encabezado solo logo y
  usuario autenticado, autenticación sin refrescos visibles, flujo
  del reporte avanzando por pasos tipo Uber Eats, mapa
  origen→destino tras confirmar la salida, direcciones y recursos
  visibles para monitor y proveedor tras aceptar, y nada más. La
  spec v2.0 sustituye el layout de tarjetas 0–10: identidad leída
  una vez y encabezado fuera de todo ciclo de actualización, una
  sola vista (vídeo de unión sin mandato / dos acciones / flujo en
  curso), pasos literales por rol solo con estado real del servidor,
  mapa esquemático «Ruta orientativa» solo tras la salida y
  actualización silenciosa dato a dato solo del flujo. Huecos de
  datos corregidos en servidor: `list_my_incidents` no nombraba el
  recurso ni el origen, así que ningún agente podía mostrar qué va
  en camino ni dibujar la ruta; ahora cada recurso trae
  `resource`/`reservedQuantity` desde la propuesta y
  `originName`/`originAddress`/`originLatitude`/`originLongitude`
  solo tras aceptar, junto al `deliveryPoint` de destino. Y
  SeaweedFS estaba en el compose y la Api servía los vídeos, pero
  `actualizar-eleos.ps1` ni levantaba SeaweedFS ni subía nada y la
  Api no dependía de él: actualizar podía dejar
  `/unirse/videos/*` en 404. Ahora el script levanta SeaweedFS,
  sube solo los vídeos que falten (`-SoloSiFaltan`) y verifica el
  vídeo servido; la Api depende de `seaweedfs` en el compose.
- CI en rojo tras v2.0 (2026-12-31, 8 tests): seis eran frases del
  contrato partidas por el salto de línea al reescribir la spec
  («cualquier usuario / desde una consola ajena», «scroll /
  horizontal»…): el texto seguía, pero `Assert.Contains` busca la
  frase exacta en una línea. Al reescribir la spec hay que auditar
  todas las aserciones, no solo la primera que falla en cada test,
  porque detrás de cada una había más frases partidas. Y dos eran
  de fondo: una propuesta pendiente que cubre la necesidad dejaba
  el estado en `covered` («cubierta por la ayuda en camino») sin
  que nadie hubiera aceptado, porque `remaining` descuenta lo
  pendiente. `covered` exige aceptado o en el sitio; pendiente que
  cubre es `waiting_wave`.
- Consola por especificaciones (2026-12-31): ni la spec cerrada
  v1.36–v2.1 logró que cada agente construyera la misma consola:
  Claude trabajó por chat sin consola y la de Muse se repintaba
  entera e interrumpía la lectura. Decisión de Arlex: «este tipo
  de consola por especificaciones no funciona». La consola pasa a
  servirla Eleos (`/consola`, spec v3.0), una sola e idéntica,
  junto a `/unirse`; el agente la presenta embebida o como enlace
  y queda para el chat. La identidad web es la sesión confirmada
  al unirse/autorizar, enriquecida con actor y mandato activo
  (`ActorClaimsTransformation`): sin login manual ni contraseña, y
  suspendido = sin scopes. La actualización silenciosa se
  garantiza en el código servido (nodos con clave, solo cambia el
  dato que cambió), no en una norma que cada agente interpreta.
  Límite honesto: la cookie SameSite=Lax puede no viajar a un
  marco de otro sitio; la consola lo dice y ofrece abrirla arriba
  del todo, donde la sesión vive 30 días.

- 2026-12-31: la consola servida crece a app con páginas (Arlex
  03:04/03:06/03:08): navegación inferior Consola | Recursos |
  Reportes | Página; Recursos es catálogo paginado tipo ecommerce
  con ficha e imagen del recurso en SeaweedFS, llenada con el agente
  por chat, ordenado por distancia y sin dirección precisa;
  Reportes lista los emitidos por distancia sin punto exacto ni
  personas. Al aceptar, el proveedor declara dirección precisa y
  vehículo y la ruta del mapa se dibuja según vehículo, sin calles
  ni ETA inventados. Dos puertas, una consola, misma identidad:
  landing → consola previa autenticación, o agente → consola
  autenticando el agente. Spec v3.1.

- Mapa esquemático insuficiente (2026-12-31): la consola servida
  dibujaba pines y una línea «Ruta orientativa» sin calles; Arlex
  preguntó si los mapas no eran reales y ordenó implementarlo
  porque el flujo lo requiere. Ahora teselas de OpenStreetMap
  proxied+cached por la Api y ruta real OSRM según vehículo
  —bicicleta/patinete por ciclovías, moto/coche/furgoneta por
  calzada, a pie peatonal—, configurable por .env (Map__*) con
  servicios públicos gratuitos en desarrollo y propios en
  producción. Degradación honesta a línea orientativa si el
  servicio no responde; punto exacto solo tras aceptar y ruta
  solo tras confirmar salida, solo monitor/proveedor. Spec v3.2,
  docs/mapa-real-osm.md.

- Sesión embebida (2026-12-31 03:34): la cookie Lax no viaja al
  marco cross-site del agente; solución aprobada por Arlex: pase
  temporal de un solo uso ligado al mandato del dueño
  (`get_console_embed_link`, 5 min, hash en BD, canje atómico único
  con auditoría en la fila), canjeado dentro del marco por cookie
  particionada SameSite=None+Partitioned ligada al mandato
  —revocarlo mata la sesión embebida— y enlace arriba del todo si
  la plataforma no permite embeber. URL solo con el pase, sin
  identidad. Spec v3.3.
