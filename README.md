# Eleos Hope

*Misericordia que se mueve.*

Red de cuidado coordinada por **Eleos**, agente coordinador MCP. Monitores con agente personal reportan situaciones sin exponer a las personas afectadas; proveedores distribuidos —iglesias, entidades y cualquier persona— aportan recursos, tiempo presencial y transporte.

## Stack

- .NET 10, arquitectura limpia + vertical slices
- DDD: SharedKernel con todas las abstracciones del dominio; módulos Cases, Providers, Coordination e Identity
- MCP remoto (Streamable HTTP) + REST/OpenAPI, tras EleosHope.Gateway (YARP), única superficie pública
- Seguridad: OpenIddict + ASP.NET Core Identity en el Api (emisor auth.eleoshope.org); autorización fina en el Api, perímetro en el Gateway; sin LLM en el servidor
- Dominio eleoshope.org: mcp y auth en DNS only; desarrollo local expuesto por Microsoft Dev Tunnels con URL fija (docs/wireguard-dev-tunnel.md); WireGuard+dominio es el paso definitivo
- Wolverine + RabbitMQ, worker, outbox, reintentos y DLQ
- PostgreSQL/PostGIS, HybridCache/Redis selectiva
- Entornos develop (local) y production (Hetzner)

## Desarrollo local

```powershell
docker compose up -d
dotnet build
```

La especificación vigente (v0.23) está en `docs/`. PostgreSQL, RabbitMQ y Redis solo publican puertos en 127.0.0.1.

## Modelo de experiencia

El MCP es para los agentes, no para los humanos. Flujo: QR → `/unirse`
→ elegir agente → el agente monta el artefacto de conexión (conecta el
MCP, da de alta, autentica y loguea) → sesión persistente, sin volver a
loguearse salvo revocación/expiración real → ya dentro, el agente
pregunta si la persona tiene un reporte o un recurso que ofrecer, y si
prefiere formulario o asistencia por texto/voz. La consola obligatoria
es solo conexión, autenticación, registro y login; los formularios de
reporte/recursos son opcionales. Eleos responde con la confirmación
logística (`logistics`) y el agente se la comunica a la persona.
Especificación canónica de consola v1.10: `GET /unirse/consola`.
El agente construye la consola en silencio, sin narrar el proceso;
su primer mensaje ya es la interacción con la persona.
Descubrimiento, registro de cliente, tokens y MCP son internos del
agente: nunca botones/enlaces para la persona ni JSON crudo.
