# EleosHope.Worker

Wolverine + RabbitMQ worker: transactional outbox relay, idempotent
integration-event consumers and the commitment deadline watcher.

## What it does

- **Outbox relay** (`Services/OutboxRelay.cs`): polls the outbox through the
  Application port `IOutboxStore` (EF implementation in Infrastructure:
  `FOR UPDATE SKIP LOCKED`, one transaction per row),
  publishes each integration event to the RabbitMQ queue
  `eleos.integration-events` via Wolverine and marks the row processed.
  Publish failures roll back and retry with exponential backoff + jitter
  (at-least-once). Poison rows (unknown type / unparsable payload, or more
  than `Worker:OutboxMaxAttempts` failures) are parked with `Error` recorded
  so they never block the queue.
- **Consumers** (`Handlers/IntegrationEventHandlers.cs`, class
  `IntegrationEventHandler` — singular, Wolverine discovery convention):
  `CaseReported`,
  `CapacityPublished`, `CommitmentAccepted`, `CommitmentExpired`,
  `OutcomeRecorded`. Idempotent via the inbox table `eleos.processed_messages`
  with a claim lease (`ClaimedAt`/`CompletedAt`, `Worker:InboxLeaseSeconds`,
  default 120): only a completed claim suppresses a redelivery; a fresh claim
  makes the redelivery retry later, and an expired lease (owner crashed after
  claiming, before completing) is taken over atomically so work is never
  suppressed forever. If the owner was merely slow past the lease the work
  can run twice, so handlers stay idempotent. Only a genuine PostgreSQL
  unique-violation (23505) counts as "claim already exists"; other database
  failures propagate for retry. Handlers depend only on Application ports
  (`IInboxStore`, `IClock`) — no EF/DbContext — so Wolverine's default
  `ServiceLocationPolicy.NotAllowed` holds with no escape hatch. Today they log and call
  `INotificationChannel` (inbox slice 1 + email slice 2, same channel:
  inbox first, then SMTP mail; a mail failure rethrows for retries
  without losing or duplicating the notice). Wolverine retries transient failures with cooldown
  (1s/5s/15s/30s/60s/120s, a window deliberately longer than the inbox lease)
  and then dead-letters; permanent failures (`JsonException`,
  `FormatException`) go straight to the error queue.
- **Deadline watcher** (`Services/DeadlineWatcher.cs`): every
  `Worker:DeadlineCheckSeconds` (default 60) expires proposed commitments
  past their deadline, releasing reserved capacity and publishing
  `CommitmentExpired` through the outbox. Each expiry is claimed with an
  atomic conditional update inside its own transaction (claim + release +
  event commit or roll back together), so concurrent watchers cannot
  double-release capacity or publish duplicate events; `commitments` and
  `providers` also carry an `xmin` optimistic-concurrency token so a stale
  accept/decline or reserve/release fails instead of overwriting.
- **System actor**: slices registered by `AddApplication()` require an
  `ICurrentActor`; the Worker registers `SystemCurrentActor` (Administrator,
  all scopes, fixed well-known id) since it has no access tokens. The Api
  never uses it — there the actor comes from the validated token/mandate.

## Configuration

Connection strings come from configuration/environment, never committed
secrets. Local defaults live in `appsettings.Development.json` and match
`docker-compose.yml` (PostgreSQL `localhost:15432`, RabbitMQ
`amqp://…@localhost:25672`, management UI on `25673`).

Production example:

```powershell
$env:ConnectionStrings__EleosHope = "Host=…;Port=5432;Database=eleoshope;Username=…;Password=…"
$env:ConnectionStrings__RabbitMq  = "amqp://user:pass@host:5672"
```

## Migration needed (run by Arlex)

The inbox adds table `eleos.processed_messages` (`MessageId` PK, `Type`,
`ClaimedAt`, nullable `CompletedAt`, index on `CompletedAt, ClaimedAt`). The
`xmin` concurrency tokens on `commitments`/`providers` use PostgreSQL's
system column and need no DDL. Generate and apply:

```powershell
dotnet ef migrations add AddProcessedMessages --project src/EleosHope.Infrastructure --startup-project src/EleosHope.Infrastructure --output-dir Persistence/Migrations
dotnet ef database update --project src/EleosHope.Infrastructure --startup-project src/EleosHope.Infrastructure
```

## Try it locally

```powershell
docker compose --env-file .env.dev -f docker-compose.dev.yml up -d
.\arrancar-api-eleos.ps1      # terminal 1 (reads .env.dev)
.\arrancar-worker-eleos.ps1   # terminal 2 (reads .env.dev)
```

Then create a case through the Api/MCP tools (see the Api README). Within a
couple of seconds the Worker log shows the relay and the handler:

```
Relayed CaseReported <id> to RabbitMQ.
Handling CaseReported <id> occurred …
Notification [case-reported] Case <id> reported in …, urgency …, 1 people.
```

RabbitMQ management (`http://localhost:25673`, local compose credentials)
shows the `eleos.integration-events` queue; because the Worker consumes from
the same queue, messages flow through and the queue returns to zero. Stop the
Worker, create another case, and the message waits in the queue (and the
outbox row stays unprocessed until the relay runs again).


## Notificaciones y confirmación al agente

Slice 1 (2026-12-17): `INotificationChannel` escribe el aviso en la
bandeja por actor (`eleos.actor_notifications`, un aviso por evento
fuente). Al reservar se publica `CommitmentProposed` por outbox y el
Worker deja la propuesta —con `commitmentId` y tramos— en la bandeja
del proveedor; al aceptar/rechazar, la confirmación o el rechazo va a
la bandeja del monitor que reportó. El agente recoge los avisos con
`list_my_notifications` al conectar y en sesión (Eleos no puede
iniciar chat dentro del agente de otra persona) y los marca leídos
con `mark_notifications_read`. Nunca ubicación exacta: solo zona
amplia. Slice 2 (2026-12-17): el mismo canal envía además correo
SMTP a la dirección registrada del actor, configurado solo por `.env`
(`EMAIL_*`): develop con remitente de pruebas y enlaces al túnel,
producción con `@eleoshope.org` y enlaces al dominio. Guía:
`docs/correo-notificaciones.md`.
