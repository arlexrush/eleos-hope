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
  error queue con `InvalidServiceLocationException`. Se permite
  explícitamente: `opts.ServiceLocationPolicy = ServiceLocationPolicy.AlwaysAllowed`
  (namespace `JasperFx.CodeGeneration`).
