# Eleos Hope - persistent free tunnel with Microsoft Dev Tunnels.
# Fixed public URL without buying a domain (like Kynakee's fixed ngrok
# host): the tunnel is created once with a chosen ID and reused forever,
# so AUTH_ISSUER/AUTH_RESOURCE are set only once.
#
# Usage (from C:\NET_Dev\eleos-hope, Gateway running on 5090):
#   .\arrancar-tunel-devtunnels-eleos.ps1
#
# First time only:
#   winget install --id Microsoft.devtunnel
#   devtunnel user login -g        # GitHub login (-g)
# The script resolves devtunnel even if this terminal's PATH is stale,
# checks the Gateway answers /health, creates the persistent tunnel if
# it does not exist yet (first run: "Tunnel not found" is expected, not
# a failure), ensures the Gateway port and anonymous access, writes
# AUTH_ISSUER/AUTH_RESOURCE into .env.dev if they do not match the
# fixed URL, hosts the tunnel and verifies <url>/unirse.
# Ctrl+C stops the host; the tunnel and its URL stay saved.
#
# Variables in .env.dev:
#   DEVTUNNEL_ID=eleos-hope-dev    # chosen ID; defines the fixed URL
#   GATEWAY_HOST_PORT=5090         # local Gateway port
#
# Resulting URL: https://<DEVTUNNEL_ID>-5090.<region>.devtunnels.ms
#
# Honest limits: public preview service, meant for development (no SLA,
# not production); 5 GB/month bandwidth and 10 tunnels per user.
# Anonymous access is required so external agents can reach Eleos;
# security remains the Api OAuth. A tunnel idle for 30 days is deleted.

$ErrorActionPreference = "Stop"

# Run a native command whose stderr / non-zero exit may be expected
# (e.g. "Tunnel not found" on first run). In Windows PowerShell 5.1,
# $ErrorActionPreference = "Stop" turns native stderr into a terminating
# NativeCommandError even when redirected to $null, so drop to Continue
# for the call and decide by $LASTEXITCODE. Works in 5.1 and 7.
function Invoke-Native {
    param([string]$Exe, [string[]]$Arguments)
    $previous = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        $output = & $Exe @Arguments 2>&1 | Out-String
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previous
    }
    return [pscustomobject]@{ ExitCode = $code; Output = $output }
}

# Resolve devtunnel without trusting this terminal's PATH: current PATH,
# PATH refreshed from the registry (Machine + User), then the WinGet
# Packages folder as a last resort.
function Resolve-DevTunnel {
    $cmd = Get-Command devtunnel -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $machine = [Environment]::GetEnvironmentVariable('Path', 'Machine')
    $user = [Environment]::GetEnvironmentVariable('Path', 'User')
    $env:Path = @($machine, $user) -join ';'
    $cmd = Get-Command devtunnel -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $packages = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages'
    if (Test-Path $packages) {
        $found = Get-ChildItem $packages -Directory -Filter 'Microsoft.devtunnel_*' -ErrorAction SilentlyContinue |
            ForEach-Object { Join-Path $_.FullName 'devtunnel.exe' } |
            Where-Object { Test-Path $_ } | Select-Object -First 1
        if ($found) { return $found }
    }
    return $null
}

# 1) Configuration from .env.dev (single source)
$envDev = @{}
if (Test-Path ".env.dev") {
    Get-Content ".env.dev" | ForEach-Object {
        if ($_ -match '^\s*([^#=]+)=(.*)$') { $envDev[$Matches[1].Trim()] = $Matches[2].Trim().Trim('"') }
    }
}
$port = if ($envDev["GATEWAY_HOST_PORT"]) { $envDev["GATEWAY_HOST_PORT"] } elseif ($envDev["GATEWAY_PORT"]) { $envDev["GATEWAY_PORT"] } else { "5090" }
$tunnelId = if ($envDev["DEVTUNNEL_ID"]) { $envDev["DEVTUNNEL_ID"] } else { "eleos-hope-dev" }

# 2) CLI present (resolved without PATH) and signed in
$devtunnel = Resolve-DevTunnel
if (-not $devtunnel) {
    throw "No se encontro devtunnel. Instalalo con: winget install --id Microsoft.devtunnel"
}
$user = Invoke-Native $devtunnel @('user', 'show')
if ($user.ExitCode -ne 0) {
    throw "Sin sesion en Dev Tunnels. Inicia sesion una vez con: devtunnel user login -g"
}

# 3) Gateway must answer before opening the tunnel; create nothing if not
try {
    $health = Invoke-WebRequest -Uri "http://localhost:$port/health" -UseBasicParsing -TimeoutSec 5
    if ($health.StatusCode -ne 200) { throw "HTTP $($health.StatusCode)" }
} catch {
    Write-Host "El Gateway no responde en http://localhost:$port/health"
    Write-Host "Levanta primero la aplicacion con el perfil app:"
    Write-Host "  docker compose --env-file .env.dev -f docker-compose.dev.yml --profile app up -d --build"
    Write-Host "y vuelve a ejecutar este script. No se creo nada."
    exit 1
}

# 4) Persistent tunnel: create only if it does not exist (idempotent).
#    First run: "Tunnel not found" is the expected path, not a failure.
$show = Invoke-Native $devtunnel @('show', $tunnelId)
if ($show.ExitCode -ne 0) {
    Write-Host "Creando tunel persistente '$tunnelId' con acceso anonimo..."
    $create = Invoke-Native $devtunnel @('create', $tunnelId, '--allow-anonymous')
    if ($create.ExitCode -ne 0) {
        Write-Host $create.Output
        throw "devtunnel create fallo. Si el ID esta ocupado por otra cuenta, elige otro DEVTUNNEL_ID en .env.dev."
    }
    $show = Invoke-Native $devtunnel @('show', $tunnelId)
}

# 5) Gateway port and anonymous access (idempotent: if they already
#    exist the CLI warns and we continue)
Invoke-Native $devtunnel @('port', 'create', $tunnelId, '-p', $port, '--protocol', 'http') | Out-Null
Invoke-Native $devtunnel @('access', 'create', $tunnelId, '--anonymous') | Out-Null

# 6) Fixed public URL from `devtunnel show` output; prefer the port URL
$show = Invoke-Native $devtunnel @('show', $tunnelId)
$url = $null
$matches = [regex]::Matches($show.Output, 'https://[A-Za-z0-9.-]+\.devtunnels\.ms')
foreach ($m in $matches) {
    if ($m.Value -match "-$port\.") { $url = $m.Value; break }
}
if (-not $url -and $matches.Count -gt 0) {
    # Only a tunnel-level URL was listed: insert the port per the
    # documented format https://<id>-<port>.<region>.devtunnels.ms
    $url = $matches[0].Value -replace "^(https://$([regex]::Escape($tunnelId)))\.", "`$1-$port."
}

# 7) Write AUTH_ISSUER/AUTH_RESOURCE into .env.dev only if they do not
#    already match; every other line stays byte-identical.
if ($url -and (Test-Path ".env.dev")) {
    $issuer = "$url/"
    $resource = "$url/mcp"
    if ($envDev["AUTH_ISSUER"] -ne $issuer -or $envDev["AUTH_RESOURCE"] -ne $resource) {
        $lines = Get-Content ".env.dev"
        $seenIssuer = $false; $seenResource = $false
        $lines = $lines | ForEach-Object {
            if ($_ -match '^\s*AUTH_ISSUER=') { $seenIssuer = $true; "AUTH_ISSUER=$issuer" }
            elseif ($_ -match '^\s*AUTH_RESOURCE=') { $seenResource = $true; "AUTH_RESOURCE=$resource" }
            else { $_ }
        }
        if (-not $seenIssuer) { $lines += "AUTH_ISSUER=$issuer" }
        if (-not $seenResource) { $lines += "AUTH_RESOURCE=$resource" }
        Set-Content ".env.dev" $lines -Encoding UTF8
        Write-Host "Actualizado .env.dev: AUTH_ISSUER=$issuer AUTH_RESOURCE=$resource"
        Write-Host "Reinicia Api/Gateway para que tomen la URL publica:"
        Write-Host "  docker compose --env-file .env.dev -f docker-compose.dev.yml --profile app up -d"
    }
}

# 8) Host in the background so we can verify <url>/unirse, then wait.
#    Ctrl+C stops the host; the tunnel and its URL stay saved.
Write-Host "Gateway local  : http://localhost:$port"
Write-Host "Tunel          : $tunnelId (URL fija entre arranques)"
if ($url) {
    Write-Host "URL publica    : $url"
    Write-Host "Conecta tu agente con $url/mcp"
}
Write-Host "Ctrl+C para cerrar el host (el tunel y su URL quedan guardados)."

$hostProcess = Start-Process -FilePath $devtunnel -ArgumentList @('host', $tunnelId) -NoNewWindow -PassThru
try {
    if ($url) {
        $ok = $false
        foreach ($attempt in 1..15) {
            Start-Sleep -Seconds 2
            if ($hostProcess.HasExited) { break }
            try {
                $resp = Invoke-WebRequest -Uri "$url/unirse" -UseBasicParsing -TimeoutSec 10 -MaximumRedirection 5
                if ($resp.StatusCode -eq 200) { $ok = $true; break }
            } catch {
                # Tunnel may still be warming up, or Microsoft's
                # anti-phishing interstitial answers first in browsers;
                # non-GET/agent traffic skips it. Keep retrying briefly.
            }
        }
        if ($ok) {
            Write-Host "Verificado: $url/unirse responde 200."
        } else {
            Write-Host "No se pudo verificar $url/unirse todavia; compruebalo en el navegador (puede pedir Continue una vez)."
        }
    }
    Wait-Process -Id $hostProcess.Id
} finally {
    if (-not $hostProcess.HasExited) {
        Stop-Process -Id $hostProcess.Id -ErrorAction SilentlyContinue
    }
}
