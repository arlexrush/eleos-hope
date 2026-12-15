# EleosHope.Worker

Wolverine + RabbitMQ worker: transactional outbox relay, idempotent
integration-event consumers and the commitment deadline watcher.

## What it does

- **Outbox relay** (`Services/OutboxRelay.cs`): polls `eleos.outbox_messages`
  for unprocessed rows (`FOR UPDATE SKIP LOCKED`, one transaction per row),
  publishes each integration event to the RabbitMQ queue
  `eleos.integration-events` via Wolverine and marks the row processed.
  Publish failures roll back and retry with exponential backoff + jitter
  (at-least-once). Poison rows (unknown type / unparsable payload, or more
  than `Worker:OutboxMaxAttempts` failures) are parked with `Error` recorded
  so they never block the queue.
- **Consumers** (`Handlers/IntegrationEventHandlers.cs`): `CaseReported`,
  `CapacityPublished`, `CommitmentAccepted`, `CommitmentExpired`,
  `OutcomeRecorded`. Idempotent via the inbox table `eleos.processed_messages`
  (unique message id); redeliveries are ignored. Today they log and call
  `INotificationChannel` (log implementation); real notification channels
  plug in there. Wolverine retries transient failures with cooldown
  (1s/5s/15s/30s) and then dead-letters; permanent failures
  (`JsonException`, `FormatException`) go straight to the error queue.
- **Deadline watcher** (`Services/DeadlineWatcher.cs`): every
  `Worker:DeadlineCheckSeconds` (default 60) expires proposed commitments
  past their deadline, releasing reserved capacity and publishing
  `CommitmentExpired` through the outbox.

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

The inbox adds table `eleos.processed_messages`. Generate and apply:

```powershell
dotnet ef migrations add AddProcessedMessages --project src/EleosHope.Infrastructure --startup-project src/EleosHope.Infrastructure --output-dir Persistence/Migrations
dotnet ef database update --project src/EleosHope.Infrastructure --startup-project src/EleosHope.Infrastructure
```

## Try it locally

```powershell
docker compose up -d            # postgres + rabbitmq + redis
dotnet run --project src/EleosHope.Api      # terminal 1
dotnet run --project src/EleosHope.Worker   # terminal 2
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
