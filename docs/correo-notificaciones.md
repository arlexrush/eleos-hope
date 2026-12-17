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
| `EMAIL_SMTP_HOST` | p. ej. `smtp-relay.brevo.com` | el del proveedor elegido |
| `EMAIL_SMTP_PORT` | `587` | `587` |
| `EMAIL_USE_SSL` | `true` | `true` |
| `EMAIL_SMTP_USER` | usuario del servicio | usuario del servicio |
| `EMAIL_SMTP_PASSWORD` | clave/API key, solo en `.env.dev` real | solo en `.env.prod` real |
| `EMAIL_FROM_ADDRESS` | cuenta de pruebas verificada | `avisos@eleoshope.org` |
| `EMAIL_FROM_NAME` | `Eleos Hope` | `Eleos Hope` |
| `EMAIL_PUBLIC_BASE_URL` | URL fija del túnel Dev Tunnels | `https://eleoshope.org` |

## Probar en develop

1. Cuenta de envío de pruebas: una cuenta existente con contraseña de
   aplicación (Gmail/Outlook) o un servicio gratuito con dominio de
   pruebas (Brevo, Resend). Verifica el remitente en ese servicio.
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
