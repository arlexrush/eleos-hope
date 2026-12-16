# Eleos Hope - arranque local del Api con siembra del admin bootstrap.
# Uso (desde C:\NET_Dev\eleos-hope):
#   .\arrancar-api-eleos.ps1
# TODAS las variables se leen de .env.dev (nunca commiteado):
#   POSTGRES_DB / POSTGRES_USER / POSTGRES_PASSWORD  (las mismas de Docker)
#   AUTH_BOOTSTRAP_ADMIN_EMAIL / AUTH_BOOTSTRAP_ADMIN_PASSWORD
#   ASPNETCORE_ENVIRONMENT (opcional, por defecto Development)
#   API_URLS (opcional, por defecto http://localhost:5080)
# Arranca el Api en ESTA misma terminal, sin launchSettings, para que
# ninguna variable se pierda entre terminales ni la pise Visual Studio.

$ErrorActionPreference = "Stop"

# 1) Leer .env.dev completo
if (-not (Test-Path ".env.dev")) { throw "No existe .env.dev en esta carpeta" }
$envDev = @{}
Get-Content ".env.dev" | ForEach-Object {
    if ($_ -match '^\s*([^#=]+)=(.*)$') { $envDev[$Matches[1].Trim()] = $Matches[2].Trim().Trim('"') }
}

# 2) Variables obligatorias: si falta alguna, se dice cual y no se arranca
$required = @("POSTGRES_DB", "POSTGRES_USER", "POSTGRES_PASSWORD",
              "AUTH_BOOTSTRAP_ADMIN_EMAIL", "AUTH_BOOTSTRAP_ADMIN_PASSWORD")
$missing = $required | Where-Object { -not $envDev[$_] }
if ($missing) {
    throw "Faltan en .env.dev: $($missing -join ', '). Anadelas y vuelve a ejecutar."
}

# 3) Variables del Api, todas desde .env.dev y en este proceso
$env:ASPNETCORE_ENVIRONMENT = if ($envDev["ASPNETCORE_ENVIRONMENT"]) { $envDev["ASPNETCORE_ENVIRONMENT"] } else { "Development" }
# Generic host (Worker) reads DOTNET_ENVIRONMENT; without it Wolverine
# assumes Production and demands pre-generated handler code.
$env:DOTNET_ENVIRONMENT = $env:ASPNETCORE_ENVIRONMENT
$env:ConnectionStrings__EleosHope = "Host=localhost;Port=15432;Database=$($envDev['POSTGRES_DB']);Username=$($envDev['POSTGRES_USER']);Password=$($envDev['POSTGRES_PASSWORD'])"
$env:Auth__BootstrapAdminEmail = $envDev["AUTH_BOOTSTRAP_ADMIN_EMAIL"]
$env:Auth__BootstrapAdminPassword = $envDev["AUTH_BOOTSTRAP_ADMIN_PASSWORD"]
$urls = if ($envDev["API_URLS"]) { $envDev["API_URLS"] } else { "http://localhost:5080" }

# 4) Verificacion visible antes de arrancar (sin mostrar claves)
Write-Host "Base de datos  : $($envDev['POSTGRES_DB']) (usuario $($envDev['POSTGRES_USER']), puerto 15432)"
Write-Host "Admin a sembrar: $env:Auth__BootstrapAdminEmail"
Write-Host "Clave admin    : definida en .env.dev ($($env:Auth__BootstrapAdminPassword.Length) caracteres)"
Write-Host "Entorno        : $env:ASPNETCORE_ENVIRONMENT"
Write-Host "Arrancando Api en $urls (Ctrl+C para parar)..."

# --no-launch-profile: que el launchSettings.json de Visual Studio no
# pise entorno, URLs ni variables de esta terminal.
dotnet run --project src/EleosHope.Api --no-launch-profile --urls $urls
