# Eleos Hope - arranque local del Gateway (YARP) sin contenedor.
# Uso (desde C:\NET_Dev\eleos-hope, con el Api ya corriendo):
#   .\arrancar-gateway-eleos.ps1
# Alternativa al contenedor gateway del perfil "app" de
# docker-compose.dev.yml; no uses ambos a la vez (mismo puerto 5090).
# TODA la configuracion se lee de .env.dev (rutas incluidas):
#   GATEWAY_URLS        (por defecto http://localhost:5090)
#   GATEWAY_API_ADDRESS (por defecto http://localhost:5080/, el Api local)
#   GATEWAY_AUTH_HOST   (vacio = cualquier host; production: auth.eleoshope.org)
#   GATEWAY_ROUTE_API_PATH / _MCP_PATH / _OAUTH_METADATA_PATH / _JOIN_PATH /
#   _SITUATION_ROOM_PATH / _CONNECT_PATH / _ACCOUNT_PATH (rutas YARP)
#   GATEWAY_RATE_LIMIT_PERMIT_LIMIT / _WINDOW_SECONDS
#   GATEWAY_CLUSTER_ACTIVITY_TIMEOUT_SECONDS, GATEWAY_KNOWN_PROXIES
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
# Destino, host de auth, rutas y limites del Gateway: todo desde .env.dev.
$env:Gateway__ApiAddress = $apiAddress
foreach ($pair in @(
    @("GATEWAY_AUTH_HOST", "Gateway__AuthHost"),
    @("GATEWAY_ROUTE_ROOT_PATH", "Gateway__RootPath"),
    @("GATEWAY_ROUTE_API_PATH", "Gateway__ApiPath"),
    @("GATEWAY_ROUTE_MCP_PATH", "Gateway__McpPath"),
    @("GATEWAY_ROUTE_OAUTH_METADATA_PATH", "Gateway__OAuthMetadataPath"),
    @("GATEWAY_ROUTE_JOIN_PATH", "Gateway__JoinPath"),
    @("GATEWAY_ROUTE_SITUATION_ROOM_PATH", "Gateway__SituationRoomPath"),
    @("GATEWAY_ROUTE_CONNECT_PATH", "Gateway__ConnectPath"),
    @("GATEWAY_ROUTE_ACCOUNT_PATH", "Gateway__AccountPath"),
    @("GATEWAY_RATE_LIMIT_PERMIT_LIMIT", "Gateway__RateLimitPermitLimit"),
    @("GATEWAY_RATE_LIMIT_WINDOW_SECONDS", "Gateway__RateLimitWindowSeconds"),
    @("GATEWAY_CLUSTER_ACTIVITY_TIMEOUT_SECONDS", "Gateway__ClusterActivityTimeoutSeconds"))) {
    if ($envDev[$pair[0]]) { Set-Item -Path "Env:$($pair[1])" -Value $envDev[$pair[0]] }
}
$env:Security__KnownProxiesCsv = if ($envDev["GATEWAY_KNOWN_PROXIES"]) { $envDev["GATEWAY_KNOWN_PROXIES"] } else { "10.77.0.1,127.0.0.1,::1" }
if ($envDev["LOG_LEVEL"]) { $env:Logging__LogLevel__Default = $envDev["LOG_LEVEL"] }

# 3) Verificacion visible antes de arrancar
Write-Host "Gateway        : $urls"
Write-Host "Destino Api    : $apiAddress"
Write-Host "Entorno        : $env:ASPNETCORE_ENVIRONMENT"
Write-Host "Arrancando Gateway (Ctrl+C para parar). Prueba: $urls/health y $urls/unirse"

# --no-launch-profile: que ningun launchSettings pise entorno ni URLs.
dotnet run --project src/EleosHope.Gateway --no-launch-profile --urls $urls
