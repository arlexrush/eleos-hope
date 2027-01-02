# Ontología universal de incidencias de Eleos Hope — v0.2

Documento maestro del Slice 0, aprobado en su orden por Arlex el
2026-12-31; v0.2 incorpora sus seis decisiones de ese día. Define qué puede reportar un monitor, cómo lo clasifica el
agente y qué recursos atienden cada tipo. Las capas se incorporan por
slices; este documento las prevé todas desde el inicio para que el
modelo no haya que rehacerlo.

## Principios

1. **Alcance mundial.** Eleos nació en Valencia, pero no está
   circunscrito a una ciudad ni a un país. Territorio, idioma,
   servicios oficiales locales y números de emergencia son **datos**,
   no código: se configuran por territorio y el mismo sistema sirve
   en cualquier parte del mundo.
2. **Sin dinero ni donaciones.** Eleos no mueve dinero, no recauda y
   no gestiona donaciones económicas. Atiende con personas, recursos
   materiales, presencia y derivación a servicios. (Decisión de
   Arlex, 2026-12-31.)
3. **La persona no se expone.** Ningún tipo de incidencia publica
   fotos, nombres ni ubicación exacta de la persona afectada. El
   punto exacto solo lo ve el proveedor que acepta, tras aceptar.
4. **El agente clasifica y pregunta.** El monitor cuenta en lenguaje
   humano; su agente identifica capa y tipo, recoge solo las
   variables de ese tipo y reporta estructurado. Sin taxonomía no hay
   preguntas correctas.
5. **Eleos no sustituye a los servicios oficiales.** Ante riesgo
   vital o sanitario, la primera derivación es al servicio oficial
   del territorio (en España, 112; en cada territorio, su número).
   Eleos acompaña y coordina voluntarios; nunca diagnostica, nunca
   niega ayuda, nunca sustituye a profesionales.
6. **Ayuda sin condiciones.** Ningún tipo de incidencia condiciona la
   ayuda a culto, oración, ideología ni contraprestación.
7. **Monitores libres.** Eleos no norma, normaliza ni estandariza el
   comportamiento de los monitores: actúan con libertad y lo único
   que se les pide es colaborar capturando la necesidad. Si un
   monitor decide mediar, concertar o negociar, es su decisión
   libre, no una regla del sistema. (Decisión 2, Arlex, 2026-12-31.)
8. **Las capas determinan a quién se reporta.** No todo proveedor
   cercano recibe una incidencia: cada tipo declara qué capas de
   actores lo atienden —gente próxima con recursos mínimos, familia,
   servicios oficiales— y Eleos busca solo en esas capas. Una
   incidencia puede activar capa 1, o capa 1 más capa 2, etc.
   (Arlex, 2026-12-31.)
9. **Actores oficiales dentro de la red.** La sectorización por
   posición geográfica —código postal, municipio, región— sirve
   para identificar qué actores tienen competencia en esa zona
   —bomberos, ambulancias, servicios sociales— y que esos actores
   sean miembros de Eleos, con su cuenta, recibiendo la incidencia
   dentro de la red. Eleos no da números de teléfono ni llama por
   fuera: todo dentro de la red, incorporando a las organizaciones
   paulatinamente por fases. (Decisión 3, Arlex, 2026-12-31.)
10. **Multilingüe desde el diseño.** La información se maneja en el
    idioma donde nace la incidencia, para que el flujo avance sin
    retrasos ni interpretaciones erróneas por mala traducción. Sin
    lenguas regionales donde el idioma común basta —en España,
    español—. (Decisión 5, Arlex, 2026-12-31.)

## Capas

| Capa | Objeto | Ejemplos | Slice |
|---|---|---|---|
| 1. Individuo | Una persona vulnerable | Soledad, compañía, comida, manta, vivienda | Ya en código (parcial) |
| 2. Familia / hogar | Un hogar | Sin comida, emergencia en el hogar, convivencia, conflicto con tercero | Slice 3 |
| 3. Emergencia y atención sanitaria | Un evento urgente | Persona herida, crisis sanitaria, servicios sociales locales, riesgo inmediato | Slice 4 |
| 4. Catástrofe | Un territorio | Ciclón, huracán, terremoto, tsunami, inundación, guerra, conflicto militar o de violencia | Slice 5 |

## Variables comunes a todo reporte

El agente recoge siempre, con consentimiento:

- **Territorio y zona pública** (barrio/localidad; nunca dirección
  exacta en público).
- **Punto de encuentro** del monitor (coordenadas solo con
  consentimiento, visibles tras aceptación).
- **Urgencia**: inmediata (riesgo ahora), hoy, esta semana,
  seguimiento. La urgencia ordena oleadas y derivación.
- **Personas afectadas**: número aproximado, si hay menores o
  personas dependientes (sin nombres).
- **Qué ya hay en el sitio** y qué falta.
- **Idioma** de la persona afectada, si difiere del monitor.
- **Ventana temporal**: hasta cuándo vale el reporte.

## Capa 1 — Individuo

Dimensiones: psicológica, emocional, soledad y compañía; materiales
básicas; vivienda y hábitat.

### Tipos y variables

| Tipo | Variables que recoge el agente | Recursos que atienden |
|---|---|---|
| Soledad / compañía | Frecuencia deseada, idioma, movilidad, si acepta visita o llamada | Acompañamiento, presencia, pareja de voluntarios |
| Malestar emocional / psicológico | Señal o evidencia observada por el monitor, sin diagnóstico ni evaluación —no es psicólogo ni psiquiatra—; si hay riesgo para sí o terceros (si lo hay: derivación oficial inmediata), si tiene apoyo profesional, qué pide la persona | Presencia, acompañamiento; derivación a salud mental oficial. Eleos no hace terapia |
| Comida / agua | Cantidad, restricciones alimentarias conocidas, hora | Comida, agua, transporte |
| Abrigo / ropa / higiene | Tallas aproximadas, ducha, kit | Manta, ropa, kit de higiene, ducha |
| Dormir / refugio | Noches, si acepta recurso institucional, mascotas | Cama, plaza de refugio, espacio cubierto |
| Vivienda / hábitat | Situación (calle, infravivienda, desahucio), plazo | Derivación a servicios sociales y entidades de vivienda; Eleos no alquila ni paga |
| Electricidad / carga | Para qué (móvil, dispositivo médico: si es médico, urgencia alta) | Electricidad, espacio cubierto |
| Transporte | Origen, destino, movilidad, vehículo necesario | Transporte |
| Acompañamiento a gestión | Qué gestión, fecha, idioma | Acompañamiento, pareja de voluntarios |

### Mapeo del código actual a esta capa

Las necesidades y recursos ya implementados quedan como capa
individuo, sin romper nada:

| Código (`NeedType` / `ResourceType`) | Tipo de incidencia |
|---|---|
| `Food`, `Water` | Comida / agua |
| `Blanket`, `Clothing`, `Hygiene`/`HygieneKit`, `Shower` | Abrigo / ropa / higiene |
| `Bed`, `Shelter`/`ShelterPlace`, `CoveredSpace` | Dormir / refugio |
| `Transport` | Transporte |
| `Accompaniment`, `VolunteerPair`, `Presence` | Soledad / compañía, acompañamiento |
| `Healthcare` | Atención sanitaria (pasa a capa 3 cuando hay urgencia; ver abajo) |
| `Electricity` | Electricidad / carga |

Pendiente en esta capa: malestar emocional como tipo propio,
vivienda/hábitat como tipo con derivación, y las variables por tipo
(hoy el reporte lleva necesidad, cantidad y nota).

## Capa 2 — Familia / hogar

El objeto ya no es una persona suelta, sino un hogar: su integridad y
su dignidad. Cualquier persona es monitor y proveedor a la vez, y la
familia puede autorreportarse: lo lógico es que reporte un solo
miembro. Si varios miembros reportan el mismo evento con necesidades
distintas —uno comida, otro transporte, otro acompañamiento—, cada
agente reporta lo que su usuario dice y **el servidor** busca
relaciones entre los reportes, unifica todas las necesidades en un
solo reporte y no genera duplicados ni pierde ninguna necesidad, sin
fusionar por error hogares distintos. (Decisión 1, Arlex,
2026-12-31.)

### Tipos y variables

| Tipo | Variables que recoge el agente | Recursos / derivación |
|---|---|---|
| Hogar sin comida | Personas en el hogar, menores, días de margen, restricciones | Comida, agua, transporte; derivación a banco de alimentos y servicios sociales |
| Emergencia en el hogar | Qué pasó (corte de suministro, avería grave, desahucio inminente), plazo, menores/dependientes | Presencia, acompañamiento, recursos materiales; derivación oficial según territorio. Eleos no paga facturas ni alquileres |
| Dificultades de convivencia | Qué pide la familia, si hay riesgo para menores o dependientes (si lo hay: derivación oficial), si aceptan mediación | Acompañamiento; mediación solo si un monitor decide libremente ejercerla —Eleos no la norma ni la exige—; derivación a servicios sociales |
| Conflicto con tercero | Naturaleza (vecinal, arrendador, administrativo), plazo, si hay procedimiento abierto | Acompañamiento a gestión; mediación libre del monitor si la ejerce; derivación a asesoría legal gratuita. Eleos no ejerce de abogado |
| Cuidado de dependiente desbordado | Quién cuida, horas, respiro necesario | Pareja de voluntarios, acompañamiento, relevo temporal; derivación a dependencia oficial |

Regla de la capa: la familia decide qué se comparte; ningún dato del
hogar se publica; el punto exacto solo tras aceptación, como siempre.

## Capa 3 — Emergencia y atención sanitaria

Eventos urgentes donde el tiempo y la derivación oficial mandan.
Incluye los **servicios sociales de cada localidad** como actores de
esta capa, miembros de la red por su competencia geográfica.
(Arlex, 2026-12-31.)

### Tipos y variables

| Tipo | Variables que recoge el agente | Recursos / derivación |
|---|---|---|
| Persona herida o inconsciente | ¿Respira? ¿Sangra? ¿Está consciente? —solo para transmitir al 112/local— | **Derivación inmediata al número de emergencias del territorio.** Eleos solo acompaña hasta que llega el servicio |
| Crisis sanitaria no vital | Síntomas descritos por la persona (sin diagnóstico), medicación interrumpida, movilidad | Atención sanitaria voluntaria cualificada si existe; derivación a centro de salud; transporte |
| Crisis de salud mental con riesgo | Riesgo inmediato sí/no, si está sola | Derivación inmediata a emergencias y línea de crisis del territorio; presencia sin intervenir clínicamente |
| Persona en riesgo por frío/calor extremo | Tiempo expuesta, estado visible, abrigo/agua disponibles | Manta, agua, espacio cubierto, transporte a refugio; derivación si hay síntomas |
| Necesidad social urgente local | Situación, plazo, personas afectadas, si ya está atendida por algún servicio | Servicios sociales de la localidad dentro de la red; presencia y recursos de capa 1 mientras tanto |
| Menor o dependiente en riesgo | Edad aproximada, si hay adulto responsable | Derivación inmediata a servicios de protección del territorio; presencia hasta su llegada |

Regla de la capa: el agente nunca diagnostica ni decide gravedad
clínica; ante la duda, deriva. La urgencia «inmediata» salta las
oleadas normales y pone la derivación oficial en primer lugar.

## Capa 4 — Catástrofe

Eventos que golpean un territorio: ciclón, huracán, terremoto,
tsunami, inundación, incendio forestal, ola de calor extrema, y
también **guerras, conflictos militares y conflictos de violencia**
(Arlex, 2026-12-31). Dejan
consecuencias materiales y en las personas. Aquí Eleos no coordina
solo voluntarios: conecta con los grandes servicios de emergencia de
cada región, país y localidad.

### Tipos y variables

| Tipo | Variables que recoge el agente | Recursos / derivación |
|---|---|---|
| Alerta / prevención | Fenómeno, territorio, ventana, fuente oficial | Difusión a la red del territorio, preparación de recursos; información solo de fuentes oficiales |
| Conflicto armado / violencia colectiva | Zona, personas afectadas estimadas, necesidades dominantes, vías seguras conocidas; nunca posiciones de actores armados | Coordinación con servicios oficiales y humanitarios dentro de la red; voluntarios solo donde sea seguro y permitido |
| Impacto en curso | Zona, personas afectadas estimadas, necesidades dominantes, vías cortadas conocidas | Coordinación con servicios oficiales; voluntarios solo donde la autoridad lo permite |
| Post-impacto: necesidades básicas | Agua, comida, refugio, electricidad, comunicaciones por zona | Recursos de capas 1 y 2 a escala, ordenados por zona |
| Post-impacto: personas desaparecidas / reunificación | Solo derivación: Eleos no publica listas de personas | Derivación a Cruz Roja / servicio oficial de reunificación del territorio |
| Reconstrucción / hábitat | Viviendas afectadas, plazo, materiales | Voluntarios y entidades; sin dinero ni donaciones gestionadas por Eleos |

### Conexiones futuras de esta capa

- **Predicción y prevención**: servicios sismológicos y
  climatológicos, pronóstico y mapas de riesgo, para anticipar y no
  solo responder. La información de siniestralidad y riesgo se suma
  a los reportes de campo de los monitores.
- **Servicios oficiales por territorio**: directorio de datos por
  país/región/localidad (número de emergencias, protección civil,
  salud, servicios sociales), mantenido como datos verificados, no
  como código.

En el Slice 5 esta capa entra primero como modelo y registro; las
conexiones de predicción llegan con el territorio piloto: **Valencia
primero, con iglesias como primeros actores** por la naturaleza de
su misión. (Decisión 4, Arlex, 2026-12-31.)

## Urgencia y derivación oficial

| Urgencia | Significado | Comportamiento |
|---|---|---|
| Inmediata | Riesgo vital o sanitario ahora | Derivación oficial primero; Eleos acompaña |
| Hoy | Necesidad de hoy | Oleadas normales, ventana corta |
| Esta semana | Necesidad próxima | Oleadas con ventana amplia |
| Seguimiento | Acompañamiento continuado | Sin oleada; agenda de visitas/llamadas |

## Orden de incorporación (aprobado por Arlex, 2026-12-31)

- **Slice 0**: este documento.
- **Slice 1**: modelo en el servidor —capa, tipo de evento y
  variables tipadas— sin romper lo actual.
- **Slice 2**: reporte guiado por el agente que clasifica y pregunta
  por tipo; la consola muestra tipo y flujo.
- **Slice 3**: capa familia completa, de punta a punta.
- **Slice 4**: emergencia y sanitaria con derivación oficial por
  territorio.
- **Slice 5**: catástrofe, primero modelo y registro; predicción
  después.

## Decisiones de Arlex (2026-12-31, cerradas)

1. **Autorreporte familiar: sí.** Cualquier persona es monitor y
   proveedor; en una incidencia familiar reporta un solo miembro, y
   si varios reportan el mismo evento el servidor unifica las
   necesidades en un solo reporte, sin duplicar ni perder ninguna.
2. **Monitores libres.** Eleos no norma su comportamiento; solo
   capturan la necesidad. Mediación, concertación o negociación,
   decisión libre del monitor.
3. **Sectorización para integrar actores.** La posición identifica
   actores con competencia geográfica, que serán miembros de la red
   recibiendo la incidencia dentro de Eleos, no números de teléfono.
   Las capas determinan a quién se reporta, no la cercanía.
4. **Piloto en Valencia, con iglesias** como primeros actores.
5. **Multilingüe desde el diseño**, en el idioma donde nace la
   incidencia; sin lenguas regionales donde el común basta.
6. **Señal emocional sin diagnóstico**: el monitor informa si hay
   evidencia o señal de problema emocional; nunca diagnostica ni
   evalúa.

Ajustes del mismo día: la capa 3 incluye los servicios sociales de
cada localidad; la capa 4 incluye guerras, conflictos militares y
conflictos de violencia.

## Slice 1 implementado (2026-12-31)

Modelo en el servidor, sin romper lo existente:

- `CareCase` lleva capa, tipo de evento e idioma de la incidencia;
  el catálogo completo de las cuatro capas vive como datos en
  `IncidentCatalog` (tipo → capa, capas de actores que lo atienden,
  variables tipadas, necesidades sugeridas).
- Un reporte sin clasificación sigue funcionando igual: capa
  individuo, tipo inferido de sus necesidades, idioma `es`.
- Soledad/compañía y señal de malestar emocional son tipos propios;
  la señal exige evidencia observada y bandera de riesgo, nunca
  diagnóstico —una variable `diagnosis` se rechaza por no pertenecer
  al catálogo—. Con riesgo, la capa emergencia se suma a las capas
  que atienden.
- Variables tipadas validadas contra el catálogo: clave desconocida,
  duplicada, tipo erróneo, elección fuera de lista o requerida
  ausente se rechazan, nunca se guardan en silencio.
- `create_case` acepta `layer`, `eventType`, `language` y
  `variables` opcionales; la consola muestra capa y tipo con las
  etiquetas del servidor (spec v3.4, contrato C-19).
- Migración `20261231193317_IncidentOntologySlice1`: columnas con
  defecto y backfill del tipo desde una necesidad registrada; tabla
  `case_incident_variables`.
- La coordinación por capas de actores llega en los slices 3–5; en
  este slice las capas que atienden se declaran y se exponen, y la
  movilización sigue siendo por necesidades.

## Slice 2 implementado (2027-01-01)

Reporte guiado por el agente, sin romper lo existente:

- Nueva herramienta MCP `get_incident_catalog` (filtro opcional por
  capa o tipo): devuelve las cuatro capas, cada tipo con etiqueta,
  capas de actores que lo atienden, variables tipadas —clave,
  etiqueta, tipo, requerida, hueco de valor, cómo preguntarla y
  valores de elección con etiqueta— y necesidades sugeridas, con
  instrucciones de clasificación y guía por tipo (señal emocional
  sin diagnóstico, riesgo inmediato con derivación oficial primero,
  autorreporte familiar unificado por el servidor, nunca posiciones
  de actores armados, reunificación solo por derivación).
- El agente escucha primero, clasifica en un solo tipo y pregunta
  solo las variables de ese tipo: requeridas siempre, opcionales
  solo si ayudan; lo desconocido se omite, nunca se inventa. Las
  descripciones de `create_case` guían ese orden en dos pasos.
- La consola muestra tipo, capa y variables capturadas con
  etiquetas del servidor y valores legibles; las variables solo las
  ven el monitor que reportó y el proveedor que aceptó —nunca un
  proveedor apenas propuesto ni la página de Reportes, que sigue
  con zona, necesidades, tipo, capa, idioma y distancia—.
- Spec v3.5, contrato C-20. Sin migración: el modelo es el del
  slice 1. La coordinación por capas sigue en los slices 3–5.

## Slice 3 implementado (2027-01-01)

Capa familia completa, de punta a punta:

- **Autorreporte familiar**: cualquier persona es monitor y
  proveedor; un hogar se autorreporta por un miembro con su agente,
  como cualquier reporte de capa familia.
- **Unificación en el servidor**: si varios miembros reportan el
  mismo evento con necesidades distintas, cada agente reporta lo que
  su usuario dice y el servidor busca relaciones entre los reportes
  activos. Coincidencia fuerte —capa familia, mismo tipo de evento,
  misma zona pública, mismo hogar (puntos a ≤50 m) y ventana de
  72 h, sin contradicción de tamaño del hogar— unifica necesidades
  y variables en el reporte ya abierto: ninguna necesidad se duplica
  (la repetida conserva la mayor cantidad y ambas notas) ni se
  pierde; la variable en conflicto conserva el valor vigente y el
  conflicto queda auditado, nunca sobrescrito en silencio. No se
  crea un segundo caso y la coordinación se relanza sobre el
  reporte unificado. Todos los miembros que reportaron quedan como
  reporteros del único reporte y lo ven en su consola.
- **Duda = no fusionar**: relación cercana pero no el mismo hogar
  (≤300 m), otro tipo de familia en el mismo hogar o tamaño del
  hogar contradictorio: el reporte nuevo se sostiene solo y queda
  marcado como posible duplicado del activo, para seguimiento
  humano. Nunca se fusionan hogares distintos por una sospecha:
  una fusión errónea expone un hogar y pierde una incidencia real.
- **Auditoría de la unificación**: cada decisión —unificado o
  marcado— queda en `case_unification_audit_entries`, append-only
  (sin setters, puerto de solo añadir/leer, guarda en el DbContext
  y trigger en PostgreSQL), con evidencia en términos humanos,
  conteos absorbidos y claves en conflicto; nunca coordenadas
  exactas ni valores de variables.
- La respuesta de `create_case` dice la verdad: `unified=true` con
  el id del reporte del hogar, o `possibleDuplicateOfCaseId` si
  quedó marcado; el agente traslada eso, nunca lo supone.
- Spec v3.6, contrato C-21. Migración
  `20270101011800_FamilyUnificationSlice3`: `case_reporters` con
  backfill del primer reportero, marca de posible duplicado y tabla
  de auditoría con trigger append-only.

## Slice 4 implementado (2027-01-01)

Capa emergencia y sanitaria completa, con los servicios sociales
de cada localidad:

- **Perfil institucional verificado**: un actor oficial
  —emergencias, salud, bomberos, protección civil, servicios
  sociales locales— declara por su agente tipo de servicio,
  territorio de competencia (país más región, localidad o código
  postal) y capas que atiende (`declare_institutional_profile`).
  Declararlo es una afirmación, no un hecho: queda pendiente y no
  recibe nada de la capa de emergencia hasta que
  Eleos_Coordinador/Administrator lo verifica
  (`verify_institutional_profile`). Nadie se autoasigna competencia
  oficial. Redeclarar un perfil verificado lo devuelve a pendiente:
  la competencia nunca cambia en silencio bajo una verificación
  concedida para otro territorio.
- **Territorio como datos**: la incidencia lleva el territorio
  donde nace —país, región, localidad, código postal, todo
  opcional y nunca inventado— y la sectorización lo cruza con la
  competencia declarada. Un nivel que ambas partes nombran y
  difiere excluye; un nivel sin nombrar lo decide el área de
  servicio localizada de la oferta. El código postal declarado es
  competencia por prefijo (460 cubre 46001).
- **Coordinación por capas**: cada proveedor atiende capas
  efectivas —individuo y familia para el actor comunitario;
  emergencia y catástrofe solo con perfil institucional
  verificado— y la coordinación, la reserva manual, la búsqueda de
  recursos con contexto y la página de Reportes solo proponen o
  muestran la incidencia a quien atiende sus capas y su territorio.
  Una persona herida no se reporta a la iglesia de al lado por
  estar cerca: va a los actores de su capa y su zona. El tipo de
  servicio también acota: servicios sociales no reciben una
  persona herida y bomberos no reciben una necesidad social
  urgente. Si solo hay ofertas de otra capa o territorio, el
  estado lo dice con honestidad en vez de afirmar que no existe
  nadie.
- **Derivación oficial primero**: con riesgo inmediato —persona
  herida o inconsciente, menor o dependiente en riesgo, crisis
  con su bandera de riesgo, emergencia crítica— la respuesta de
  `create_case` y de `get_case_status` marca
  `officialReferralRequired` y pone la derivación al número de
  emergencias del territorio como primer paso, sin retrasarla por
  preguntas ni oleadas. Eleos acompaña, nunca sustituye a los
  servicios oficiales ni reparte números de teléfono como
  coordinación: el actor oficial verificado recibe la incidencia
  dentro de la red.
- Spec v3.7, contrato C-22. Migración
  `20270101014016_EmergencyLayerSlice4`: perfil institucional y
  capas en `providers` (defecto comunitario individuo+familia) y
  territorio en `care_cases`.

## Slice 5 implementado (2027-01-01)

Capa catástrofe completa en modelo y registro, con coordinación
por capas y puertos de entrada para predicción:

- **Tipos completos**: alerta/prevención (fenómeno y fuente
  oficial requeridos: una alerta sin fuente no es una alerta),
  impacto en curso, post-impacto necesidades básicas,
  reunificación solo por derivación —Eleos nunca publica listas
  de personas ni captura nombres—, reconstrucción/hábitat y
  conflicto armado/violencia colectiva, donde ninguna variable
  captura posiciones de actores armados, por diseño.
- **Coordinación por capas**: impacto, alerta, conflicto y
  reunificación van a actores institucionales verificados del
  territorio, acotados por tipo de servicio —prevención e
  impacto no son trabajo de servicios sociales; post-impacto y
  reunificación sí; un servicio oficial sin especificar no
  recibe ninguno—. Post-impacto básico y reconstrucción abren
  también a las capas comunitarias a escala, por zona. Un perfil
  institucional puede declarar solo catástrofe. Con impacto o
  conflicto en urgencia crítica, la derivación oficial del
  territorio va primero.
- **Alertas externas de predicción**: servicios sismológicos,
  climatológicos y de protección civil entran como datos con
  fuente, referencia, fenómeno, titular, severidad declarada,
  territorio y ventana de validez (`register_external_alert`,
  `list_external_alerts`). Solo registra Eleos_Coordinador/
  Administrator o una institución verificada de ese territorio
  que atienda catástrofe; la misma fuente y referencia registra
  una sola vez. El puerto de entrada `IPredictionAlertSource`
  espera adaptadores por territorio: sin fuente conectada,
  `import_external_alerts` importa nada y lo dice, sin simular
  un feed. Eleos nunca inventa, repuntúa ni extiende una alerta.
- Spec v3.8, contrato C-23. Migración
  `20270101020343_CatastropheLayerSlice5`: tabla
  `external_prediction_alerts` con índice único por fuente y
  referencia.
- Piloto Valencia con iglesias como primeros actores
  comunitarios de post-impacto; los adaptadores de predicción
  reales y el directorio oficial precargado llegan con el
  territorio piloto.

## Revisión Copilot PR #62-#68 (2027-01-01, spec v3.9, C-24)

- Unificación familiar solo con asociación verificada: la cercanía
  nunca fusiona ni concede acceso a datos de otro hogar; el reporte
  relacionado sin verificar se sostiene solo y marcado.
- Competencia territorial oficial: contención direccional estricta;
  la geografía ausente nunca prueba cobertura, en coordinación,
  reserva, registro y listado de alertas.
- Las capas que atienden no confirman recepción oficial: solo un
  compromiso real la confirma, y solo donde exista actor
  institucional verificado de ese territorio en la red.
- Carreras: emparejamiento familiar y registro de alertas
  serializados; duplicados concurrentes devuelven el registro
  vigente. Timestamps de alerta normalizados a UTC.
  `Territory.Empty` es instancia nueva, nunca compartida en EF.

## Vínculo monitor-familia (2027-01-01, spec v4.0, C-25)

- Al reportar un evento de capa familia, el agente pregunta
  siempre el vínculo del monitor con la familia —miembro del
  hogar, familiar, vecino o monitor externo— y lo pasa en
  `familyLink`; sin vínculo, Eleos rechaza el reporte familiar
  con la pregunta a hacer. Declararse miembro no verifica a
  nadie: unifica con acceso solo el reportero ya vinculado al
  reporte vigente del hogar.
- Si miembros de la familia ya reportaron el mismo evento
  (mismo hogar, mismo tipo, sin contradicción de tamaño) y el
  monitor no está verificado como vinculado, Eleos suma sus
  requerimientos —necesidades y recursos en sitio— directo al
  reporte de la familia, sin abrir una incidencia duplicada, y
  le informa de que su reporte se sumó
  (`addedToFamilyReport=true`, `contributionId`). Esto sustituye
  el «se sostiene solo y marcado» de la v3.9 para la coincidencia
  fuerte con vínculo declarado; la relación dudosa (cerca pero
  no el mismo hogar, otro tipo, tamaño contradictorio) sigue sin
  fusionar y marcada.
- El monitor externo no gana acceso: la respuesta no lleva el id
  del caso de la familia, ni punto exacto, ni variables del
  hogar; solo eco de lo que él envió. Sus variables, descripción
  y conteo de personas no reescriben los datos del hogar. Solo
  se le informa del resultado de su reporte con
  `get_my_family_contribution_result` —en curso o cerrado, sin
  texto de resultado que pueda describir a la familia— y solo
  al propio contribuyente.
- Auditoría: decisión `ExternalContributionAdded` en el log de
  unificación, con vínculo declarado en la evidencia.
  Migración `20270101085155_FamilyLinkExternalContribution`:
  tabla `case_external_contributions` y vínculo declarado en
  `case_reporters`.

## Correcciones Copilot PR #70 (2027-01-01, spec v4.1, C-26)

- `Territory.StrictlyCovers`: todo nivel que la competencia
  nombra debe estar nombrado y coincidir en el destino; omitir
  país, región, localidad o código postal de la competencia ya
  no pasa como cobertura probada.
- Reporte familiar sin `layer`: la capa efectiva sale del tipo
  de evento, así que entra en el semáforo de familia y en la
  unificación segura igual que con `layer` declarado.
- Importación de alertas: el cierre de registro se mantiene
  durante todo el lote y su `SaveChanges`; un registro
  concurrente de la misma alerta espera y devuelve el registro
  vigente como duplicado, sin fallar contra el índice único.
  Duplicados dentro del propio lote también se deduplican.
- Test de unificación: restauradas las aserciones de cantidad
  mayor, ambas notas y conteos de auditoría.

## Correcciones Copilot PR #73 (2027-01-01, spec v4.2, C-27)

- Listar alertas externas es búsqueda parcial, no autorización:
  `Territory.MatchesPartialQuery` encuentra la alerta que nombra
  su localidad cuando la consulta nombra solo la región, sin
  niveles en conflicto y con un nivel compartido que coincida
  (más allá del país si la consulta nombra alguno). Registrar
  una alerta y la competencia oficial siguen con
  `StrictlyCovers`, sin debilitar.
- Importación de alertas: la clave fuente/referencia se marca
  vista solo tras registro exitoso o duplicado confirmado; una
  entrada rechazada no suprime la válida posterior con la misma
  clave.

## Corrección Copilot PR #75 (2027-01-01, spec v4.3, C-28)

- El contrato MCP de `list_external_alerts` dice lo que el
  servidor hace: búsqueda parcial por territorio. Pedir solo la
  región puede devolver una alerta que nombra solo una
  localidad, así que un resultado no cubre necesariamente todo
  el territorio pedido. Cada alerta conserva su alcance
  territorial real y el agente debe leerlo antes de afirmar
  cobertura; nunca extender una alerta de localidad a toda la
  región.

## Verificación del segundo miembro (2027-01-01, spec v4.4, C-29)

Decisión de Arlex (opción 2): confirmación del primer miembro.
Cada miembro de la familia tiene su propio agente y puede
reportar la misma incidencia o una complementaria; Eleos
identifica la relación y unifica sin duplicar, sin exponer
información privada de la familia a monitores externos.

- Quien se declaró `HouseholdMember` y reporta el mismo evento
  que la familia ya reportó suma sus requerimientos de inmediato
  como contribución externa, sin acceso: ni id del caso, ni punto
  exacto, ni variables del hogar. La respuesta lleva
  `familyVerificationPending=true`.
- Eleos pregunta al primer miembro —el primer reportero del
  reporte del hogar, que también se declaró miembro— por su
  agente: aviso en su inbox (y canal proactivo) y
  `list_pending_family_verifications`, con lo mínimo para
  reconocer a la persona: su nombre. El agente pregunta y
  transmite solo la respuesta explícita; nunca decide por su
  persona.
- Si confirma (`confirm_family_member`), el segundo miembro
  queda verificado: pasa a reportero del reporte del hogar con
  acceso (`get_case_status`, consola), sus próximos reportes se
  unifican en él, y `get_my_family_contribution_result` le dice
  `verified_household_member` con el id del caso. También recibe
  aviso por su inbox.
- Si rechaza (`reject_family_member`) o no responde, el segundo
  sigue externo: requerimientos sumados, nada de la familia
  visible, solo el resultado de su reporte. A un rechazado no se
  le vuelve a preguntar en ese reporte; un reporte repetido
  mientras la pregunta está pendiente no genera otra pregunta.
- Vecino, familiar o monitor externo nunca entra en la pregunta:
  solo quien se declaró miembro del hogar, y solo si el reporte
  vigente lo abrió un miembro declarado. Si lo abrió un vecino,
  nadie responde por la familia y la contribución queda externa.
- Solo el primer reportero decide; cualquier otro —incluido el
  pendiente y otros reporteros— recibe el mismo no-encontrado
  que un id desconocido. La decisión es única: repetir la misma
  respuesta es idempotente, la contraria se rechaza.
- Auditoría: `FamilyMemberVerificationRequested`,
  `FamilyMemberVerified` y `FamilyMemberVerificationRejected`
  en el log de unificación, sin nombres. Migración
  `20270101172335_FamilyMemberVerification`: estado y decisión de
  la verificación en `case_external_contributions`.
- Límite conocido: la pregunta es sobre el mismo evento ya
  reportado; un evento complementario de otro tipo en la misma
  casa sigue la relación dudosa (se sostiene solo y marcado), y
  si el primer miembro nunca responde no hay otra vía de
  verificación en esta versión.

## Correcciones Copilot PR #79 (2027-01-01, spec v4.5, C-30)

- Decidir la verificación del segundo miembro exige el scope
  `cases:report`, como todo cambio sobre un caso propio: un
  mandato de solo lectura (`cases:read-own`) ya no puede
  confirmar a nadie ni darle acceso a datos privados del hogar.
  Listar las preguntas pendientes sigue siendo `cases:read-own`.
- La decisión es de un solo ganador: la verificación pendiente
  se reclama con una actualización condicional atómica
  (`Pending` → `Confirmed`/`Rejected`) dentro de la misma
  transacción que el reportero, la auditoría y el evento. Un sí
  y un no simultáneos ya no pueden pasar ambos: el perdedor no
  ejecuta efectos y recibe la decisión vigente leída fresca —
  idempotente si coincide con la suya, rechazada si es la
  contraria—; un rechazo ganador nunca deja el acceso que un sí
  simultáneo habría dado.
- `FamilyMemberVerificationRequested` tiene 33 caracteres y las
  columnas de decisión de auditoría y de tipo de notificación
  admitían 32: en producción el reporte del segundo miembro
  habría fallado al guardar y la pregunta nunca habría llegado.
  Ambas columnas se ensanchan a 64 —y la del mismo enum en la
  auditoría de confirmaciones, para que no desborde igual— con
  la migración `20270101174916_CopilotPr79VerificationColumns`.

## Corrección Copilot PR #80 (2027-01-01, spec v4.6, C-31)

- Si el segundo miembro reporta otra vez con la pregunta de
  verificación pendiente o ya rechazada, el reporte repetido
  reutiliza la misma contribución: no nace un registro nuevo en
  `NotRequested` que tape el estado real. La respuesta de
  `create_case` conserva `familyVerificationPending` y lleva
  `familyVerificationState` (`pending` o `rejected`), y
  `get_my_family_contribution_result` sigue devolviendo el
  resultado de su contribución (`verification_pending` o el
  resultado externo con `rejected`), nunca `not_requested`.
- No se pregunta otra vez ni se repiten auditoría de solicitud
  ni aviso: una sola pregunta por persona y reporte, como antes.

## Anulación sin respuesta (2027-01-01, spec v4.7, C-32)

Decisión de Arlex: si el primer miembro no responde la
verificación del segundo en media hora, se anula el segundo
reporte por completo. El evento complementario de la misma
casa se mantiene separado, sin unificar: el recurso llegará
si se pone a disposición.

- El plazo es de media hora desde que se hizo la pregunta; un
  reporte repetido mientras está pendiente no lo extiende.
  Una respuesta tardía no revive el reporte: decidir tras el
  plazo se rechaza como anulado.
- La anulación incluye los requerimientos que ya se habían
  sumado al reporte familiar. Para poder revertirlos, cada
  contribución registra sus efectos al sumarse (necesidad
  creada o elevada, cantidad y nota previas, recurso en escena
  declarado, urgencia previa). Al anular: la necesidad creada
  se retira salvo que otra contribución vigente también la
  haya declarado; la necesidad elevada vuelve a lo que había
  o a lo declarado por otras contribuciones vigentes, lo
  mayor; su segmento de nota se retira; el recurso en escena
  declarado se retira; la urgencia vuelve al nivel previo si
  nadie la subió más después. Una necesidad ya cubierta se
  conserva como historia de la ayuda entregada.
- Límite honesto: las contribuciones sumadas antes de este
  registro de efectos no lo tienen; de ellas solo se anula el
  estado, porque las cantidades previas son irrecuperables y
  nunca se inventan.
- El barrido periódico del Worker reclama cada anulación con
  la misma transición atómica de un solo ganador que la
  decisión: una respuesta y el barrido no pueden ganar ambos.
  Auditoría `FamilyMemberVerificationAnnulled` y aviso al
  segundo miembro por su canal, sin id del caso ni detalles
  de la familia; su resultado dice `annulled`. Sin acceso en
  ningún momento.
- Un reporte nuevo tras la anulación es un reporte nuevo:
  suma y pregunta otra vez. El anulado conserva su resultado.

## Correcciones Copilot PR #83 (2027-01-01, spec v4.8, C-33)

La anulación ya no restaura fotos intermedias: recalcula el
reporte vigente desde la base familiar —cada necesidad y
urgencia que el primer reportero o un miembro verificado
declaró, registradas como declaraciones del hogar— más las
contribuciones externas que siguen vigentes.

- Cantidades: base familiar o mayor declaración vigente, lo
  mayor. Anular A y luego B, o al revés, deja lo mismo; una
  necesidad que la familia declaró después de que el
  pendiente la creara nunca se borra.
- Notas: se reconstruyen desde las declaraciones vigentes;
  una nota que otra contribución también declaró se conserva
  y sigue pudiendo retirarse si esa se anula después.
- Urgencia: cada declaración se registra, también la que no
  sube el nivel; al anular se recalcula desde la base más las
  vigentes.
- Concurrencia: el caso lleva token de versión; una
  actualización familiar concurrente no es sobrescrita por el
  barrido, cuyo guardado falla y recalcula en el siguiente
  ciclo.
- Propuestas: las de requerimientos anulados o reducidos se
  retiran en la misma transacción y liberan su capacidad;
  aceptar una propuesta cuyo requerimiento ya no se sostiene
  a esa cantidad se rechaza y la retira.
- Estado: un reporte nuevo tras la anulación no hereda el
  estado anulado, y el resultado de la contribución anulada
  sigue diciendo anulada aunque un reporte posterior de la
  misma persona se confirme.
- El aviso de la pregunta de verificación lleva el
  `contributionId` interpolado, para responderla directo.
- Límite honesto: casos anteriores a la base familiar no la
  tienen; de ellos se usa la cantidad previa más temprana
  registrada en los efectos, sin inventar nada más.

## Consola Blazor (2027-01-01, spec v4.9, C-34)

El frontend de la consola se monta en Blazor por decisión de
Arlex: componentes con la librería de estilos MudBlazor y gestión
de estado reactiva —un estado general de la app
(`ConsoleState`: sesión, vista, incidencias en curso, catálogo y
reportes) al que cada componente se suscribe, más el estado
propio de cada componente (formulario de aceptación, botones
ocupados, ruta del mapa)—. Sustituye el HTML/CSS/JS a mano sin
cambiar contratos: una sola consola idéntica servida por Eleos en
`/consola`, dos puertas con la misma identidad amarrada al
mandato, pase de incrustación de un solo uso, encabezado solo
logo y usuario, reporte guiado por catálogo mostrado con las
etiquetas del servidor, mapa real con ruta al confirmar la
salida, Recursos y Reportes paginados por distancia sin exponer
personas ni punto exacto antes de aceptar, navegación Consola /
Recursos / Reportes / Página, cada botón a su endpoint real de
`/consola` y actualización silenciosa cada 15 segundos sin
repintar la página ni interrumpir la lectura.

- Proyecto `src/EleosHope.Console` (Blazor WebAssembly),
  alojado por la Api: framework bajo `/consola/_framework`,
  MudBlazor en `/_content`, css/js propios en `/css` y `/js`;
  el Gateway enruta `/consola`, `/_content`, `/css` y `/js`.
- WebAssembly y no Blazor Server: dentro del marco cross-site
  del agente, la cookie de incrustación particionada y los
  endpoints existentes siguen funcionando tal cual; un circuito
  SignalR exigiría otra cookie y otro antiforgery dentro del
  marco, sin probar.
- La página host solo pinta en meta los hechos de sesión que el
  servidor confirmó (sesión, nombre, correo, token antiforgery,
  pase rechazado); la identidad se lee una vez y nunca se sondea.
- Límite honesto: la primera carga descarga el runtime
  WebAssembly (~20 MB publicados, con compresión y caché del
  navegador después); sin base de datos local no se pudo probar
  en vivo en este entorno —build y publish verificados, prueba
  en el teléfono de Arlex pendiente—.

## Correcciones Copilot PR #86 (2027-01-02, spec v4.10, C-35)

Siete hallazgos reales sobre la consola Blazor, corregidos sin
cambiar contratos: `CatalogView` y `ReportsView` se suscriben a
`ConsoleState.Changed` y se desuscriben al disponerse, para no
quedarse en «Cargando…» cuando la primera respuesta solo
repinta la raíz; la subida de foto vive en un componente por
oferta (`OfferPhotoUpload`) con archivo, ocupado y error
propios, y rechaza fotos de más de 5 MB antes de marcar
ocupado y de abrir el stream, con error visible; el panel de
aceptación va con `@key` por compromiso, formulario limpio al
cambiar; el mapa calcula ajuste, zoom, centro y polilínea una
sola vez por ruta en vez de por vértice; y los tiempos de
espera agotados (`TaskCanceledException`) son fallo
recuperable en lectura, acción y subida —mensaje humano,
sondeo vivo y botones reactivados con `finally`—.

## Límites diarios de recursos por persona (2027-01-02, spec v4.11, C-36)

Primer freno antifraude sobre la ayuda consumible, decisión de
Arlex: límites por persona y día, multiplicados por la cantidad
de personas del reporte —una persona, un múltiplo; dos, el
doble; tres, el triple—. Al llegar al límite el recurso se
bloquea con mensaje claro; nada se recorta en silencio, porque
una cantidad recortada movilizaría ayuda que nadie pidió y
ocultaría un posible error en el conteo de personas.

- Bases por persona y día: comida 3 raciones, agua 3 litros,
  manta 1, ropa 1, higiene 1 —una de cada tipo— y cama o
  refugio 1 plaza combinada, se reporte o se ofrezca con el
  nombre que sea: una plaza para dormir. Ducha, transporte,
  acompañamiento, salud, espacio cubierto, electricidad y
  presencia no llevan tope diario: Arlex fijó cifras solo para
  los consumibles.
- Al crear necesidades el total del grupo en el reporte,
  necesidades ya cubiertas incluidas —la ayuda ya recibida hoy
  cuenta para hoy—, debe caber en el límite. Al actualizar un
  reporte unificado manda el mayor conteo de personas declarado
  por un miembro; lo que suma un monitor externo se multiplica
  por el conteo del propio hogar, nunca por uno que declare el
  externo. La actualización bloqueada no toca el reporte
  vigente: ni suma, ni pregunta de verificación, ni auditoría.
- Al aceptar un compromiso se cuenta lo ya en escena más lo
  que los compromisos que cubren ya traen más este: si pasa el
  límite, la aceptación se bloquea, la propuesta se retira y
  su capacidad se libera. Es el respaldo para necesidades
  registradas antes del límite y reservas manuales
demasiado grandes.
- El mensaje al propio monitor lleva sus cifras —personas,
  máximo y total— para que corrija el conteo; al monitor
  externo y al proveedor solo la base pública, nunca el tamaño
  del hogar ni lo que ya tiene.
- Límites honestos: un reporte es la necesidad de un día y un
  día nuevo es un reporte nuevo; Eleos aún no distingue dos
  reportes separados sobre la misma persona sin nombre sin
  exponerla, así que el freno es por reporte. La detección de
  patrones entre reportes, con revisión humana y diálogo con
  el monitor, es el paso siguiente. Declarar más personas de
  las reales sube el límite: también lo caza ese paso, no este.

## Data agregada de zona y patrones (2027-01-02, spec v4.12, C-37; correcciones v4.13, C-38)

Segundo freno antifraude, decisión de Arlex: el agente puede
consultar los reportes previos de la misma zona en agregado
para detectar patrones o antipatrones —conteos por tipo de
recurso, cantidades, repeticiones por periodo, monitores y
días distintos, y los reportes propios del monitor en la
zona—, sin personas, sin punto exacto, sin nombres, sin ids
de caso ni notas.

- Zona sin dudas (v4.13, Copilot PR #90): la zona es el
  código postal y el nombre de barrio juntos —un barrio solo
  se repite entre municipios— y ambos son obligatorios y
  filtran la consulta en SQL, proyectando solo los campos
  del agregado, nunca todo el historial.
- Sin mínimo de reportes (Arlex, 2027-01-02): no se da
  nada por hecho y el total de la zona siempre se muestra.
  Lo que protege un hogar es la supresión de desgloses: una
  celda —tipo de recurso, tipo de evento, periodo— con
  menos de 5 reportes detrás se suprime, con supresión
  complementaria de la celda visible más pequeña cuando
  solo una se oculta, para que restar del total no la
  reconstruya. Monitores y días distintos y la media de
  personas también se retienen por debajo de ese umbral;
  los reportes propios del monitor son su dato y siempre
  se muestran. Los co-reporteros verificados cuentan como
  monitores y en los reportes propios.
- El antipatrón solo justifica preguntar. El agente valida
  por diálogo con el monitor, sin sonar a interrogatorio:
  muchas repeticiones son legítimas —la misma familia, un
  comedor, una calle con mucha gente—. La ayuda de hoy nunca
  se retiene ni se niega por un patrón.
- La pregunta y la respuesta del monitor quedan registradas
  en un registro append-only (`record_pattern_dialogue`,
  con guardia de inmutabilidad también en PostgreSQL como
  los demás audit logs, v4.13),
  sin datos de las personas afectadas. Si el monitor lo
  explica, queda cerrado sin consecuencia; solo si el
  patrón persiste tras el diálogo —sin aclarar o sin
  respuesta— pasa a revisión humana
  (`list_pattern_reviews`, solo coordinación), sin sanción
  automática: una persona decide.
- Límites honestos: el agregado no distingue dos reportes
  sobre la misma persona sin nombre, y declarar más personas
  de las reales sigue subiendo el límite diario; el diálogo
  y la revisión humana son el freno, no una prueba de
  fraude. La data de zona puede delatar en desgloses muy
  pequeños: por eso la supresión de celdas con
  complementaria, no un mínimo que cierre la respuesta.

## Página Blazor (2027-01-02, spec v4.14, C-39)

La página de Eleos pasa a Blazor por decisión de Arlex, con los
mismos componentes y estilos MudBlazor de la consola y el mismo
estado reactivo: cada componente reacciona a su propio estado y
al estado general de la app.

- Una sola app WebAssembly (`src/EleosHope.Console`) sirve
  consola, página de llegada (`/`), `/unirse`, estado del
  servicio (`/estado`) y confirmación directa de registro
  (`/account/join`). El servidor pinta en el host compartido
  (`BlazorHost`) qué página es (`eleos-page`) y los hechos
  confirmados —sesión, nombre, correo, token antiforgery y,
  en /unirse, prompt, enlaces de agente, recurso, issuer y URL
  de unión— en meta que los componentes leen una vez; la
  identidad nunca se sondea y ninguna credencial llega al
  cliente.
- Componentes de página: `EleosRoot` (elige página por el
  host), `PaginaHeader` (identidad y acciones de sesión, con
  los formularios reales de cierre), `LandingPage`,
  `StatusPage`, `JoinPage`, `AgentChoice` (cuatro agentes
  iguales; Muse y Gemini copian el mensaje y abren, ChatGPT y
  Claude abren con el mensaje precargado), `FlowGuide` (cinco
  fases con vídeo, avance automático en bucle, sin botones
  Atrás ni Empezar/Siguiente, `prefers-reduced-motion` sin
  autoplay), `ConnectorHelp` (pasos Claude/ChatGPT y QR de
  invitación a /unirse) y `JoinFormPage`.
- Contratos intactos: QR a `/unirse`, cuatro botones de agente
  iguales, registro con nombre solo y zona/organización
  opcionales, activación inmediata, ambos atributos por
  defecto, identidad amarrada al mandato, sin login manual
  como otro usuario, cada botón a su endpoint real y nada
  simulado. El formulario de confirmación es un formulario
  real que publica a `/account/join` con token antiforgery y
  returnUrl saneado.
- Fallback honesto del host: contenido pintado por el servidor
  con enlaces reales —y el formulario real en la
  confirmación— dentro de `#app`, sustituido por Blazor al
  arrancar; si WebAssembly no arranca, la persona sigue
  pudiendo unirse, confirmar o abrir su consola. Sin
  JavaScript, el `noscript` dice lo mismo con enlaces.
- Límites honestos: login de cuentas legadas/Administrator,
  consentimiento OAuth y sala situacional siguen en HTML del
  servidor (`PageShell`); no eran parte de esta slice. La
  primera carga descarga el runtime WebAssembly, después
  caché. No probado en vivo en teléfono hasta que Arlex
  actualice su PC y lo abra por el túnel.

## Correcciones Copilot PR #92 (2027-01-02, spec v4.15, C-40)

La página Blazor de la v4.14 no arrancaba en las páginas
públicas y su fallback dejaba huecos; Copilot lo vio tras la
fusión y se corrige sin cambiar contratos:

- Todas las páginas usan base `/consola/`, donde se sirve el
  runtime WebAssembly; con base `/` Blazor lo pedía en
  `/_framework/` y la llegada, `/unirse`, estado y
  confirmación se quedaban en el fallback. Los enlaces de
  fragmento van absolutos por página (`/#contenido`,
  `/unirse#contenido`), nunca `#contenido` a secas, que con
  esa base sacaba de la página.
- El fallback pintado por el servidor de llegada, `/unirse`
  y estado lleva la identidad y los formularios reales de
  cambiar de cuenta y cerrar sesión con antiforgery —los
  mismos de `PaginaHeader`—, para que con sesión iniciada
  nadie quede atrapado si WebAssembly no arranca o no hay
  JavaScript; anónimo, «Sin sesión» con Entrar y
  Registrarme. La consola no los lleva: su encabezado sigue
  siendo logo y usuario autenticado.
- El fallback de `/unirse` lleva la dirección MCP y los
  pasos de conector de Claude y ChatGPT, porque el mensaje
  no puede crear esos conectores: sin ellos, sin Blazor no
  se podía completar la unión por esos agentes.
- Lo escrito en el formulario de reserva de la confirmación
  mientras descarga WebAssembly se captura en el puente JS
  antes de que Blazor lo sustituya y `JoinFormPage` arranca
  con esos valores —y devuelve el foco al campo—, en vez de
  empezar vacío y deshabilitar la confirmación.
- Sigue sin probarse en vivo en teléfono hasta que Arlex
  actualice su PC y lo abra por el túnel.

## Correcciones Copilot PR #93 (2027-01-02, spec v4.16, C-41)

La base `/consola/` de la v4.15 dejaba fuera las URL públicas
y Blazor se negaba a arrancar en ellas («The URI … is not
contained by the base URI …»); Copilot lo vio tras la fusión
y se corrige sin cambiar contratos:

- La base contiene la URL de cada página: `/` en las
  públicas (llegada, `/unirse`, `/estado` y
  `/account/join`) y `/consola/` en la consola. Los recursos
  WebAssembly se sirven y se configuran por separado desde
  `/consola/`: el script de framework carga con
  `autostart="false"` y el arranque explícito
  (`Blazor.start`) mapea cada recurso `_framework/…` a
  `/consola/_framework/…` con `loadBootResource`, sin pedir
  nunca `/_framework/` en la raíz. Los enlaces de fragmento
  siguen absolutos por página.
- El foco del formulario de reserva se devuelve al campo en
  cuanto existe un identificador pendiente, consumido una
  sola vez antes de la llamada JS y sin depender del primer
  render: el borrador llega de forma asíncrona y el primer
  render puede completarse con el identificador aún vacío.
- El puente JS captura también `document.activeElement` al
  inicializar el borrador: si la persona ya escribía cuando
  el script terminó de descargarse, su `focusin` ocurrió
  antes de registrar el listener y el foco se perdía.
- Sigue sin probarse en vivo en teléfono hasta que Arlex
  actualice su PC y lo abra por el túnel.

## Corrección Copilot PR #94 (2027-01-02, spec v4.17, C-42)

El checklist conservaba dos reglas de bases aparentemente
vigentes: C-40 pedía base `/consola/` en todas las páginas y
C-41, base `/` en las públicas y `/consola/` en la consola.
Se aclara sin cambiar el comportamiento: la regla de bases de
C-41 sustituye la regla de bases de C-40; el resto de C-40
—fragmentos absolutos, fallbacks con sesión y conector, y no
perder lo escrito en el formulario de reserva— sigue vigente.

## Login, consentimiento y sala en Blazor (2027-01-02, spec v4.18, C-43)

Lo que quedaba en HTML del servidor pasa a la misma app Blazor
de la consola y la página, mismos componentes MudBlazor y
estado reactivo general y por componente:

- **Login legado/Administrator** (`/account/login`, página
  `entrar`): solo la puerta web de las cuentas con contraseña;
  identidad amarrada al mandato, sin login manual como otro
  usuario y sin login de voluntario. Formulario real a
  `/account/login` con antiforgery y returnUrl saneado, en el
  componente y en el fallback del host. El puente JS captura
  del formulario de reserva solo el correo y el campo con
  foco; la contraseña nunca se captura ni la lee Blazor, va
  en el campo real directa al servidor —si se escribió en la
  reserva, se reescribe al arrancar—.
- **Consentimiento OAuth** (`/connect/authorize`, página
  `autorizar`): consentimiento explícito en cada
  autorización; el servidor pinta quién, rol, suspensión,
  cliente, permisos pedidos y todos los campos de la petición,
  y el formulario real los devuelve como inputs ocultos con
  antiforgery y la decisión aceptar/denegar de la persona.
  Sus avisos también en Blazor: agente amarrado a su dueño
  (sin formulario de consentimiento y sin revelar al dueño) y
  registro desconocido que debe registrarse otra vez
  (recuperación `invalid_client` intacta para el agente).
- **Sala situacional** (`/sala`, página `sala`): solo
  administración —anónimo a login, sin rol aviso humano 403,
  datos 401/403 como siempre—; tarjetas en el orden
  persistido del Administrador, mapa esquemático de pines con
  la geografía exacta, filtros de pin/urgencia y escala
  barrio/ciudad como estado local, refresco silencioso cada
  30 segundos con la pestaña visible y último estado real si
  falla. El fallback pinta el resumen administrativo y las
  zonas reales que el servidor acaba de cargar.

Base `/` en estas páginas, como en el resto de públicas, con
los recursos WebAssembly desde `/consola/`; cada botón a su
endpoint real y nada simulado. Ya no queda ninguna página
humana en HTML escrito a mano: `PageShell` conserva solo la
paleta y la identidad de sesión que cada host pinta. Sigue
sin probarse en vivo en teléfono hasta que Arlex actualice
su PC y lo abra por el túnel.

## Correcciones Copilot PR #96 (2027-01-02, spec v4.19, C-44)

Dos hallazgos tras la fusión de login/consentimiento/sala
Blazor, corregidos sin cambiar contratos:

- **Recuperación de cliente desconocido antes de
  `UseAuthentication`**: OpenIddict rechaza un `client_id`
  desconocido dentro de `UseAuthentication()`, antes del
  passthrough de endpoint, así que la recuperación colocada
  después nunca corría y el agente recibía ID2052 en vez de
  la página de recuperación o la señal `invalid_client`
  para registrarse otra vez. La recuperación corre ahora
  antes y, solo al pintar la página humana, autentica la
  cookie de Identity explícitamente
  (`IdentityConstants.ApplicationScheme`) para mostrar la
  sesión real —nombre, correo y formularios de salida—,
  nunca un falso «Sin sesión».
- **Sala situacional sin respuestas viejas**: los botones de
  escala barrio/ciudad y el refresco silencioso de 30
  segundos pueden solaparse; cada carga lleva una generación
  de petición y solo la más nueva confirma datos, estado y
  marca de cargado. Una respuesta vieja que llega después de
  una nueva se descarta entera: nunca datos de barrio bajo
  el botón de ciudad ni una foto antigua sobre indicadores
  nuevos.

Sigue sin probarse en vivo en teléfono hasta que Arlex
actualice su PC y lo abra por el túnel.
