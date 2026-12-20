# Sala situacional del administrador

Corrección de Arlex (2026-12-20): la sala situacional es para el
usuario **administrador** — permite ver todo el sistema, toda la
geografía donde se generó una incidencia o una oferta de servicio o
recurso. No es pública ni de voluntarios. Es un dashboard totalmente
configurable, generable a través de lenguaje natural, con el reporte
administrativo siempre visible.

## Acceso (solo Administrator)

- `GET /sala` y `GET /sala/datos`: exigen sesión cuyo actor tenga el
  rol `Administrator` (la llave del dueño; Eleos_Coordinador es el
  software coordinador, no un usuario). Sin sesión → login; con
  sesión sin el rol → página humana de sin permiso (403 en datos).
- Herramientas MCP `situational_room`,
  `get_situational_dashboard_config` y
  `configure_situational_dashboard`: exigen el scope
  `coordination:manage` **y** el rol `Administrator`. Un voluntario
  nunca tiene ese scope, y Eleos_Coordinador sin rol Administrator
  tampoco entra.
- La página principal post-login solo muestra la tarjeta de la sala
  a administradores; la raíz anónima ya no la enlaza.
- Cero exposición fuera de esta vista: posiciones exactas de
  incidencias y ofertas solo aparecen aquí.

## Qué muestra

- **Reporte administrativo** siempre visible (resumen en una línea).
- **Mapa** esquemático (sin teselas externas) con pines de
  incidencias en su posición exacta y de ofertas ubicadas
  (capacidad y transporte), con filtros Todo/Incidencias/Ofertas y
  por urgencia, más la lista equivalente.
- **En vivo**: casos activos por urgencia, necesidades pendientes,
  recursos disponibles por tipo, ayuda en camino, voluntarios de
  servicio. Se refresca solo cada 30 segundos.
- **Histórico**: reportadas/resueltas por periodo (días, por fecha de
  reporte) y resueltas en total. Los tiempos de respuesta/resolución
  se declaran no disponibles: el modelo no guarda cuándo se aceptó
  un compromiso ni cuándo se cerró un caso; no se inventan.
- **Movilización**: compromisos por estado, aceptados/completados,
  tasa de aceptación, recursos movilizados por tipo y por zona.
  Sin marca temporal en compromisos, esta métrica no se filtra por
  periodo.
- **Impacto por zona**: casos totales/activos/resueltos y % resuelto,
  recursos movilizados y disponibles, voluntarios de servicio.
- **Zonas**: agregados por barrio o ciudad, sin supresión de zonas
  pequeñas (el administrador ve todo).

## Configurable por lenguaje natural

El administrador pide a su agente qué quiere ver («pon primero los
indicadores en vivo y el impacto de Benimàmet de los últimos 7
días») y el agente lo aplica con las herramientas MCP:

- `situational_room(scale, zone, periodDays, resourceType, urgency)`
  consulta indicadores con parámetros; lo no indicado sale de la
  configuración guardada.
- `configure_situational_dashboard(cards, scale, zone, periodDays,
  resourceType, urgency)` persiste tarjetas (`map`, `live`,
  `history`, `mobilization`, `impact`, `zones`), orden y filtros por
  administrador (columna `SituationalDashboardConfigJson` en
  `actors`, migración `20261220195858_AddSituationalDashboardConfig`).
- `get_situational_dashboard_config` lee la configuración vigente.
- `/sala` renderiza las tarjetas en el orden guardado, oculta las no
  listadas y aplica los filtros guardados; el reporte administrativo
  queda siempre visible encima.
