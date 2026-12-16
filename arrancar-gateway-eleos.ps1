# Eleos Hope - arranque local del Gateway (YARP) sin contenedor.
# Uso (desde C:\NET_Dev\eleos-hope, con el Api ya corriendo):
#   .\arrancar-gateway-eleos.ps1
# Alternativa al contenedor gateway del perfil "app" de
# docker-compose.dev.yml; no uses ambos a la vez (mismo puerto 5090).
# Variables opcionales leidas de .env.dev:
#   GATEWAY_URLS        (por defecto http://localhost:5090)
#   GATEWAY_API_ADDRESS (por defecto http://localhost:5080/, el Api local)
#   ASPNETCORE_ENVIRONMENT (por defecto Development)
# El Gateway es la puerta unica: enruta /mcp, /api, /.well-known, /unirse
# y /sala hacia el Api, y en el host auth.eleoshope.org tambien /connect
# y /account. Es el destino del tunel WireGuard (docs/wireguard-dev-tunnel.md).

$ErrorActionPreference = "Stop"

# 1) Leer .env.dev si existe (el Gateway no necesita secretos)
$envDev = @{}
if (Test-Path ".env.dev") {
    Get-Content ".env.dev" | ForEach-Object {
        if ($_ -match '^\s*([^#=]+)=(.*)$') { $envDev[$Matches[1].Trim()] = $Matches[2].Trim().Trim('"') }
    }
}

# 2) Variables del Gateway, todas desde .env.dev y en este proceso
$env:ASPNETCORE_ENVIRONMENT = if ($envDev["ASPNETCORE_ENVIRONMENT"]) { $envDev["ASPNETCORE_ENVIRONMENT"] } else { "Development" }
$env:DOTNET_ENVIRONMENT = $env:ASPNETCORE_ENVIRONMENT
$urls = if ($envDev["GATEWAY_URLS"]) { $envDev["GATEWAY_URLS"] } else { "http://localhost:5090" }
$apiAddress = if ($envDev["GATEWAY_API_ADDRESS"]) { $envDev["GATEWAY_API_ADDRESS"] } else { "http://localhost:5080/" }
# Destino del cluster YARP por entorno: nunca localhost fijo en el codigo.
# El id del cluster lleva guion (eleos-api): se fija con Set-Item.
Set-Item -Path 'Env:ReverseProxy__Clusters__eleos-api__Destinations__primary__Address' -Value $apiAddress

# 3) Verificacion visible antes de arrancar
Write-Host "Gateway        : $urls"
Write-Host "Destino Api    : $apiAddress"
Write-Host "Entorno        : $env:ASPNETCORE_ENVIRONMENT"
Write-Host "Arrancando Gateway (Ctrl+C para parar). Prueba: $urls/health y $urls/unirse"

# --no-launch-profile: que ningun launchSettings pise entorno ni URLs.
dotnet run --project src/EleosHope.Gateway --no-launch-profile --urls $urls
