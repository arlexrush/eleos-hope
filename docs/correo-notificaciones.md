# Correo de notificaciones (slice 2)

Eleos deja cada aviso en la bandeja del actor (slice 1, su agente lo
recoge con `list_my_notifications`) y además lo envía por correo a la
dirección registrada del actor, para que se entere aunque su agente
esté cerrado. La bandeja sigue siendo la fuente de verdad: si el
correo falla, el aviso no se pierde y el Worker reintenta el envío
(reentrega idempotente, sin duplicar el aviso).

El correo es texto plano en español, lenguaje humano: resumen, zona
pública (nunca ubicación exacta), cantidad, tramos logísticos,
caducidad y enlace a `/unirse` en la base pública configurada. Sin
datos identificativos de la persona afectada.

## Configuración: todo en el .env

Cambiar de entorno es cambiar valores en el `.env`, nunca código:

| Variable | Develop (pruebas, túnel) | Producción (dominio) |
|---|---|---|
| `EMAIL_ENABLED` | `true` para probar | `true` |
| `EMAIL_SMTP_HOST` | Outlook de Arlex: `smtp-mail.outlook.com` (personal) o `smtp.office365.com` (empresarial) | el del proveedor elegido |
| `EMAIL_SMTP_PORT` | `587` | `587` |
| `EMAIL_USE_SSL` | `true` | `true` |
| `EMAIL_SMTP_USER` | usuario del servicio | usuario del servicio |
| `EMAIL_SMTP_PASSWORD` | clave/API key, solo en `.env.dev` real | solo en `.env.prod` real |
| `EMAIL_FROM_ADDRESS` | cuenta de pruebas verificada | `avisos@eleoshope.org` |
| `EMAIL_FROM_NAME` | `Eleos Hope` | `Eleos Hope` |
| `EMAIL_PUBLIC_BASE_URL` | URL fija del túnel Dev Tunnels | `https://eleoshope.org` |

## Probar en develop

1. Transporte OAuth2 portado de Kynakee (2026-12-18): el buzón
   personal Hotmail/Outlook rechaza autenticación por contraseña, así
   que el Worker envía con MailKit + SASL XOAUTH2, STARTTLS
   obligatorio en `smtp-mail.outlook.com:587`, MSAL con consentimiento
   delegado, permiso `https://outlook.office.com/SMTP.Send`, tenant
   `consumers`, reutilizando el mismo registro de aplicación de
   Microsoft que Kynakee (sin secreto de cliente). La caché de tokens
   va cifrada AES-GCM en el volumen `mail-oauth-cache`; la clave
   (base64 de 32 bytes) vive solo en el `.env` real. Sin fallback a
   contraseña ni a TLS opcional cuando `EMAIL_AUTH_MODE=OAuth2`.
   Variables: `EMAIL_AUTH_MODE`, `EMAIL_OAUTH_CLIENT_ID`,
   `EMAIL_OAUTH_TENANT_ID`, `EMAIL_OAUTH_USERNAME` (el buzón, también
   `EMAIL_FROM_ADDRESS`), `EMAIL_OAUTH_CACHE_PATH`,
   `EMAIL_OAUTH_CACHE_KEY`.
   Consentimiento inicial (una vez, titular del buzón): generar la
   clave, rellenar el `.env.dev` real y ejecutar en el host
   `dotnet run --project tools/EleosHope.MailAuthorization -- authorize`
   con esas variables en el entorno y `EMAIL_OAUTH_CACHE_PATH`
   apuntando a un archivo `mail.cache` local; abrir la página de
   Microsoft, introducir el código y entrar con el buzón configurado.
   Después copiar ese `mail.cache` al volumen del Worker
   (`docker compose --env-file .env.dev -f docker-compose.dev.yml --profile app cp <mail.cache> worker:/home/app/.eleos/mail-oauth/mail.cache`)
   y recrear el Worker. La herramienta no envía correo ni imprime
   tokens. Si se revoca el consentimiento, repetir la autorización.
2. Rellena las variables `EMAIL_*` en tu `.env.dev` real (nunca en el
   repo) y pon `EMAIL_ENABLED=true`.
3. Recrea el Worker:
   `docker compose --env-file .env.dev -f docker-compose.dev.yml --profile app up -d --build --force-recreate worker`
4. Provoca un aviso (reserva un recurso para un proveedor de prueba):
   el correo llega a su dirección registrada y el enlace apunta al
   túnel.

Sin SPF/DKIM de tu propio dominio, el correo puede caer en spam. Para
pruebas con voluntarios conocidos es aceptable; para la red en serio,
no.

## Producción con eleoshope.org

Cuando Arlex compre `eleoshope.org` en Cloudflare:

1. Elige proveedor SMTP (Brevo/Resend u otro) y verifica el dominio.
2. En Cloudflare DNS añade los registros que dé el proveedor:
   SPF (TXT), DKIM (TXT/CNAME) y DMARC (TXT `_dmarc`, empieza con
   `p=none` y sube a `quarantine`/`reject` cuando todo pase).
3. En `.env.prod`: `EMAIL_FROM_ADDRESS=avisos@eleoshope.org`,
   `EMAIL_PUBLIC_BASE_URL=https://eleoshope.org` y las credenciales
   SMTP del proveedor. Nada más cambia.
4. Nota: `docker-compose.prod.yml` hoy solo levanta datos; cuando
   exista el servicio Worker de producción debe mapear las mismas
   variables `Email__*` que mapea el compose dev.
