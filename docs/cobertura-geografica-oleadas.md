# Cobertura geográfica por oleadas

Decisión de Arlex, 2026-12-21: límite geográfico sensato para que la
ayuda llegue lo más rápido posible, con plena cobertura — ninguna
incidencia queda sin posibilidad de acceder a un proveedor; si no hay
proveedores cerca, se busca el viable más cercano.

## Cómo funciona

Eleos_Coordinador (el software) coordina automáticamente:

1. Al reportarse un caso, ordena las ofertas viables de cada necesidad
   por tiempo estimado de llegada (ETA, `RouteEta`: distancia en línea
   recta sobre velocidad urbana prudente; es una estimación, nunca una
   promesa) y propone solo la primera oleada: ETA ≤ 30 min por
   defecto, y solo los proveedores necesarios para cubrir la cantidad
   que falta. Nunca se avisa a todo el mundo a la vez, aunque la red
   tenga alcance mundial.
2. Cada propuesta tiene una ventana de respuesta (15 min por defecto).
   Si el proveedor rechaza, si la ventana expira sin respuesta o si
   acepta solo parte de lo necesario, la siguiente oleada entra
   automáticamente: 45, 60, 90, 120 min… y después sin techo, hasta
   cubrir la necesidad o agotar las ofertas viables de todo el sistema.
3. Si nadie está dentro de la primera oleada, no se espera: se propone
   directamente al viable más cercano, aunque esté a horas. La plena
   cobertura manda sobre el límite; el límite solo ordena la búsqueda.
4. Si no existe ningún proveedor viable, el caso queda en estado claro
   («todavía no hay ningún proveedor viable…») y se reintenta en cuanto
   se publica capacidad nueva.
5. Una oferta con propuesta vigente nunca se duplica, y una rechazada
   explícitamente no se vuelve a proponer para ese caso: un «no» se
   respeta. Una oferta cuya propuesta expiró sin respuesta sí puede
   volver a proponerse en una oleada posterior, con ventana nueva,
   pero solo cuando ya no queda ninguna oferta viable sin intentar:
   la búsqueda siempre avanza primero hacia proveedores nuevos, y la
   ventana de respuesta es la cadencia entre re-preguntas a quien
   guardó silencio. Sin esta salida, el único proveedor viable que
   no respondió dejaba el caso en `no_providers` para siempre
   (fallo real 2026-12-30, Benimàmet). Si solo quedan ofertas
   rechazadas, el estado lo dice («ya la rechazaron») en vez de
   afirmar que no hay proveedor viable.

Disparadores (Worker): caso reportado, compromiso aceptado (cobertura
parcial), compromiso rechazado, compromiso expirado y capacidad nueva
publicada. También puede invocarse a mano con la herramienta MCP
`coordinate_case` (solo Eleos_Coordinador).

## Qué es una oferta viable

- Tipo de recurso que cubre la necesidad, cantidad disponible ≥ 1
  (puede cubrir parte; el resto lo cubren otros), oferta vigente y en
  su ventana de disponibilidad.
- Ubicada: nodo con coordenadas (regla desde 2026-12-20) o, en ofertas
  antiguas sin nodo, posición en servicio consentida del proveedor.
  Sin posición conocida, la oferta va última en el orden y su ETA se
  dice desconocido, nunca inventado.
- Dentro del área de servicio declarada por el proveedor (radio de su
  nodo). Ese radio es su propio límite y la oleada no lo sobrepasa:
  para ser alcanzable desde lejos, el proveedor declara un radio
  acorde al publicar. La plena cobertura busca entre ofertas viables;
  no anula el consentimiento del proveedor.

## Qué ve el monitor

`get_case_status` trae el estado humano de cobertura, listo para
transmitir, por necesidad y en conjunto:

- `searching_near` — «Eleos está buscando cerca: avisó a proveedores a
  unos X min estimados.» Si la propuesta aún no se envió, lo dice:
  «hay proveedores viables a unos X min estimados y la propuesta está
  pendiente de envío», con `proposedCount` 0. El estado cuenta solo
  compromisos reales en registro, nunca la oleada hipotética.
- `waiting_wave` — la oleada está avisada y se espera respuesta; si
  nadie acepta, la búsqueda se amplía sola.
- `expanding_search` — «Eleos amplió la búsqueda y avisó a proveedores
  a unos X min estimados.»
- `nearest_provider` — «No hay proveedores cerca; Eleos avisó al
  viable más cercano, a unos X min estimados.»
- `no_providers` — todavía no hay proveedor viable; Eleos seguirá
  buscando en cuanto aparezca una oferta.
- `covered` — la necesidad está cubierta por compromisos aceptados
  o recursos en el sitio. Una propuesta pendiente que cubriría la
  necesidad no es `covered`: es `waiting_wave`, porque nadie ha
  aceptado todavía (2026-12-31).

## Parámetros (.env)

| Variable | Defecto | Significado |
| --- | --- | --- |
| `COVERAGE_WAVE_ETA_THRESHOLDS_MINUTES_CSV` | `30,45,60,90,120` | Techos de cada oleada en minutos estimados de llegada. Tras el último no hay techo. |
| `COVERAGE_RESPONSE_WINDOW_MINUTES` | `15` | Minutos que tiene un proveedor propuesto para responder antes de que entre la siguiente oleada. |

Se mapean en compose como `Coverage__WaveEtaThresholdsMinutesCsv` y
`Coverage__ResponseWindowMinutes` para api y worker. Sin migración:
el estado de oleada se deriva de los compromisos existentes.

## Límites conocidos

- El ETA es línea recta sobre velocidad urbana; no modela calles,
  tráfico ni paradas. Para distancias largas es solo un orden de
  magnitud para ordenar y avisar, y así se comunica («estimados»).
- Una necesidad con propuesta pendiente no recibe más propuestas hasta
  que la oleada se resuelve, aunque la cantidad pendiente sea parcial:
  es la disciplina de oleadas acordada, para no notificar lejos
  mientras la ayuda cercana puede responder.
