# Sesión en la consola desde otro origen (CORS/cookie)

La consola corre en un origen distinto que Eleos, así que su login,
registro, cerrar sesión y `GET /api/session` son peticiones
cross-site con credenciales. Sin configuración, el navegador las
bloquea (CORS) y la cookie `SameSite=Lax` no viaja.

## Configuración

En `.env.dev` (y `.env.prod` en producción):

```ini
CONSOLE_ALLOWED_ORIGINS=https://muse.ai
```

- CSV de orígenes exactos (`esquema://host[:puerto]`); se admite
  subdominio comodín, p. ej. `https://*.example.com`.
- El valor debe ser el origen exacto donde corre la consola, tal
  como se ve en el navegador (sin ruta). El ejemplo de arriba es
  para la consola Muse si ese es su origen.
- Vacío = sin sesión cross-site: cookies `SameSite=Lax`, como antes.
- Nunca `*`: con credenciales solo orígenes configurados.

## Qué hace el servidor con orígenes configurados

- CORS con credenciales solo en los endpoints de sesión
  (`GET /api/session`, `POST /account/login`, `POST /account/join`,
  `POST /account/logout`), métodos GET/POST/OPTIONS y cabeceras
  `Content-Type` y `RequestVerificationToken`, para que el preflight
  del POST JSON pase.
- Cookies de sesión y antiforgery `SameSite=None` con `Secure` en
  HTTPS (siempre en producción), requisito del navegador cross-site.
- Antiforgery cross-origin: la consola lee `csrfToken` de
  `GET /api/session` y lo envía en `RequestVerificationToken`,
  con `credentials: include` en todas las llamadas de sesión.
