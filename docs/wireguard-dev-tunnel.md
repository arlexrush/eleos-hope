# Túnel WireGuard para desarrollo local

Objetivo: que los agentes en internet lleguen al código de Eleos corriendo en el PC local, sin ngrok y sin abrir puertos en casa. La VM de Hetzner solo hace de fachada pública; nada de Eleos se despliega en ella durante el desarrollo.

```text
Agente del monitor
  -> https://mcp.eleoshope.org        (conector MCP; DNS en Cloudflare, modo DNS only)
  -> https://auth.eleoshope.org       (OAuth/OpenIddict; DNS en Cloudflare, modo DNS only)
  -> proxy inverso en la VM Hetzner    (TLS Let's Encrypt, SNI por nombre)
  -> túnel WireGuard 10.77.0.0/24
  -> PC local 10.77.0.2:5090           (EleosHope.Gateway, frente al Api local)
```

**Principio de configuración (2026-12-16)**: el archivo `.env` de cada
entorno (`.env.dev` / `.env.prod`) es la **única fuente de configuración**.
Todas las rutas del Gateway (`GATEWAY_ROUTE_*`), su destino
(`GATEWAY_API_ADDRESS`), host de auth, límites, puertos, imágenes, redes,
issuer/resource, proxies conocidos, CORS y opciones del Worker salen de
ahí: los docker-compose solo interpolan `${VAR}` y los scripts
`arrancar-*.ps1` leen todo de `.env.dev`. `appsettings.json` no lleva
valores de entorno. `.env.dev.example` / `.env.prod.example` documentan
cada variable por secciones.

Solo se expone el Gateway local; el Api no recibe tráfico directo de internet. PostgreSQL, RabbitMQ y Redis quedan en local y el Docker Compose solo publica sus puertos en 127.0.0.1. El entorno expuesto lleva autenticación igual que producción. Si el PC está apagado o el túnel cae, Eleos no responde: es desarrollo, no producción.

## Vía recomendada sin dominio: Microsoft Dev Tunnels (URL fija)

Elección de Arlex (2026-12-16): antes de comprar dominio, **Microsoft Dev Tunnels** como túnel persistente gratuito con **URL pública fija**, como el host fijo que Kynakee tiene en ngrok gratuito. El túnel se crea una vez con un ID elegido y se reutiliza siempre; `AUTH_ISSUER`/`AUTH_RESOURCE` se ponen una sola vez y el conector del agente no se reconecta en cada arranque.

Primera vez (una sola vez):

```powershell
winget install Microsoft.devtunnel
devtunnel user login -g
```

`devtunnel user login -g` inicia sesión con GitHub. Después, con la aplicación arriba (perfil `app`, Gateway en `127.0.0.1:5090`):

```powershell
.\arrancar-tunel-devtunnels-eleos.ps1
```

El script es idempotente: resuelve `devtunnel` aunque el PATH de la terminal esté viejo (PATH actual, PATH refrescado del registro y carpeta WinGet `Packages`), comprueba que el Gateway responde en `http://localhost:5090/health` antes de crear nada (si no, indica el comando Compose con perfil `app` y sale), lee `DEVTUNNEL_ID` y `GATEWAY_HOST_PORT` de `.env.dev`, crea el túnel persistente si no existe —la primera vez «Tunnel not found» es el camino esperado, no un fallo—, asegura el puerto (`devtunnel port create <id> -p 5090 --protocol http`) y el acceso anónimo (`devtunnel access create <id> --anonymous`), captura la URL fija de `devtunnel show` y escribe `AUTH_ISSUER`/`AUTH_RESOURCE` en `.env.dev` solo si no coinciden (el resto del archivo queda intacto), levanta el host y verifica `<url>/unirse`. Ctrl+C cierra el host; el túnel y su URL quedan guardados. Las siguientes veces solo levanta el host.

URL resultante, fija entre arranques:

```text
https://<DEVTUNNEL_ID>-5090.<region>.devtunnels.ms
```

El script la pone una vez en `.env.dev`; después hay que reiniciar Api/Gateway para que tomen la URL pública:

```ini
DEVTUNNEL_ID=eleos-hope-dev
AUTH_ISSUER=https://54d63tg5-5090.uks1.devtunnels.ms/
AUTH_RESOURCE=https://54d63tg5-5090.uks1.devtunnels.ms/mcp
```

(Valores reales del túnel de Arlex, verificados el 2026-12-17; la URL
que anuncia Dev Tunnels manda sobre el patrón `<id>-5090.<region>`.)

Tras escribirlos, recrear el Api para que tome la base pública (el
Gateway solo si cambia su configuración):

```powershell
docker compose --env-file .env.dev -f docker-compose.dev.yml --profile app up -d --force-recreate api
```

Verificación: `https://54d63tg5-5090.uks1.devtunnels.ms/unirse/consola`
y `https://54d63tg5-5090.uks1.devtunnels.ms/.well-known/oauth-protected-resource`
deben anunciar solo la URL del túnel, sin `localhost` ni `api:5080`.
La base pública sale siempre de `AUTH_ISSUER`/`AUTH_RESOURCE` del
`.env`; si siguen en `localhost`, el prompt y la especificación
anunciarán `localhost` aunque la petición llegue por el túnel.

Probar `<url>/unirse` y conectar el agente con `<url>/mcp`. La primera visita en navegador puede mostrar una página intermedia anti-phishing de Microsoft: se confirma una vez con «Continue».

Límites honestos: servicio en **public preview**, pensado para desarrollo (sin SLA, no production; los comandos pueden cambiar); **5 GB/mes** de ancho de banda por usuario y 10 túneles por usuario; un túnel sin actividad se borra tras 30 días. El **acceso anónimo** es necesario para que los agentes externos entren sin cuenta Microsoft/GitHub; la seguridad sigue siendo el OAuth del Api, igual que en producción.

## Alternativa efímera sin dominio: Cloudflare Quick Tunnel

Para una prueba inmediata sin cuenta, un **Cloudflare Quick Tunnel** es gratuito y sin registro, pero su URL es aleatoria y cambia en cada arranque.

Secuencia:

1. Aplicación arriba con el perfil `app` (Gateway en `127.0.0.1:5090`):

   ```powershell
   docker compose --env-file .env.dev -f docker-compose.dev.yml --profile app up -d --build
   ```

2. Túnel rápido (requiere `cloudflared`, instalable con `winget install --id Cloudflare.cloudflared`):

   ```powershell
   .\arrancar-tunel-rapido-eleos.ps1
   ```

   Equivale a `cloudflared tunnel --url http://localhost:5090` y entrega una URL pública `https://*.trycloudflare.com`.

3. Poner esa URL en `.env.dev` como identidad pública y reiniciar Api/Gateway para que OAuth/MCP se anuncien con ella:

   ```ini
   AUTH_ISSUER=https://<aleatorio>.trycloudflare.com/
   AUTH_RESOURCE=https://<aleatorio>.trycloudflare.com/mcp
   ```

   ```powershell
   docker compose --env-file .env.dev -f docker-compose.dev.yml --profile app up -d
   ```

4. Probar `https://<aleatorio>.trycloudflare.com/unirse` y conectar el agente con `https://<aleatorio>.trycloudflare.com/mcp`.

Límites honestos de esta vía:

- **La URL es aleatoria y cambia en cada arranque** del túnel: cada vez hay que actualizar `AUTH_ISSUER`/`AUTH_RESOURCE`, reiniciar Api/Gateway y reconectar el conector del agente con la URL nueva. Los tokens emitidos con la URL anterior dejan de valer.
- **Streaming SSE del MCP**: los quick tunnels pueden limitarlo; hay que verificarlo con la prueba real de conexión del agente. Si el MCP no fluye, esta vía sirve para `/unirse` y OAuth pero no para operar.
- **Solo desarrollo, nunca production**: sin dominio propio no hay identidad estable ni confianza para voluntarios reales.

La vía WireGuard + dominio propio de abajo queda como paso posterior y definitivo.

## Qué hace Arlex y qué ya está preparado

Pasos que dependen de Arlex:

1. Comprar `eleoshope.org` en Cloudflare y crear los DNS (abajo).
2. Acceso SSH a la VM Hetzner: instalar WireGuard y Caddy, pegar las configuraciones de esta guía y abrir el firewall.
3. Generar las claves WireGuard en cada máquina (las privadas nunca salen de su máquina ni entran al repo) e intercambiar solo las públicas.
4. Activar el túnel en el cliente WireGuard de Windows cuando quiera exponer el entorno local.

Ya preparado en el repo:

- Contenedores de aplicación en `docker-compose.dev.yml`, perfil `app`: Api y Worker sin puertos publicados, Gateway publicado solo en `127.0.0.1:5090` (nunca `0.0.0.0`), destino YARP configurable por entorno (`http://api:5080/` en contenedor).
- `docker-compose.tunnel.yml`: publica además el Gateway en la interfaz del túnel `10.77.0.2:5090` mientras el túnel está activo.
- `arrancar-gateway-eleos.ps1`: Gateway sin contenedor, leyendo `.env.dev`.
- `docs/Caddyfile.eleos-tunnel.example`: proxy inverso de la VM listo para copiar.
- Variables `AUTH_ISSUER` / `AUTH_RESOURCE` en `.env.dev` para que OAuth/MCP se anuncien con el dominio público.

## Paso 0: Gateway en local (contenedor o script)

Con Docker Desktop, aplicación completa en contenedores:

```powershell
docker compose --env-file .env.dev -f docker-compose.dev.yml --profile app up -d --build
```

Esto levanta postgres/rabbitmq/redis y además api, worker y gateway. El Gateway queda en `http://localhost:5090` (`/health`, `/unirse`); el Api no publica puerto y solo se alcanza a través del Gateway. Sin `--profile app` el compose sigue levantando solo los datos, como hasta ahora, y Api/Worker corren con sus scripts.

Alternativa sin contenedor para el Gateway (con el Api ya corriendo por su script):

```powershell
.\arrancar-gateway-eleos.ps1
```

No uses contenedor y script a la vez: comparten el puerto 5090.

## Paso 1: dominio y DNS (Arlex, en Cloudflare)

1. Comprar `eleoshope.org` y activar la renovación automática.
2. Registros A apuntando a la IP pública de la VM Hetzner:
   - `mcp` en **DNS only** (nube gris): el proxy de Cloudflare no debe tocar el streaming MCP.
   - `auth` en **DNS only** (nube gris): OAuth directo a la VM.
   - `sala`, `www` y `@` según se active cada superficie.

## Paso 2: claves WireGuard (cada máquina la suya)

En la VM (Linux) y en el PC (cliente WireGuard de Windows, «Añadir túnel vacío» genera el par): generar el par en cada extremo e intercambiar solo las claves públicas.

```bash
wg genkey | tee private.key | wg pubkey > public.key
```

Direcciones del túnel: VM `10.77.0.1/24` escuchando UDP 51820; PC `10.77.0.2/32` iniciando la conexión saliente con `PersistentKeepalive = 25`.

## Paso 3: VM — WireGuard, firewall y Caddy (Arlex, por SSH)

`/etc/wireguard/wg-eleos.conf`:

```ini
[Interface]
Address = 10.77.0.1/24
ListenPort = 51820
PrivateKey = <clave privada de la VM>

[Peer]
# PC local de Arlex
PublicKey = <clave pública del PC>
AllowedIPs = 10.77.0.2/32
```

```bash
sudo systemctl enable --now wg-quick@wg-eleos
```

Firewall de la VM: permitir entrantes 80/443 (Caddy/Let's Encrypt), SSH y UDP 51820 (WireGuard). Nada más: PostgreSQL, RabbitMQ y Redis nunca se exponen. No hace falta NAT ni reenvío IP: el proxy inverso termina la conexión pública y origina otra hacia `10.77.0.2`.

Proxy inverso: copiar `docs/Caddyfile.eleos-tunnel.example` a la VM fusionándolo con lo que ya sirva Kynakee y recargar Caddy. Ambos nombres llegan al mismo Gateway local: el Gateway distingue por host y solo en `auth.eleoshope.org` enruta `/.well-known`, `/connect` y `/account` hacia el Api. `flush_interval -1` evita que el proxy retenga el streaming SSE del transporte Streamable HTTP de MCP (con Nginx, el equivalente es `proxy_buffering off;` en la ruta del MCP).

## Paso 4: PC — túnel y aplicación

Cliente WireGuard de Windows:

```ini
[Interface]
Address = 10.77.0.2/32
PrivateKey = <clave privada del PC>

[Peer]
PublicKey = <clave pública de la VM>
Endpoint = <IP de la VM>:51820
AllowedIPs = 10.77.0.1/32
PersistentKeepalive = 25
```

`AllowedIPs` limitado a la VM: el túnel no captura el resto del tráfico del PC.

Con el túnel activo, en `.env.dev` descomentar la identidad pública y levantar la aplicación incluyendo el override del túnel:

```ini
AUTH_ISSUER=https://auth.eleoshope.org/
AUTH_RESOURCE=https://mcp.eleoshope.org/mcp
```

```powershell
docker compose --env-file .env.dev -f docker-compose.dev.yml -f docker-compose.tunnel.yml --profile app up -d --build
```

El override publica el Gateway también en `10.77.0.2:5090`, que es donde apunta Caddy. Sin túnel activo ese bind falla: en ese caso levanta sin el override (solo `127.0.0.1:5090`).

## Paso 5: verificación final

1. `https://mcp.eleoshope.org/.well-known/oauth-protected-resource` responde el JSON de descubrimiento (verificación técnica interna;
nunca se muestra a la persona como botón ni JSON) con `https://auth.eleoshope.org/` como servidor de autorización.
2. `https://mcp.eleoshope.org/unirse` muestra la página gráfica de incorporación.
3. Desde Muse (u otro agente), pegar el mensaje de `/unirse`: el agente descubre OAuth, registra su cliente dinámicamente, la persona se registra como voluntaria activa al instante y la consola embebida opera contra el servidor real.
4. En el PC, el Worker registra el evento del primer caso de prueba; en la VM, Caddy no muestra errores de conexión al túnel.

Si algo falla, aislar por capas: DNS resuelve a la VM → Caddy sirve TLS → `ping 10.77.0.2` desde la VM → `http://10.77.0.2:5090/health` desde la VM → `http://localhost:5090/health` en el PC → logs de gateway/api con `docker compose ... logs -f gateway api`.

## Paso a producción

Cuando Eleos se despliegue en la VM, el proxy cambia el destino de `10.77.0.2:5090` (Gateway local) al contenedor Gateway de Eleos en la VM; el Api sigue sin puertos publicados. La URL pública no cambia y ningún monitor reconfigura su conector. El túnel puede retirarse o quedarse para administración.


## Verificación del modelo de UX tras conectar

1. `/unirse` carga y el agente elegido monta el artefacto de conexión.
2. Registro/login una sola vez; al terminar, la raíz muestra «Ya estás
   dentro» y en sesiones siguientes la consola reutiliza la conexión
   sin pedir login (refresh rotativo; solo revocación/expiración real).
3. Ya dentro, el agente pregunta reporte o recurso, y formulario o
   asistencia por texto/voz.
4. Ningún botón/enlace a descubrimiento, registro de cliente, token
   o MCP, ni JSON crudo en la consola: son pasos internos del agente;
   la UI solo muestra estados humanos («Conectando…», «Autoriza a tu
   agente», «Ya estás dentro»).
5. El agente construye el artefacto en silencio, sin texto narrando
   el proceso; su primer mensaje, con la consola lista, ya es la
   interacción (estado humano y pregunta reporte/recurso y
   formulario o asistencia por texto/voz).
