# Notificaciones por Telegram (slice 3)

Eleos deja cada aviso en la bandeja del actor (slice 1), lo envía por
correo (slice 2) y, si la persona vinculó su Telegram, también por
Telegram con botones **Acepto / No puedo** en las propuestas de
compromiso. La bandeja sigue siendo la fuente de verdad: si Telegram
falla, el aviso no se pierde y el Worker reintenta (reentrega
idempotente, sin duplicar el aviso). Canal apagado o actor sin
vincular = no pasa nada, igual que el correo.

El mensaje es texto en español, lenguaje humano: resumen, zona
pública (nunca ubicación exacta del caso), cantidad, tramos y plazo.
El lugar exacto llega al proveedor solo tras aceptar, por los canales
logísticos existentes. La respuesta con el botón es el sí/no explícito
de la propia persona y entra por la misma lógica de
aceptar/rechazar que usa su agente; Eleos gestiona el resto.

Decisión de Arlex (2026-12-20): primero Telegram; WhatsApp después, si
este flujo funciona.

## Crear el bot (una vez, Arlex)

1. En Telegram, abre **@BotFather** y envía `/newbot`.
2. Nombre visible: `Eleos Hope`. Usuario: algo terminado en `bot`,
   por ejemplo `EleosHopeBot` (si está ocupado, el que BotFather
   acepte; ese usuario es `TELEGRAM_BOT_USERNAME`, sin `@`).
3. BotFather devuelve el **token**: es una contraseña. Va solo en el
   `.env` real (`TELEGRAM_BOT_TOKEN`), nunca en el repo ni por chat.
4. Opcional: `/setdescription` y `/setuserpic` para que el bot se
   reconozca como Eleos Hope.

## Configuración: todo en el .env

Cambiar de entorno es cambiar valores en el `.env`, nunca código:

| Variable | Develop (pruebas, túnel) | Producción (dominio) |
|---|---|---|
| `TELEGRAM_ENABLED` | `true` para probar | `true` |
| `TELEGRAM_BOT_TOKEN` | token del bot de pruebas, solo en `.env.dev` real | token del bot, solo en `.env.prod` real |
| `TELEGRAM_BOT_USERNAME` | usuario del bot sin `@` | usuario del bot sin `@` |
| `TELEGRAM_WEBHOOK_SECRET` | secreto largo aleatorio, solo en `.env.dev` real | secreto largo aleatorio, solo en `.env.prod` real |
| `TELEGRAM_PUBLIC_BASE_URL` | URL fija del túnel Dev Tunnels | `https://eleoshope.org` |

Genera el secreto del webhook una vez, por ejemplo en PowerShell:
`[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))`
(sustituye `+`, `/` y `=` si Telegram lo rechaza: acepta
`A-Z a-z 0-9 _ -`, 1–256 caracteres).

## Registrar el webhook

Telegram entrega las respuestas a `POST /telegram/webhook` en la base
pública (pasa por el Gateway como cualquier ruta pública). Se registra
una vez por entorno, con el secreto que Eleos exigirá en la cabecera
`X-Telegram-Bot-Api-Secret-Token`:

```powershell
$token = "<TELEGRAM_BOT_TOKEN de tu .env.dev>"
$secret = "<TELEGRAM_WEBHOOK_SECRET de tu .env.dev>"
$base = "https://54d63tg5-5090.uks1.devtunnels.ms"   # tu TELEGRAM_PUBLIC_BASE_URL
Invoke-RestMethod -Method Post -Uri "https://api.telegram.org/bot$token/setWebhook" -Body @{
  url = "$base/telegram/webhook"
  secret_token = $secret
  allowed_updates = '["message","callback_query"]'
}
```

Debe responder `ok: true`. En producción, lo mismo con
`$base = "https://eleoshope.org"`. Si cambia la URL del túnel, repite
el `setWebhook`. Para apagar el webhook: `deleteWebhook` en la misma
API. Sin secreto válido, Eleos rechaza la entrega (401); con el canal
desactivado, el endpoint responde 404.

## Probar el flujo en develop

1. Rellena las variables `TELEGRAM_*` en tu `.env.dev` real y pon
   `TELEGRAM_ENABLED=true`.
2. Aplica la migración `AddTelegramNotificationChannel` y recrea
   api, worker y gateway:
   `docker compose --env-file .env.dev -f docker-compose.dev.yml --profile app up -d --build --force-recreate api worker gateway`
3. Registra el webhook (arriba) apuntando al túnel.
4. Vinculación: pide a tu agente que vincule tu Telegram
   (herramienta `link_telegram`); te dará un enlace
   `https://t.me/<bot>?start=<código>` válido 30 minutos y de un solo
   uso. Ábrelo y pulsa **Start**: el bot confirma «este chat quedó
   vinculado». Cada proveedor hace lo mismo con su agente.
5. Respuesta: cuando Eleos proponga un compromiso a ese proveedor, el
   aviso llega también por Telegram con botones **Acepto / No puedo**.
   Al pulsar, el bot confirma y Eleos registra la respuesta y sigue
   la gestión (aviso al monitor, liberación de capacidad si rechaza).
   Pulsar dos veces no duplica nada: el compromiso ya respondido se
   confirma tal cual.

## Seguridad y límites

- Token y secreto solo en el `.env` real. Si el token se filtra,
  revócalo en BotFather (`/revoke`) y actualiza el `.env`.
- El código de vinculación se guarda solo como hash, caduca en
  30 minutos y funciona una vez. Un chat de Telegram se vincula a un
  solo actor; vincularlo a otro desvincula el anterior. Suspender a
  un actor elimina su vinculación.
- Sin ubicación exacta ni datos identificativos en el mensaje de
  Telegram: zona pública, como en bandeja y correo.
