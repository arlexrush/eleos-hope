# Vídeos del flujo en SeaweedFS local

Decisión de Arlex (2026-12-29): encima del flujo guiado automático de 5 fases va
un vídeo por fase —1 escanea el QR con el móvil, 2 aparecen los 4
robots agente y elige uno, 3 el robot elegido escribe código y
construye la consola, 4 se registra en el ordenador, 5 atiende a la
persona en situación de calle hablando con su agente por el móvil—.
Los vídeos se generan una sola vez y se guardan en almacenamiento
compatible con S3 en local para no regenerarlos: **SeaweedFS**
(gratuito, Apache 2.0). MinIO quedó descartado porque su edición
comunitaria ya no tiene soporte.

## Cómo queda

- Servicio `seaweedfs` en `docker-compose.dev.yml` (un nodo,
  `weed server -s3`, volumen propio `seaweedfs-data`). Puerto S3 solo
  en loopback (`127.0.0.1:18333` por defecto), nunca por el túnel.
- Bucket `eleos-media`, claves `flow-videos/fase-1.mp4` …
  `fase-5.mp4` y pósters `fase-N.jpg`. Fuentes en el repo:
  `assets/flow-videos/`.
- El bucket **no es público**: la identidad anónima solo puede leer
  `eleos-media` dentro de la red interna, y la Api sirve los vídeos
  en `/unirse/videos/fase-N.mp4` (con Range para móvil). Escribir
  exige la clave admin de `.env.dev`. Así no se expone ningún puerto
  nuevo y la consola usa la misma URL pública de Eleos.
- Página `/unirse`: reproductor encima del camino de 5 nodos. El
  flujo es **automático** (Arlex, 2026-12-29): el vídeo empieza solo
  al cargar y, al terminar, avanza solo a la siguiente fase con
  nodo, progreso y texto sincronizados; al terminar la fase 5 vuelve
  solo a la fase 1 y sigue en bucle continuo, sin parar (Arlex,
  2026-12-29). Sin botones Atrás ni Empezar/Siguiente
  (Arlex, 2026-12-29): tocar un nodo solo salta manualmente
  y tocar el vídeo lo pausa/reanuda. Autoplay silenciado
  con controles y póster por fase; con `prefers-reduced-motion` no
  hay autoplay ni avance automático, y si el vídeo no carga, aviso
  breve y el flujo sigue funcionando.
- Especificación de consola v1.25: misma norma automática con bucle continuo y sin botones Atrás/Siguiente; ningún agente
  regenera los vídeos ni los descarga de servicios externos.

## Qué correr en el PC (una vez)

```powershell
git pull origin develop
# En .env.dev: añade las variables SEAWEEDFS_* / MEDIA_* de
# .env.dev.example y cambia SEAWEEDFS_SECRET_KEY por un valor propio.
docker compose --env-file .env.dev -f docker-compose.dev.yml up -d seaweedfs
.\subir-videos-flujo.ps1
.\actualizar-eleos.ps1
```

`subir-videos-flujo.ps1` es idempotente: crea el bucket si falta y
sobrescribe las mismas claves. Solo hay que repetirlo si cambian los
vídeos. Verificación: abrir `/unirse` y recorrer las 5 fases; cada
una muestra su vídeo encima del flujo.
