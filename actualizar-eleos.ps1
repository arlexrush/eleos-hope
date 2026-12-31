# Eleos Hope - actualizar en un solo comando.
#
# Hace, en el orden que funciona, todo lo que antes era manual:
#   1) git pull (solo avance rapido; si hay conflicto, para y lo dice)
#   2) levanta SeaweedFS (videos del flujo) y recrea api, worker y
#      gateway con Docker Compose; sube los videos que falten al
#      bucket y verifica que la Api los sirve
#   3) espera a que el Gateway responda en local (/health)
#   4) cierra el host viejo del tunel (queda muerto al recrear Docker)
#   5) relanza el tunel en una ventana nueva y verifica la URL publica
#
# Uso (desde C:\NET_Dev\eleos-hope):
#   .\actualizar-eleos.ps1              # pull + recrear + tunel
#   .\actualizar-eleos.ps1 -SinPull     # sin git pull
#   .\actualizar-eleos.ps1 -Servicios api,gateway
#
# No toca secretos: la configuracion sigue en .env.dev. Solo limpia
# variables EMAIL_* de ESTA sesion de PowerShell, porque una variable
# de sesion pisa el valor de .env.dev al interpolar Compose.

param(
    [switch]$SinPull,
    [string[]]$Servicios = @('api', 'worker', 'gateway')
)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

function Invoke-Native {
    param([string]$Exe, [string[]]$Arguments)
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        # La salida va a la consola, no al retorno: si no, la funcion
        # devuelve salida + codigo y las comparaciones -ne 0 mienten.
        & $Exe @Arguments | Out-Host
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previous
    }
    return $code
}

# Configuracion minima desde .env.dev (puerto y URL publica)
$envDev = @{}
if (Test-Path '.env.dev') {
    Get-Content '.env.dev' | ForEach-Object {
        if ($_ -match '^\s*([^#=]+)=(.*)$') { $envDev[$Matches[1].Trim()] = $Matches[2].Trim().Trim('"') }
    }
}
$port = if ($envDev['GATEWAY_HOST_PORT']) { $envDev['GATEWAY_HOST_PORT'] } else { '5090' }
$publicUrl = if ($envDev['AUTH_ISSUER']) { $envDev['AUTH_ISSUER'].TrimEnd('/') } else { $null }
$tunnelId = if ($envDev['DEVTUNNEL_ID']) { $envDev['DEVTUNNEL_ID'] } else { 'eleos-hope-dev' }

# 0) Variables de sesion que pisarian .env.dev
Get-ChildItem Env: | Where-Object { $_.Name -like 'EMAIL_*' } | ForEach-Object {
    Remove-Item "Env:$($_.Name)" -ErrorAction SilentlyContinue
}

# 1) git pull
if (-not $SinPull) {
    Write-Host '== git pull =='
    # Si la rama actual no tiene upstream y existe origin/<rama>, enlazarla
    # una vez (develop y master viven en local y en remoto).
    $branch = (& git rev-parse --abbrev-ref HEAD).Trim()
    # Sin upstream, git escribe 'fatal:' en stderr y PowerShell con
    # ErrorActionPreference Stop lo convierte en excepcion: bajarlo aqui.
    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $upstream = & git rev-parse --abbrev-ref --symbolic-full-name '@{u}' 2>$null
        $remoteBranch = & git rev-parse --verify --quiet "refs/remotes/origin/$branch" 2>$null
    } finally {
        $ErrorActionPreference = $previousPreference
    }
    if (-not $upstream -and $branch -ne 'HEAD') {
        if ($remoteBranch) {
            Write-Host "Enlazando $branch con origin/$branch (faltaba el upstream)."
            if ((Invoke-Native 'git' @('branch', "--set-upstream-to=origin/$branch", $branch)) -ne 0) {
                throw "No pude enlazar $branch con origin/$branch. Resuelve eso primero; no recree nada."
            }
        }
    }
    if ((Invoke-Native 'git' @('pull', '--ff-only')) -ne 0) {
        throw 'git pull no pudo avanzar limpio. Resuelve eso primero; no recree nada.'
    }
}

# 2) SeaweedFS primero: sin el, /unirse/videos/* responde 404 y la
# pagina y la consola se quedan sin videos (2026-12-31). Es servicio
# de datos (sin perfil app); up -d no lo recrea si ya corre.
Write-Host '== docker compose up -d seaweedfs =='
$seaweedArgs = @('compose', '--env-file', '.env.dev', '-f', 'docker-compose.dev.yml', 'up', '-d', 'seaweedfs')
if ((Invoke-Native 'docker' $seaweedArgs) -ne 0) {
    throw 'docker compose fallo levantando seaweedfs. Mira el error de arriba; el tunel no se toco.'
}

# 3) Recrear servicios
Write-Host "== docker compose up -d --build $($Servicios -join ' ') =="
$composeArgs = @('compose', '--env-file', '.env.dev', '-f', 'docker-compose.dev.yml', '--profile', 'app', 'up', '-d', '--build') + $Servicios
if ((Invoke-Native 'docker' $composeArgs) -ne 0) {
    throw 'docker compose fallo. Mira el error de arriba; el tunel no se toco.'
}

# 4) Esperar al Gateway en local antes de tocar el tunel
Write-Host "== Esperando al Gateway en http://localhost:$port/health =="
$deadline = (Get-Date).AddSeconds(180)
$healthy = $false
while ((Get-Date) -lt $deadline) {
    try {
        $resp = Invoke-WebRequest -Uri "http://localhost:$port/health" -UseBasicParsing -TimeoutSec 5
        if ($resp.StatusCode -eq 200) { $healthy = $true; break }
    } catch {
        Start-Sleep -Seconds 3
    }
}
if (-not $healthy) {
    throw "El Gateway no respondio en 180 s. Revisa: docker compose --env-file .env.dev -f docker-compose.dev.yml --profile app logs gateway api"
}
Write-Host 'Gateway en marcha.'

# 5) Videos del flujo en el bucket: sube solo los que falten. Si
# faltan los archivos fuente o las claves en .env.dev, lo dice con el
# paso exacto y sigue: la app ya esta actualizada, solo faltarian los
# videos. Publicar videos nuevos: .\subir-videos-flujo.ps1 (sin
# -SoloSiFaltan sobrescribe todas las claves).
$missingVideos = @()
foreach ($n in 1..5) {
    foreach ($ext in 'mp4', 'jpg') {
        if (-not (Test-Path "assets\flow-videos\fase-$n.$ext")) {
            $missingVideos += "assets\flow-videos\fase-$n.$ext"
        }
    }
}
if (-not $envDev['SEAWEEDFS_ACCESS_KEY'] -or -not $envDev['SEAWEEDFS_SECRET_KEY']) {
    Write-Host 'AVISO videos: faltan SEAWEEDFS_ACCESS_KEY / SEAWEEDFS_SECRET_KEY en .env.dev (copialas de .env.dev.example y cambia el secreto); no pude comprobar el bucket.'
} elseif ($missingVideos.Count -gt 0) {
    Write-Host "AVISO videos: faltan archivos fuente: $($missingVideos -join ', '). Colocalos ahi y corre .\subir-videos-flujo.ps1; si el bucket ya los tiene, se siguen viendo."
} else {
    Write-Host '== Videos del flujo: subir los que falten =='
    try {
        & (Join-Path $PSScriptRoot 'subir-videos-flujo.ps1') -SoloSiFaltan
    } catch {
        Write-Host "AVISO videos: no pude subirlos ($($_.Exception.Message)). Corre .\subir-videos-flujo.ps1 a mano."
    }
}
# Verificacion real de lo servido (Range de 1 byte, como el movil).
try {
    $videoResp = Invoke-WebRequest -Uri "http://localhost:$port/unirse/videos/fase-1.mp4" -UseBasicParsing -TimeoutSec 10 -Headers @{ Range = 'bytes=0-0' }
    if ($videoResp.StatusCode -in 200, 206) {
        Write-Host 'Videos del flujo servidos por la Api (/unirse/videos/fase-1.mp4 OK).'
    } else {
        Write-Host "AVISO videos: /unirse/videos/fase-1.mp4 respondio $($videoResp.StatusCode). Corre .\subir-videos-flujo.ps1 y revisa seaweedfs."
    }
} catch {
    Write-Host "AVISO videos: /unirse/videos/fase-1.mp4 no responde ($($_.Exception.Message)). Corre .\subir-videos-flujo.ps1 y revisa: docker compose --env-file .env.dev -f docker-compose.dev.yml logs seaweedfs"
}

# 6) Cerrar el host viejo de ESTE tunel (solo ese, ningun otro proceso)
$oldHosts = Get-CimInstance Win32_Process -Filter "Name = 'devtunnel.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -match 'host' -and $_.CommandLine -match [regex]::Escape($tunnelId) }
foreach ($proc in $oldHosts) {
    Write-Host "Cerrando host viejo del tunel (PID $($proc.ProcessId))..."
    Stop-Process -Id $proc.ProcessId -Force -ErrorAction SilentlyContinue
}
if ($oldHosts) { Start-Sleep -Seconds 2 }

# 7) Relanzar el tunel en ventana nueva y verificar la URL publica
Write-Host '== Relanzando el tunel =='
Start-Process -FilePath 'powershell.exe' -ArgumentList @(
    '-NoExit', '-ExecutionPolicy', 'Bypass', '-File',
    (Join-Path $PSScriptRoot 'arrancar-tunel-devtunnels-eleos.ps1')
) -WorkingDirectory $PSScriptRoot | Out-Null

if ($publicUrl) {
    $deadline = (Get-Date).AddSeconds(90)
    $ok = $false
    while ((Get-Date) -lt $deadline) {
        try {
            $resp = Invoke-WebRequest -Uri "$publicUrl/unirse" -UseBasicParsing -TimeoutSec 10 -MaximumRedirection 5
            if ($resp.StatusCode -eq 200) { $ok = $true; break }
        } catch {
            Start-Sleep -Seconds 3
        }
    }
    if ($ok) {
        Write-Host "Listo: $publicUrl/unirse responde 200. Eleos esta actualizado y alcanzable."
    } else {
        Write-Host "El tunel se lanzo pero $publicUrl/unirse aun no responde 200."
        Write-Host 'Mira la ventana nueva del tunel: ahi dice si el host arranco o si falta sesion.'
    }
} else {
    Write-Host 'Tunel lanzado en ventana nueva (sin AUTH_ISSUER en .env.dev no pude verificar la URL publica).'
}
