# Túnel WireGuard para desarrollo local

Objetivo: que los agentes en internet lleguen al código de Eleos corriendo en el PC local, sin ngrok y sin abrir puertos en casa. La VM de Hetzner solo hace de fachada pública; nada de Eleos se despliega en ella durante el desarrollo.

```text
Agente del monitor
  -> https://mcp.eleoshope.org        (conector MCP; DNS en Cloudflare, modo DNS only)
  -> https://auth.eleoshope.org       (OAuth/OpenIddict; DNS en Cloudflare, modo DNS only)
  -> proxy inverso en la VM Hetzner    (TLS Let's Encrypt, SNI por nombre)
  -> túnel WireGuard 10.77.0.0/24
  -> PC local 10.77.0.2:5090           (EleosHope.Gateway en develop, frente al Api local)
```

Solo se expone el Gateway local; el Api no recibe tráfico directo de internet. PostgreSQL, RabbitMQ y Redis quedan en local y el Docker Compose solo publica sus puertos en 127.0.0.1. El entorno expuesto lleva autenticación igual que producción. Si el PC está apagado o el túnel cae, Eleos no responde: es desarrollo, no producción.

## Direcciones del túnel

- VM Hetzner: `10.77.0.1/24`, escucha UDP 51820.
- PC local: `10.77.0.2/32`, inicia la conexión saliente, `PersistentKeepalive = 25`.

## Claves

Generar en cada extremo; las privadas nunca salen de su máquina ni entran al repo.

```bash
wg genkey | tee private.key | wg pubkey > public.key
```

## VM: /etc/wireguard/wg-eleos.conf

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

Firewall de la VM: permitir UDP 51820 entrante. No hace falta NAT ni reenvío IP: el proxy inverso termina la conexión y origina otra hacia `10.77.0.2`.

## PC local (Windows, cliente WireGuard)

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

## Proxy inverso en la VM (ejemplo Caddy)

```caddyfile
mcp.eleoshope.org, auth.eleoshope.org {
    reverse_proxy 10.77.0.2:5090 {
        flush_interval -1
    }
}
```

Ambos nombres llegan al mismo Gateway local: el Gateway distingue por host y solo en `auth.eleoshope.org` enruta `/.well-known`, `/connect` y `/account` hacia el Api. Registros DNS en Cloudflare, todos apuntando a la IP de la VM: `mcp` y `auth` en DNS only (nube gris); `sala`, `www` y `@` según se active cada superficie.

`flush_interval -1` evita que el proxy retenga el streaming SSE del transporte Streamable HTTP de MCP. Con Nginx, el equivalente es `proxy_buffering off;` en la ruta del MCP.

## Paso a producción

Cuando Eleos se despliegue en la VM, el proxy cambia el destino de `10.77.0.2:5090` (Gateway local) al contenedor Gateway de Eleos en la VM; el Api sigue sin puertos publicados. La URL pública no cambia y ningún monitor reconfigura su conector. El túnel puede retirarse o quedarse para administración.
