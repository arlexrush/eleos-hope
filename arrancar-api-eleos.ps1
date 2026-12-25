# Eleos Hope - arranque local del Api con siembra del admin bootstrap.
# Uso (desde C:\NET_Dev\eleos-hope):
#   .\arrancar-api-eleos.ps1
# TODAS las variables se leen de .env.dev (nunca commiteado):
#   POSTGRES_DB / POSTGRES_USER / POSTGRES_PASSWORD  (las mismas de Docker)
#   AUTH_BOOTSTRAP_ADMIN_EMAIL / AUTH_BOOTSTRAP_ADMIN_PASSWORD
#   ASPNETCORE_ENVIRONMENT (opcional, por defecto Development)
#   API_URLS (opcional, por defecto http://localhost:5080)
#   AUTH_ISSUER / AUTH_RESOURCE (identidad publica OAuth/MCP; por defecto
#     el Api local directo; con tunel, la URL publica)
#   API_KNOWN_PROXIES, API_CORS_ORIGINS, AUTH_INSPECTOR_* (opcionales)
#   POSTGRES_HOST_PORT (opcional, por defecto 15432)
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
$postgresPort = if ($envDev["POSTGRES_HOST_PORT"]) { $envDev["POSTGRES_HOST_PORT"] } else { "15432" }
$env:ConnectionStrings__EleosHope = "Host=localhost;Port=$postgresPort;Database=$($envDev['POSTGRES_DB']);Username=$($envDev['POSTGRES_USER']);Password=$($envDev['POSTGRES_PASSWORD'])"
$env:Auth__BootstrapAdminEmail = $envDev["AUTH_BOOTSTRAP_ADMIN_EMAIL"]
$env:Auth__BootstrapAdminPassword = $envDev["AUTH_BOOTSTRAP_ADMIN_PASSWORD"]
$urls = if ($envDev["API_URLS"]) { $envDev["API_URLS"] } else { "http://localhost:5080" }
# Identidad publica OAuth/MCP y resto de configuracion: todo desde .env.dev.
$env:Auth__Issuer = if ($envDev["AUTH_ISSUER"]) { $envDev["AUTH_ISSUER"] } else { "http://localhost:5080/" }
$env:Auth__Resource = if ($envDev["AUTH_RESOURCE"]) { $envDev["AUTH_RESOURCE"] } else { "http://localhost:5080/mcp" }
if ($envDev["AUTH_SIGNING_CERTIFICATE_PATH"]) { $env:Auth__SigningCertificatePath = $envDev["AUTH_SIGNING_CERTIFICATE_PATH"] }
if ($envDev["AUTH_SIGNING_CERTIFICATE_PASSWORD"]) { $env:Auth__SigningCertificatePassword = $envDev["AUTH_SIGNING_CERTIFICATE_PASSWORD"] }
if ($envDev["AUTH_ENCRYPTION_CERTIFICATE_PATH"]) { $env:Auth__EncryptionCertificatePath = $envDev["AUTH_ENCRYPTION_CERTIFICATE_PATH"] }
if ($envDev["AUTH_ENCRYPTION_CERTIFICATE_PASSWORD"]) { $env:Auth__EncryptionCertificatePassword = $envDev["AUTH_ENCRYPTION_CERTIFICATE_PASSWORD"] }
$env:Security__KnownProxiesCsv = if ($envDev["API_KNOWN_PROXIES"]) { $envDev["API_KNOWN_PROXIES"] } else { "127.0.0.1,::1" }
$env:Cors__AllowedOriginsCsv = if ($envDev["API_CORS_ORIGINS"]) { $envDev["API_CORS_ORIGINS"] } else { "http://localhost:6274,http://127.0.0.1:6274" }
$env:Auth__Clients__0__ClientId = if ($envDev["AUTH_INSPECTOR_CLIENT_ID"]) { $envDev["AUTH_INSPECTOR_CLIENT_ID"] } else { "eleos-mcp-inspector" }
$env:Auth__Clients__0__DisplayName = if ($envDev["AUTH_INSPECTOR_DISPLAY_NAME"]) { $envDev["AUTH_INSPECTOR_DISPLAY_NAME"] } else { "MCP Inspector (development)" }
$env:Auth__Clients__0__RedirectUris__0 = if ($envDev["AUTH_INSPECTOR_REDIRECT_URI"]) { $envDev["AUTH_INSPECTOR_REDIRECT_URI"] } else { "http://localhost:6274/oauth/callback" }
if ($envDev["LOG_LEVEL"]) { $env:Logging__LogLevel__Default = $envDev["LOG_LEVEL"] }
$env:Logging__LogLevel__Microsoft.EntityFrameworkCore = if ($envDev["LOG_LEVEL_EF"]) { $envDev["LOG_LEVEL_EF"] } else { "Warning" }

# 4) Verificacion visible antes de arrancar (sin mostrar claves)
Write-Host "Base de datos  : $($envDev['POSTGRES_DB']) (usuario $($envDev['POSTGRES_USER']), puerto $postgresPort)"
Write-Host "Admin a sembrar: $env:Auth__BootstrapAdminEmail"
Write-Host "Clave admin    : definida en .env.dev ($($env:Auth__BootstrapAdminPassword.Length) caracteres)"
Write-Host "Entorno        : $env:ASPNETCORE_ENVIRONMENT"
Write-Host "Arrancando Api en $urls (Ctrl+C para parar)..."

# --no-launch-profile: que el launchSettings.json de Visual Studio no
# pise entorno, URLs ni variables de esta terminal.
dotnet run --project src/EleosHope.Api --no-launch-profile --urls $urls

if ($envDev["DATA_PROTECTION_KEYS_PATH"]) { $env:DataProtection__KeysPath = $envDev["DATA_PROTECTION_KEYS_PATH"] }
