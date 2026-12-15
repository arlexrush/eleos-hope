# Eleos Hope

*Misericordia que se mueve.*

Red de cuidado coordinada por **Eleos**, agente coordinador MCP. Monitores con agente personal reportan situaciones sin exponer a las personas afectadas; proveedores distribuidos —iglesias, entidades y cualquier persona— aportan recursos, tiempo presencial y transporte.

## Stack

- .NET 10, arquitectura limpia + vertical slices
- DDD: SharedKernel con todas las abstracciones del dominio; módulos Cases, Providers, Coordination e Identity
- MCP remoto (Streamable HTTP) + REST/OpenAPI, tras EleosHope.Gateway (YARP), única superficie pública
- Seguridad: OpenIddict + ASP.NET Core Identity en el Api (emisor auth.eleoshope.org); autorización fina en el Api, perímetro en el Gateway; sin LLM en el servidor
- Dominio eleoshope.org: mcp y auth en DNS only; desarrollo local expuesto por túnel WireGuard a la VM de Hetzner, sin ngrok (docs/wireguard-dev-tunnel.md)
- Wolverine + RabbitMQ, worker, outbox, reintentos y DLQ
- PostgreSQL/PostGIS, HybridCache/Redis selectiva
- Entornos develop (local) y production (Hetzner)

## Desarrollo local

```powershell
docker compose up -d
dotnet build
```

La especificación vigente (v0.22) está en `docs/`. PostgreSQL, RabbitMQ y Redis solo publican puertos en 127.0.0.1.
