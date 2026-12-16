# Eleos Hope - tunel persistente gratuito con Microsoft Dev Tunnels.
# URL publica FIJA sin comprar dominio (como el host fijo de ngrok de
# Kynakee): el tunel se crea una vez con un ID elegido y se reutiliza
# siempre, asi AUTH_ISSUER/AUTH_RESOURCE se ponen una sola vez.
#
# Uso (desde C:\NET_Dev\eleos-hope, con el Gateway corriendo en 5090):
#   .\arrancar-tunel-devtunnels-eleos.ps1
#
# Primera vez (una sola vez):
#   winget install Microsoft.devtunnel
#   devtunnel user login -g        # login con GitHub (-g)
# El script crea el tunel persistente si no existe (devtunnel create),
# asegura el puerto del Gateway y el acceso anonimo, y levanta el host.
# Las siguientes veces solo levanta el host: misma URL siempre.
#
# Variables en .env.dev:
#   DEVTUNNEL_ID=eleos-hope-dev    # ID elegido; define la URL fija
#   GATEWAY_HOST_PORT=5090         # puerto local del Gateway
#
# URL resultante: https://<DEVTUNNEL_ID>-5090.<region>.devtunnels.ms
# Ponla una vez en .env.dev y reinicia Api/Gateway:
#   AUTH_ISSUER=https://<DEVTUNNEL_ID>-5090.<region>.devtunnels.ms/
#   AUTH_RESOURCE=https://<DEVTUNNEL_ID>-5090.<region>.devtunnels.ms/mcp
#
# Limites honestos: servicio en public preview, pensado para desarrollo
# (sin SLA, no production); 5 GB/mes de ancho de banda por usuario y
# 10 tuneles por usuario. El acceso anonimo es necesario para que los
# agentes externos entren; la seguridad sigue siendo el OAuth del Api.
# Un tunel sin actividad se borra tras 30 dias: usalo o recrealo.

$ErrorActionPreference = "Stop"

# 1) Configuracion desde .env.dev (unica fuente)
$envDev = @{}
if (Test-Path ".env.dev") {
    Get-Content ".env.dev" | ForEach-Object {
        if ($_ -match '^\s*([^#=]+)=(.*)$') { $envDev[$Matches[1].Trim()] = $Matches[2].Trim().Trim('"') }
    }
}
$port = if ($envDev["GATEWAY_HOST_PORT"]) { $envDev["GATEWAY_HOST_PORT"] } elseif ($envDev["GATEWAY_PORT"]) { $envDev["GATEWAY_PORT"] } else { "5090" }
$tunnelId = if ($envDev["DEVTUNNEL_ID"]) { $envDev["DEVTUNNEL_ID"] } else { "eleos-hope-dev" }

# 2) CLI presente y sesion iniciada
if (-not (Get-Command devtunnel -ErrorAction SilentlyContinue)) {
    throw "No se encontro devtunnel. Instalalo con: winget install Microsoft.devtunnel"
}
devtunnel user show *> $null
if ($LASTEXITCODE -ne 0) {
    throw "Sin sesion en Dev Tunnels. Inicia sesion una vez con: devtunnel user login -g"
}

# 3) Tunel persistente: crear solo si no existe (idempotente)
devtunnel show $tunnelId *> $null
if ($LASTEXITCODE -ne 0) {
    Write-Host "Creando tunel persistente '$tunnelId' con acceso anonimo..."
    devtunnel create $tunnelId --allow-anonymous
    if ($LASTEXITCODE -ne 0) { throw "devtunnel create fallo. Si el ID esta ocupado por otra cuenta, elige otro DEVTUNNEL_ID en .env.dev." }
}

# 4) Puerto del Gateway y acceso anonimo (idempotentes: si ya existen,
#    el CLI avisa y seguimos)
devtunnel port create $tunnelId -p $port --protocol http *> $null
devtunnel access create $tunnelId --anonymous *> $null

# 5) Host: la URL fija aparece como https://<id>-<puerto>.<region>.devtunnels.ms
Write-Host "Gateway local  : http://localhost:$port"
Write-Host "Tunel          : $tunnelId (URL fija entre arranques)"
Write-Host "Al aparecer la URL https://$tunnelId-$port.<region>.devtunnels.ms, ponla UNA vez en .env.dev:"
Write-Host "  AUTH_ISSUER=<url>/   AUTH_RESOURCE=<url>/mcp"
Write-Host "y reinicia Api/Gateway. Prueba <url>/unirse y conecta tu agente con <url>/mcp."
Write-Host "Ctrl+C para cerrar el host (el tunel y su URL quedan guardados)."

devtunnel host $tunnelId
