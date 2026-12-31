# Mapa real de la consola (OpenStreetMap + OSRM)

Decisión de Arlex (2026-12-31 03:31): «Pues hay que implementarlo,
porque el flujo lo requiere». El mapa de `/consola` dejó de ser
esquemático: teselas reales de OpenStreetMap y ruta real según el
vehículo declarado al aceptar.

## Qué ve cada persona

- **Desde el reporte** (monitor): mapa real con el pin de destino
  en su punto de encuentro y la zona. Sin origen ni ruta: todavía
  no hay proveedor que haya aceptado.
- **Propuesta al proveedor, antes de aceptar**: solo la zona, sin
  pin exacto. El punto exacto nunca antes de aceptar ni a terceros.
- **Al aceptar**: pines de origen y destino y direcciones
  «Desde»/«Hasta» para monitor y proveedor.
- **Al confirmar la salida**: ruta real origen→destino calculada
  por el servicio de rutas según el vehículo:
  - bicicleta y **patinete** → ciclovías (perfil `bike`),
  - moto, coche y furgoneta → calzada (perfil `car`),
  - a pie → vías peatonales (perfil `foot`).
  Se rotula «Ruta real · en bicicleta · 2,3 km · unos 9 min (sin
  tráfico en vivo)» con la atribución «© OpenStreetMap» visible.
- **Si el servicio de rutas no responde**: línea entre pines
  rotulada «Ruta orientativa» y el aviso «el servicio de rutas no
  respondió». Nunca calles, giros, tráfico ni ETA inventados. Si
  las teselas no cargan, quedan los pines y se dice.

## Cómo está hecho

- `GET /consola/mapa/tesela/{z}/{x}/{y}.png`: la Api hace de
  proxy de teselas con sesión requerida, rango slippy-map
  validado (nunca un proxy abierto) y caché en memoria
  (`Map__TileCacheHours`, 24 h por defecto). El navegador nunca
  habla directamente con el servicio de teselas.
- `GET /consola/compromisos/{id}/ruta`: la ruta se calcula con
  las coordenadas del propio servidor (incidencias de la persona),
  nunca con coordenadas de la petición. Solo tras confirmar la
  salida, y solo para el monitor que reportó y el proveedor que
  aceptó; cualquier otro caso es un 404 indistinguible. Respuesta
  cacheada (`Map__RouteCacheMinutes`, 30 min por defecto).
- Cliente: proyección Web Mercator a mano (sin librería de mapas),
  teselas + SVG con pines y polilínea, nodos con clave y
  actualización silenciosa como el resto de la consola; la ruta se
  pide una vez por compromiso/vehículo/puntos, no en cada sondeo.

## Configuración (`.env`, sección `Map__*`)

| Variable | Defecto (desarrollo, gratuito) |
|---|---|
| `MAP_TILE_URL_TEMPLATE` | `https://tile.openstreetmap.org/{z}/{x}/{y}.png` |
| `MAP_ROUTING_FOOT_BASE_URL` | `https://routing.openstreetmap.de/routed-foot` |
| `MAP_ROUTING_BIKE_BASE_URL` | `https://routing.openstreetmap.de/routed-bike` |
| `MAP_ROUTING_CAR_BASE_URL` | `https://routing.openstreetmap.de/routed-car` |

Las instancias públicas de FOSSGIS (OSRM) y las teselas de OSM son
gratuitas y sin clave, con políticas de uso de tráfico ligero y
atribución obligatoria; por eso la Api cachea y manda un
User-Agent identificable. **En producción** hay que apuntar estas
variables a servidores propios de teselas y rutas (OSRM con los
perfiles foot/bike/car sobre el extracto de la zona, o un
proveedor comercial): el compose de producción aún no despliega
la Api, así que ese paso queda para el despliegue en la VM.

## Límites honestos

- El perfil `car` de OSRM no distingue moto de coche ni aplica
  restricciones de furgoneta (altura, peso): moto, coche y
  furgoneta comparten ruta por calzada.
- Distancia y tiempo son los del servicio de rutas, sin tráfico
  en vivo; se rotula así.
- Al pedir teselas y ruta, el servicio externo conoce la zona
  aproximada (teselas) y los puntos origen/destino (ruta), pero
  no quién es la persona: las peticiones salen del servidor de
  Eleos, sin sesión ni identidad. Con servidores propios en
  producción ni eso sale de Eleos.
- Sin posición viva no hay punto en movimiento: la ruta es la
  calculada al salir, no un seguimiento GPS.
