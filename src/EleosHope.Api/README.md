# EleosHope.Api

Host único: servidor de autorización (Identity + OpenIddict, emisor
`auth.eleoshope.org`), validación de tokens y servidor MCP
(`mcp.eleoshope.org/mcp`) tras el Gateway. Sin LLM en el servidor.

## Datos

Mismo PostgreSQL, tres esquemas: `eleos` (dominio), `identity` (cuentas e
invitaciones) y `openiddict` (clientes, autorizaciones, tokens). El contexto
de auth migra por separado; la migración del dominio no se toca:

```powershell
dotnet ef migrations add InitialAuth --context AuthDbContext `
  --project src/EleosHope.Infrastructure --startup-project src/EleosHope.Infrastructure `
  --output-dir Persistence/Migrations/Auth
dotnet ef database update --context AuthDbContext `
  --project src/EleosHope.Infrastructure --startup-project src/EleosHope.Infrastructure
```

## Configuración

- `ConnectionStrings:EleosHope`: user-secrets o entorno en producción
  (en Development apunta al Docker local, puerto 15432).
- `Auth:Issuer` / `Auth:Resource`: en producción
  `https://auth.eleoshope.org/` y `https://mcp.eleoshope.org/mcp`.
- Certificados: en Development son efímeros (los tokens mueren al reiniciar).
  En producción, `Auth:SigningCertificatePath` y
  `Auth:EncryptionCertificatePath` (PFX montados como secreto) con sus
  contraseñas por entorno: `Auth__SigningCertificatePassword`, etc.
  Rotación: añadir el certificado nuevo antes de retirar el viejo.
- Primer administrador: `Auth__BootstrapAdminEmail` y
  `Auth__BootstrapAdminPassword` por entorno; se crea solo si no hay usuarios.
- Clientes OAuth: lista `Auth:Clients` (públicos, PKCE obligatorio,
  consentimiento explícito). Dynamic Client Registration / Client ID
  Metadata Documents quedan pendientes; mientras tanto cada agente usa un
  cliente configurado. En Development viene `eleos-mcp-inspector`.

## Flujo de prueba local

```powershell
docker compose up -d
# (migraciones de dominio y de auth aplicadas)
$env:Auth__BootstrapAdminEmail = "admin@eleoshope.local"
$env:Auth__BootstrapAdminPassword = "<una-clave-larga>"
dotnet run --project src/EleosHope.Api --urls http://localhost:5080
```

1. Login del admin (cookie) y creación de invitación. La invitación exige
   token con scope `coordination:manage`, así que primero se obtiene un
   token del admin con el flujo de abajo, o se crea la invitación tras
   autorizar el cliente inspector como admin:

   ```powershell
   curl -X POST http://localhost:5080/api/invitations `
     -H "Authorization: Bearer <token-admin>" -H "Content-Type: application/json" `
     -d '{"role":"Volunteer","email":"voluntaria@example.org","zone":"Benimàmet"}'
   ```

   La respuesta trae el `token` de invitación una sola vez.

2. Registro de la voluntaria (solo con invitación; rol/zona salen de ella.
   Toda voluntaria entra con ambos atributos, monitor y proveedor):

   ```powershell
   curl -X POST http://localhost:5080/account/register `
     -H "Content-Type: application/json" `
     -d '{"invitationToken":"<token>","email":"voluntaria@example.org","password":"<clave-larga>","displayName":"Voluntaria Uno"}'
   ```

3. Token para el agente: flujo authorization code + PKCE. La forma práctica
   en local es MCP Inspector (`npx @modelcontextprotocol/inspector`),
   transporte Streamable HTTP a `http://localhost:5080/mcp`, cliente
   `eleos-mcp-inspector`; el inspector abre el navegador, se hace login en
   el formulario web (`GET /account/login`, con token antiforgery) y se
   acepta el consentimiento.

   Metadatos para descubrimiento del cliente (internos del agente;
nunca se exponen como botón/enlace al humano ni como JSON en la UI):
   `GET /.well-known/oauth-protected-resource` (RFC 9728) y
   `GET /.well-known/openid-configuration` (OpenIddict).

4. Llamada MCP con curl una vez obtenido el token:

   ```powershell
   curl -X POST http://localhost:5080/mcp `
     -H "Authorization: Bearer <token>" `
     -H "Content-Type: application/json" `
     -H "Accept: application/json, text/event-stream" `
     -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
   ```

Herramientas: `create_case`, `add_observation`, `get_case_status`,
`record_outcome`, `publish_capacity`, `publish_transport`, `find_resources`,
`reserve_resource`, `accept_commitment`, `decline_invitation`,
`public_situation_summary`. Ninguna devuelve la ubicación exacta.

## Seguridad (resumen)

- OAuth 2.1: solo authorization code + PKCE S256 y refresh con rotación.
- Scopes concedidos = pedidos ∩ mandato activo del actor, revalidados en
  cada canje de token (código y refresh): un scope retirado del mandato no
  sobrevive en el nuevo access token; revocar el mandato corta el refresh.
- Access token 15 min con `sub`, `actor_id`, `role`, `scope`; audiencia =
  recurso MCP (RFC 8707: si el cliente pide otro recurso, se rechaza).
- Registro por invitación de un solo uso (hash almacenado) o público por
  QR (`/account/join`, sin elección de rol), atómico: claim condicional
  de la invitación si la hay + usuario + actor voluntario con ambos
  atributos (monitor y proveedor) + perfil de proveedor vacío + mandato
  con los scopes de ambos, en una sola transacción sobre la misma base
  PostgreSQL; si algo falla, la invitación queda reutilizable.
  `Eleos_Coordinador` es la identidad del software que coordina, no un
  rol de registro; `Administrator` es la llave del propietario.
- MCP solo bearer, sin cookies ni CORS abierto; cookie de login
  HttpOnly/Secure/SameSite solo para el flujo de autorización.
- `X-Forwarded-*` solo de `Security:KnownProxies` (Gateway/proxy); sin
  proxies conocidos configurados, el middleware ni se activa.


## Sesión persistente y confirmación logística

Una vez logueada, la persona no debería loguearse otra vez: cookie
persistente deslizante de 30 días y refresh token rotativo de 90 días
sin uso; solo revocación/expiración real pide login de nuevo. Con
sesión activa, `/`, `/account/login` y `/account/join` muestran «Ya
estás dentro» sin botones de unirse/entrar. Las respuestas MCP
`create_case`, `get_case_status`, `reserve_resource` y
`accept_commitment`/`decline_invitation` llevan `logistics` (estado,
resumen, próximos pasos y compromisos con proveedor, cantidad y
tramos) para que el agente informe a su persona; nunca ubicación
exacta ni datos de contacto de la persona afectada.
