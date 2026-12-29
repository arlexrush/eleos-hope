# Identidad de la consola amarrada al dueño del agente

Decisión de Arlex (2026-12-29): «hay que amarrar el dueño de la
cuenta del agente a la autenticación y que no se pueda autenticar
a Eleos cualquier usuario». Sustituye la sesión con cookie/CORS
dentro de la consola (spec v1.30/v1.31), que además dependía de
orígenes de consola impredecibles.

## Política vigente (spec v1.32)

- La identidad en la consola es el dueño que autorizó al agente:
  el mandato OAuth. La cabecera la lee de `get_my_identity`.
- No hay login libre con contraseña dentro de la consola ni
  registro JSON desde ella: nadie se autentica como otra cuenta
  desde una consola ajena. La contraseña solo se escribe en la
  página segura de Eleos (`/account/login`, `/account/join` en el
  host auth) al autorizar o registrarse.
- Cambiar de cuenta = revocar el mandato y reautorizar el agente
  como esa cuenta, con su consentimiento. Cerrar sesión en la web
  (`POST /account/logout`) rota el security stamp y revoca tokens
  y autorizaciones OAuth.
- El registro crea cuenta y mandato juntos: cuenta, actor con
  doble atributo, mandato y perfil de proveedor en una transacción,
  y el consentimiento OAuth del agente en el mismo acto.
- Servidor sin sesión cross-site: retirado `GET /api/session`,
  login/registro JSON y la política CORS con credenciales;
  cookies de sesión y antiforgery siempre `SameSite=Lax`.
  `CONSOLE_ALLOWED_ORIGINS` ya no existe ni hace falta en `.env`.
