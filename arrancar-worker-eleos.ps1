# Eleos Hope - arranque local del Worker (Wolverine/RabbitMQ).
# Uso (desde C:\NET_Dev\eleos-hope, en una SEGUNDA terminal, con el Api
# ya corriendo en la primera):
#   .\arrancar-worker-eleos.ps1
# TODAS las variables se leen de .env.dev (nunca commiteado), igual que
# arrancar-api-eleos.ps1:
#   POSTGRES_DB / POSTGRES_USER / POSTGRES_PASSWORD  (las mismas de Docker)
#   RABBITMQ_DEFAULT_USER / RABBITMQ_DEFAULT_PASS    (las mismas de Docker)
#   ASPNETCORE_ENVIRONMENT (opcional, por defecto Development)
# Puertos locales de docker-compose.dev.yml: PostgreSQL 15432, RabbitMQ 25672.

$ErrorActionPreference = "Stop"

# 1) Leer .env.dev completo
if (-not (Test-Path ".env.dev")) { throw "No existe .env.dev en esta carpeta" }
$envDev = @{}
Get-Content ".env.dev" | ForEach-Object {
    if ($_ -match '^\s*([^#=]+)=(.*)$') { $envDev[$Matches[1].Trim()] = $Matches[2].Trim().Trim('"') }
}

# 2) Variables obligatorias: si falta alguna, se dice cual y no se arranca
$required = @("POSTGRES_DB", "POSTGRES_USER", "POSTGRES_PASSWORD",
              "RABBITMQ_DEFAULT_USER", "RABBITMQ_DEFAULT_PASS")
$missing = $required | Where-Object { -not $envDev[$_] }
if ($missing) {
    throw "Faltan en .env.dev: $($missing -join ', '). Anadelas y vuelve a ejecutar."
}

# 3) Variables del Worker, todas desde .env.dev y en este proceso.
#    Usuario y clave de RabbitMQ van URL-codificados: si la clave lleva
#    caracteres especiales (@, #, /, etc.) sin codificar, la URI amqp://
#    se rompe y RabbitMQ responde ACCESS_REFUSED.
$env:ASPNETCORE_ENVIRONMENT = if ($envDev["ASPNETCORE_ENVIRONMENT"]) { $envDev["ASPNETCORE_ENVIRONMENT"] } else { "Development" }
# Generic host (Worker) reads DOTNET_ENVIRONMENT; without it Wolverine
# assumes Production and demands pre-generated handler code.
$env:DOTNET_ENVIRONMENT = $env:ASPNETCORE_ENVIRONMENT
$env:ConnectionStrings__EleosHope = "Host=localhost;Port=15432;Database=$($envDev['POSTGRES_DB']);Username=$($envDev['POSTGRES_USER']);Password=$($envDev['POSTGRES_PASSWORD'])"
$rabbitUser = [uri]::EscapeDataString($envDev["RABBITMQ_DEFAULT_USER"])
$rabbitPass = [uri]::EscapeDataString($envDev["RABBITMQ_DEFAULT_PASS"])
$env:ConnectionStrings__RabbitMq = "amqp://${rabbitUser}:${rabbitPass}@localhost:25672"

# 4) Verificacion visible antes de arrancar (sin mostrar claves)
Write-Host "Base de datos  : $($envDev['POSTGRES_DB']) (usuario $($envDev['POSTGRES_USER']), puerto 15432)"
Write-Host "RabbitMQ       : usuario $($envDev['RABBITMQ_DEFAULT_USER']), puerto 25672"
Write-Host "Entorno        : $env:ASPNETCORE_ENVIRONMENT"
Write-Host "Arrancando Worker (Ctrl+C para parar). Deja esta terminal abierta:"
Write-Host "aqui debe aparecer 'Relayed CaseReported ...' cuando el Api reciba un caso."

# --no-launch-profile: que ningun launchSettings pise entorno ni variables.
dotnet run --project src/EleosHope.Worker --no-launch-profile
