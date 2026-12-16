# Eleos Hope - tunel rapido sin dominio (Cloudflare Quick Tunnel).
# Uso (desde C:\NET_Dev\eleos-hope, con el Gateway ya corriendo en 5090):
#   .\arrancar-tunel-rapido-eleos.ps1
# Requiere cloudflared instalado (gratis, sin cuenta para quick tunnels):
#   winget install --id Cloudflare.cloudflared
# Publica el Gateway local en una URL https://*.trycloudflare.com
# aleatoria. OJO, limites honestos:
#   - La URL cambia en cada arranque: hay que ponerla en .env.dev
#     (AUTH_ISSUER / AUTH_RESOURCE) y reiniciar Api/Gateway, y el agente
#     debe reconectar su conector con la URL nueva.
#   - El streaming SSE del MCP puede estar limitado en quick tunnels:
#     verificarlo con la prueba real de conexion del agente.
#   - Solo desarrollo. Nunca production: para eso, dominio + WireGuard
#     (docs/wireguard-dev-tunnel.md).
# Variable en .env.dev: GATEWAY_HOST_PORT (por defecto 5090; GATEWAY_PORT se acepta como alias).

$ErrorActionPreference = "Stop"

# 1) Puerto del Gateway desde .env.dev si aplica
$envDev = @{}
if (Test-Path ".env.dev") {
    Get-Content ".env.dev" | ForEach-Object {
        if ($_ -match '^\s*([^#=]+)=(.*)$') { $envDev[$Matches[1].Trim()] = $Matches[2].Trim().Trim('"') }
    }
}
$port = if ($envDev["GATEWAY_HOST_PORT"]) { $envDev["GATEWAY_HOST_PORT"] } elseif ($envDev["GATEWAY_PORT"]) { $envDev["GATEWAY_PORT"] } else { "5090" }

# 2) cloudflared presente o instrucciones claras
if (-not (Get-Command cloudflared -ErrorAction SilentlyContinue)) {
    throw "No se encontro cloudflared. Instalalo con: winget install --id Cloudflare.cloudflared"
}

# 3) Aviso de la secuencia completa antes de abrir el tunel
Write-Host "Gateway local  : http://localhost:$port"
Write-Host "Abriendo tunel rapido. Cuando aparezca la URL https://*.trycloudflare.com:"
Write-Host "  1. Ponla en .env.dev:  AUTH_ISSUER=<url>/   AUTH_RESOURCE=<url>/mcp"
Write-Host "  2. Reinicia Api/Gateway (compose perfil app o scripts)."
Write-Host "  3. Prueba <url>/unirse y conecta tu agente con <url>/mcp."
Write-Host "Ctrl+C para cerrar el tunel (la URL deja de existir)."

cloudflared tunnel --url "http://localhost:$port"
