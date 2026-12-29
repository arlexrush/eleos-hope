# Identidad de la consola amarrada al dueño del agente

Decisión de Arlex (2026-12-29): «hay que amarrar el dueño de la
cuenta del agente a la autenticación y que no se pueda autenticar
a Eleos cualquier usuario». Sustituye la sesión con cookie/CORS
dentro de la consola (spec v1.30/v1.31), que además dependía de
orígenes de consola impredecibles.

## Política vigente (spec v1.33)

- La identidad en la consola es el dueño que autorizó al agente:
  el mandato OAuth. La cabecera la lee de `get_my_identity`.
- No hay login libre con contraseña dentro de la consola ni
  registro JSON desde ella: nadie se autentica como otra cuenta
  desde una consola ajena. La contraseña solo se escribe en la
  página segura de Eleos (`/account/login`, `/account/join` en el
  host auth) al autorizar o registrarse.
- **Este agente solo se autentica como su dueño** (precisión de
  Arlex, 2026-12-29: «solo deberia autenticar arlexrush@gmail.com
  que es el user de la cuenta de muse el agente»). El servidor no
  conoce la cuenta de la plataforma del agente, así que amarra por
  mandato (`AgentOwnerBinding`): mientras un cliente DCR tenga
  autorizaciones o tokens válidos de una cuenta, autorizarlo como
  otra se rechaza en `GET` y `POST /connect/authorize`, sin revelar
  quién es el dueño. Solo la revocación expresa del dueño —cerrar
  sesión en la web (`POST /account/logout`) rota el security stamp
  y revoca tokens y autorizaciones OAuth— o la expiración de los
  grants libera el amarre. La consola no ofrece «Cambiar de
  cuenta». La prueba de dos cuentas exige otra persona con su
  propio agente, o la oferta propia del dueño.
- DCR ya no es idempotente por `client_name` + `redirect_uris`:
  ese par no es una identidad (todo agente Muse presenta el
  mismo), así que compartir un `client_id` entre personas
  bloquearía a los demás agentes legítimos al amarrarse al primer
  dueño, o permitiría actuar como otra cuenta. Cada registro crea
  su propio cliente: un registro = una instancia de agente
  personal. Límite honesto: un agente que se registra de nuevo
  obtiene un `client_id` nuevo y el servidor no puede saber que es
  la misma cuenta de agente; la norma de la consola (v1.33) es lo
  que le prohíbe autenticarse como otro que no sea su dueño.
  Clientes sembrados/compartidos no se amarran.
- El registro crea cuenta y mandato juntos: cuenta, actor con
  doble atributo, mandato y perfil de proveedor en una transacción,
  y el consentimiento OAuth del agente en el mismo acto.
- Servidor sin sesión cross-site: retirado `GET /api/session`,
  login/registro JSON y la política CORS con credenciales;
  cookies de sesión y antiforgery siempre `SameSite=Lax`.
  `CONSOLE_ALLOWED_ORIGINS` ya no existe ni hace falta en `.env`.
