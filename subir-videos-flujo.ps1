# Sube UNA vez los 5 vídeos de fases (y sus pósters) a SeaweedFS local.
# Idempotente: crea el bucket si falta y sobrescribe las mismas claves;
# ejecutarlo de nuevo no duplica ni regenera nada (Arlex, 2026-12-29).
# Requiere: SeaweedFS levantado (docker compose ... up -d seaweedfs)
# y curl.exe con --aws-sigv4 (Windows 10/11 actualizado lo trae).
# Configuración solo desde .env.dev; ningún secreto en este script.
# -SoloSiFaltan: sube solo las claves ausentes en el bucket (lo usa
# actualizar-eleos.ps1 en cada actualización sin re-subir 38 MB);
# sin el interruptor sobrescribe todas, que es como se publican
# vídeos nuevos.
param([switch]$SoloSiFaltan)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$envFile = Join-Path $root '.env.dev'
if (-not (Test-Path $envFile)) { throw "Falta .env.dev (copia .env.dev.example y ajusta SEAWEEDFS_SECRET_KEY)." }
$cfg = @{}
Get-Content $envFile | ForEach-Object {
    if ($_ -match '^\s*([A-Z0-9_]+)=(.*)$') { $cfg[$Matches[1]] = $Matches[2].Trim().Trim('"') }
}
$port = if ($cfg.SEAWEEDFS_HOST_PORT) { $cfg.SEAWEEDFS_HOST_PORT } else { '18333' }
$bucket = if ($cfg.MEDIA_BUCKET) { $cfg.MEDIA_BUCKET } else { 'eleos-media' }
$prefix = if ($cfg.MEDIA_FLOW_VIDEOS_PREFIX) { $cfg.MEDIA_FLOW_VIDEOS_PREFIX } else { 'flow-videos' }
$key = $cfg.SEAWEEDFS_ACCESS_KEY; $secret = $cfg.SEAWEEDFS_SECRET_KEY
if (-not $key -or -not $secret) { throw "Faltan SEAWEEDFS_ACCESS_KEY / SEAWEEDFS_SECRET_KEY en .env.dev." }
$base = "http://127.0.0.1:$port"
$sig = @('--aws-sigv4', 'aws:amz:us-east-1:s3', '--user', "${key}:${secret}")

# Espera a que SeaweedFS responda (máx. ~60 s).
$ready = $false
foreach ($try in 1..30) {
    curl.exe -s -o NUL "$base/" ; if ($LASTEXITCODE -eq 0) { $ready = $true; break }
    Start-Sleep -Seconds 2
}
if (-not $ready) { throw "SeaweedFS no responde en $base. Levántalo: docker compose --env-file .env.dev -f docker-compose.dev.yml up -d seaweedfs" }

# Bucket (409 si ya existe = bien, idempotente).
$code = curl.exe -s -o NUL -w '%{http_code}' @sig -X PUT "$base/$bucket"
if ($code -notin '200','409') { throw "Crear bucket $bucket falló: HTTP $code" }

foreach ($n in 1..5) {
    foreach ($ext in 'mp4','jpg') {
        if ($SoloSiFaltan) {
            $head = curl.exe -s -o NUL -w '%{http_code}' @sig -I `
                "$base/$bucket/$prefix/fase-$n.$ext"
            if ($head -eq '200') {
                Write-Host "Ya está fase-$n.$ext"
                continue
            }
        }
        $file = Join-Path $root "assets\flow-videos\fase-$n.$ext"
        if (-not (Test-Path $file)) { throw "Falta $file" }
        $type = if ($ext -eq 'mp4') { 'video/mp4' } else { 'image/jpeg' }
        $code = curl.exe -s -o NUL -w '%{http_code}' @sig -X PUT `
            -H "Content-Type: $type" --data-binary "@$file" `
            "$base/$bucket/$prefix/fase-$n.$ext"
        if ($code -ne '200') { throw "Subir fase-$n.$ext falló: HTTP $code" }
        Write-Host "OK fase-$n.$ext"
    }
}
Write-Host "Vídeos en $bucket/$prefix. La Api los sirve en /unirse/videos/fase-N.mp4"
