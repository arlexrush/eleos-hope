# Eleos Hope

*Misericordia que se mueve.*

Red de cuidado coordinada por **Eleos**, agente coordinador MCP. Monitores con agente personal reportan situaciones sin exponer a las personas afectadas; proveedores distribuidos —iglesias, entidades y cualquier persona— aportan recursos, tiempo presencial y transporte.

## Stack

- .NET 10, arquitectura limpia + vertical slices
- DDD: SharedKernel con todas las abstracciones del dominio; módulos Cases, Providers, Coordination e Identity
- MCP remoto (Streamable HTTP) + REST/OpenAPI
- Wolverine + RabbitMQ, worker, outbox, reintentos y DLQ
- PostgreSQL/PostGIS, HybridCache/Redis selectiva
- Entornos develop (local) y production (Hetzner)

## Desarrollo local

```powershell
docker compose up -d
dotnet build
```

La especificación vigente está en `docs/`.
