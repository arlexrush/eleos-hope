# Eleos Hope — Caso de uso reducido v0.24

**Fecha:** 19 de diciembre de 2026 (v0.23: 16 de diciembre de 2026) · **Estado:** especificación técnica para revisión de Arlex
**Nombre adoptado:** la red se llama **Eleos Hope** y su agente coordinador, **Eleos** —del griego ἔλεος, misericordia o compasión activa—. Frase de apoyo: *misericordia que se mueve*. Repositorio previsto: `eleos-hope`; solución .NET: `EleosHope.McpServer`.

**Cambio principal (v0.24, Arlex 2026-12-19):** toda persona voluntaria
se registra con **los dos atributos por defecto, monitor y proveedor a
la vez**; no hay elección monitor-o-proveedor. Si no quiere ofrecer
nada, simplemente no publica ninguna oferta; si no reporta, no pasa
nada: el atributo queda para cuando lo necesite. Su perfil de proveedor
se crea vacío al registrarse. Quien coordina es el software: el rol se
llama **Eleos_Coordinador** y no es un rol al que un voluntario se
registra. **Administrator** queda como llave del propietario. Consola
canónica v1.12 (sistema de diseño cerrado, ver §15).

**Cambio principal (v0.23):** el artefacto es un **cliente MCP** conectado a un **servidor MCP** alojado en la máquina virtual de Hetzner de Arlex. El agente personal recomendado es Muse por ser gratuito y fácil de implementar y usar, pero el protocolo admite otros agentes personales, como Claw o Hermes. El coordinador tendrá además un **dashboard de sala situacional configurable por escala geográfica**. En el fondo, el sistema es una **plataforma logística humanitaria**: demanda, inventario distribuido, asignación, entrega y seguimiento.

## 1. Arquitectura mínima

```
Monitor
  └─ agente personal (Muse recomendado)
       └─ artefacto / cliente MCP ──────────────┐
                                                  │
Proveedor de asistencia                           ▼
  └─ agente personal u operativo          VM en Hetzner
       └─ artefacto / cliente MCP ──────► servidor MCP
                                                  ├─ agente coordinador
                                                  ├─ registro de casos
                                                  ├─ índice de inventario
                                                  ├─ compromisos y seguimiento
                                                  └─ sala situacional por permisos
```

- El **agente personal** conversa con la persona voluntaria —monitor y proveedor a la vez—, caracteriza la situación y usa las herramientas MCP.
- El **cliente MCP** es el artefacto común: misma interfaz para todo voluntario, con permisos de ambos atributos (reportar y ofrecer); `coordination:manage` pertenece solo a Eleos_Coordinador.
- El **servidor MCP** expone las herramientas y protege el acceso.
- **Eleos_Coordinador** vive del lado del servidor: es la identidad del software que coordina —clasifica, busca recursos, propone asignaciones, sigue plazos y escala—; ninguna persona se registra como Eleos_Coordinador.
- La **base de datos del servidor** es la fuente de verdad de casos y compromisos. El inventario sigue bajo control de cada proveedor; el servidor guarda un índice con fecha de última confirmación.

### Distribución e incorporación de monitores

El código vive en GitHub (`eleos-hope`), pero el monitor no necesita descargar ni ejecutar un cliente MCP local: su agente personal ya es el cliente MCP. La incorporación principal será remota:

1. La persona recibe una invitación o código QR de Eleos Hope.
2. Añade el conector remoto de Eleos en su agente —URL HTTPS del servidor MCP— y autoriza el acceso con OAuth.
3. El servidor registra a la persona como voluntaria con ambos atributos (monitor y proveedor), crea su perfil de proveedor vacío, le concede el mandato con los permisos de ambos —nunca `coordination:manage`— y entrega al agente las instrucciones, prompts y esquema de ficha vigentes.
4. Las actualizaciones llegan desde el servidor, sin reinstalar nada en el teléfono.

GitHub alojará además un kit de cliente para agentes con ordenador o terminal: configuración de conector, instrucciones/skill de monitor y, solo si hace falta acceso local, un puente MCP local publicado como release firmada con checksum y versión fijada. Un agente con shell y permiso de su usuario podrá descargarlo e instalarlo; los chatbots de consumo no ejecutan código arbitrario de GitHub por su cuenta, y la autorización inicial siempre la da la persona.

### Sin LLM en el servidor

Eleos no integrará ningún LLM. La inteligencia conversacional está en los agentes personales de monitores y proveedores: ellos levantan la data, caracterizan y elaboran la ficha. Eleos, en el servidor, será determinista y auditable: valida la ficha, aplica reglas de urgencia y consentimiento, busca inventario, propone asignaciones por distancia, capacidad, frescura y ajuste, y gestiona compromisos, plazos, escaladas y el dashboard. Sin coste por token, sin enviar datos sensibles a un proveedor externo y sin depender de que un modelo externo esté disponible.

## 2. Caso único inicial

Una persona en situación de calle es visualizada por un monitor. El monitor se lo dice a su agente. El agente genera el reporte, geolocaliza la incidencia, la caracteriza y la envía por MCP al coordinador. El coordinador consulta el inventario distribuido, invita al proveedor adecuado y gestiona el compromiso hasta aplicar el recurso, derivar o escalar.

## 3. Ficha de reporte v0.1

| Campo | Contenido |
|---|---|
| `case_id` | Identificador generado por el servidor |
| `report_type` | `street_homelessness`, `older_person_alone`, `emotional_distress`, `emergency` |
| `observed_at` | Fecha y hora de la observación |
| `reported_by` | Monitor autenticado; no se muestra públicamente |
| `location_exact` | Latitud/longitud; acceso solo Eleos_Coordinador y proveedor asignado |
| `location_public` | Barrio o celda geográfica amplia para estadísticas |
| `people_count` | Número aproximado de personas afectadas |
| `description` | Relato breve del monitor, sin datos personales innecesarios |
| `needs` | Necesidades codificadas: comida, agua, manta, ropa, higiene, ducha, cama, transporte, acompañamiento, atención sanitaria |
| `urgency` | `immediate`, `today`, `24_72h`, `planned` |
| `observable_risks` | Frío, lluvia, movilidad reducida, desorientación, herida visible, peligro, menor presente |
| `consent` | `accepts_help`, `refuses_contact`, `not_asked`, `unable_to_ask` |
| `repeat_sighting` | Primera vez, visto varias veces, caso conocido |
| `requested_resources` | Recursos concretos solicitados y cantidades |
| `resources_at_scene` | Recursos ya presentes o en acción al reportar: tiempo del monitor, agua, comida, manta, teléfono, idioma, vehículo u otro |
| `remaining_needs` | Necesidades que quedan después de aplicar los recursos ya presentes |
| `characterisation_confidence` | Alta, media o baja; qué falta por confirmar |
| `status` | Detectado, caracterizado, proveedor invitado, compromiso aceptado, contacto realizado, cubierto, derivado, rechazado, no localizado, cerrado |

Reglas: se identifica la situación, no la identidad. Sin reconocimiento facial. Foto solo si aporta algo operativo y no expone a la persona; por defecto, sin foto.

## 4. Modelo de inventario distribuido

Cada proveedor controla sus recursos. Eleos_Coordinador no es dueño del inventario: lo consulta, propone reservas y registra compromisos confirmados.

### Proveedor

Cualquier persona puede ser proveedora de recursos, incluido su tiempo presencial y incluido el monitor que genera el reporte. Los roles no son excluyentes: una misma persona puede detectar un caso, aportar un recurso inmediato, transportar otro recurso y hacer seguimiento.

- `provider_id`, nombre o seudónimo operativo, tipo: persona, iglesia, entidad, comercio, servicio público, voluntariado.
- Nodos o sedes con ubicación y radio de actuación; en una persona, zona habitual y disponibilidad, sin publicar su ubicación en tiempo real.
- Responsable humano y canal de escalada.
- Horarios, estado operativo, límites y nivel de verificación.
- Recursos personales posibles: tiempo presencial, escucha, idioma, conocimiento del barrio, teléfono, comida, agua, ropa, habilidades, vehículo y capacidad de transporte.

### Recurso

- `resource_type`: comida, agua, manta, ropa, kit de higiene, ducha, cama, plaza de acogida, transporte, pareja de voluntarios, acompañamiento, atención sanitaria, espacio cubierto, electricidad, vehículo u otro.
- Unidad: ración, kit, plaza, hora, viaje, persona voluntaria.
- Restricciones: horario, zona, perfil atendido, necesidad de cita, accesibilidad.

### Oferta de capacidad

- `provider_id` y nodo geográfico.
- Cantidad total, reservada y disponible.
- Ventana temporal de disponibilidad.
- Tiempo mínimo de preparación.
- Distancia o radio máximo.
- Última confirmación y caducidad del dato.
- Política de reserva: confirmación automática dentro de límites preautorizados o confirmación humana siempre.

El servidor mantiene un índice geográfico del inventario. Si un proveedor no actualiza su capacidad, el dato se marca como caducado y baja su prioridad. Una reserva del coordinador es provisional hasta que el proveedor la confirma, salvo límites pequeños preautorizados por escrito.

## 5. Asignación de recursos

El coordinador ordena candidatos por:

1. Capacidad real y dato fresco.
2. Distancia y tiempo estimado.
3. Ajuste a la necesidad y restricciones.
4. Urgencia del caso.
5. Carga reciente del proveedor, para no quemar siempre al mismo.
6. Historial de cumplimiento.

Cada asignación crea un compromiso con recurso, cantidad, responsable, hora objetivo y estado. Si vence el plazo sin confirmación o sin contacto, el coordinador busca alternativa y escala al humano de guardia.

### Recursos ya en acción

Al generarse un reporte, normalmente ya hay recursos en acción: el monitor está presente, puede quedarse un tiempo, hablar con la persona, ofrecer agua o comida, llamar, acompañar o transportar algo. Su agente debe preguntar y registrar qué puede aportar en ese momento y durante cuánto tiempo. El coordinador descuenta eso de la necesidad total y solo moviliza lo que falta.

### Transporte como recurso esencial

El transporte no es un detalle posterior: es el recurso que moviliza a los demás. Una manta en una iglesia, una ducha en una entidad o un voluntario en otro barrio solo sirven si alguien o algo conecta origen y destino.

Cada oferta de transporte registra:

- Persona o proveedor y medio: a pie, bicicleta, moto, coche, furgoneta u otro.
- Capacidad: pasajeros, volumen o peso de carga y accesibilidad.
- Origen aproximado, radio, horario y tiempo disponible.
- Qué puede mover: recursos, voluntarios o, con consentimiento y seguridad, a la persona atendida.
- Restricciones: distancia máxima, combustible, necesidad de acompañante, zonas no seguras.

El coordinador puede crear cadenas logísticas: por ejemplo, una persona aporta mantas, otra las transporta, el monitor permanece con la persona atendida y una iglesia confirma ducha para la mañana siguiente. Cada tramo es un compromiso con responsable y hora.

## 6. Herramientas MCP iniciales

### Monitor

- `create_case(report)` — crea el caso y devuelve id, urgencia y posibles duplicados.
- `update_case(case_id, changes)` — corrige ubicación, necesidad o consentimiento.
- `get_case_status(case_id)` — estado y próximo paso, sin datos sensibles de terceros.
- `add_observation(case_id, note)` — seguimiento del monitor.

### Proveedor

- `register_provider(profile)` — alta del proveedor, persona u organización, y sus nodos.
- `publish_capacity(offers)` — publica o actualiza inventario, incluido tiempo presencial.
- `publish_transport(offers)` — publica capacidad de transporte de recursos, voluntarios o personas.
- `list_invitations()` — casos propuestos según zona y recursos.
- `accept_commitment(case_id, resource, quantity, eta)` — confirma recurso y hora.
- `decline_invitation(case_id, reason)` — rechaza y ayuda a reasignar.
- `record_outcome(case_id, outcome)` — contacto, entrega, derivación o imposibilidad.

### Coordinación y sala situacional

- `find_resources(need, location, radius, time_window)` — búsqueda geográfica de capacidad.
- `reserve_resource(case_id, offer_id, quantity, expires_at)` — reserva provisional.
- `escalate_case(case_id, reason)` — pasa al humano de guardia.
- `public_situation_summary(area, period)` — agregados sin identidad ni ubicación exacta.

## 7. Desarrollo local expuesto por túnel WireGuard

Antes de producción, Eleos se desarrolla en local y se expone a internet sin ngrok mediante un túnel WireGuard entre el PC de Arlex y la VM de Hetzner: los agentes llegan a `https://mcp.eleoshope.org` y el flujo OAuth a `https://auth.eleoshope.org`; el proxy inverso de la VM termina TLS para ambos nombres y reenvía por el túnel (red 10.77.0.0/24) al API Gateway local (EleosHope.Gateway, YARP), que enruta /mcp, /api, /.well-known y /sala al Api/MCP y, solo en el host auth, /.well-known, /connect y /account al Api (OpenIddict + Identity). La VM solo hace de fachada; el código, la base de datos, RabbitMQ y Redis corren en local y solo el Gateway recibe tráfico externo: en el Docker Compose de desarrollo PostgreSQL, RabbitMQ y Redis publican sus puertos únicamente en 127.0.0.1, nunca en la red local ni en internet. Autenticación igual que producción. Al desplegar, el proxy cambia el destino del túnel a los contenedores de la VM sin cambiar la URL pública. Detalle y configuraciones en `docs/wireguard-dev-tunnel.md` del scaffold.

## 8. Despliegue inicial en Hetzner

- Eleos compartirá la VM CX23 de producción de Kynakee en Falkenstein (2 vCPU, 4 GB RAM, 40 GB disco), decisión de Arlex del 2026-12-15. Aislamiento obligatorio dentro de la VM: proyecto Docker Compose, red, volúmenes, base de datos, credenciales y secretos propios, sin compartir ninguno con Kynakee; límites de CPU y memoria por contenedor para que Eleos no degrade Kynakee ni al revés; dominio propio eleoshope.org (Arlex lo comprará en Cloudflare, donde consta disponible el 2026-12-15) tras el proxy inverso, con mcp.eleoshope.org para el conector, auth.eleoshope.org para el emisor OAuth/OpenIddict, sala.eleoshope.org para la sala situacional y www.eleoshope.org para la página pública, todos apuntando a la IP de la VM; mcp y auth en modo DNS only en Cloudflare para no interferir con el streaming MCP ni OAuth; firewall solo con 80/443 y SSH, sin exponer PostgreSQL, RabbitMQ ni Redis; copias cifradas propias con restauración probada. Si el piloto crece o Kynakee lo nota, Eleos se traslada a una VM propia sin cambiar la arquitectura.
- Servidor MCP por HTTPS con transporte Streamable HTTP.
- Base de datos PostgreSQL con PostGIS para casos, inventario geográfico y compromisos.
- Autenticación y autorización: servidor de autorización propio con **OpenIddict** sobre ASP.NET Core Identity y PostgreSQL, emisor `https://auth.eleoshope.org`. OAuth 2.1 con authorization code + PKCE S256 para agentes MCP, indicador de recurso (RFC 8707) que ata cada token a `https://mcp.eleoshope.org/mcp`, metadatos de recurso protegido (RFC 9728) y registro de clientes por Client ID Metadata Document con Dynamic Client Registration como compatibilidad. Acceso humano a la sala situacional con OpenID Connect y cookie segura del mismo emisor; invitación previa obligatoria para crear cuenta, sin registro abierto. Autorización en el Api por scopes (`cases:report`, `cases:read-own`, `capacity:publish`, `commitments:respond`, `coordination:manage`, `situation:read-aggregate`) más políticas de dominio por actor, rol, organización, zona y mandato del agente; el Gateway solo hace rate limiting y validación gruesa. Tokens de acceso cortos, refresh con rotación y revocación por actor, agente y organización; auditoría de cada lectura de ubicación exacta.
- Seguridad por capas Gateway/Api: el Gateway es la única superficie pública y hace defensa perimetral (TLS, rate limiting por IP real y por actor —detrás del proxy de la VM y del túnel, el Gateway solo acepta X-Forwarded-For de proxies conocidos configurados, para que el límite no se aplique a todos los monitores como si fueran una sola IP—, límite de tamaño y timeouts, cabeceras de seguridad, correlación, rechazo temprano de tokens ausentes o mal formados en rutas protegidas); no contiene lógica de negocio ni decide autorización fina. El Api es la autoridad: valida firma, emisor, audiencia y expiración del token, exige scopes por herramienta MCP/endpoint y aplica políticas de dominio y propiedad del recurso (actor, rol, organización, zona, mandato y compromiso asignado) antes de tocar datos. El Api no publica puertos: solo acepta tráfico del Gateway en la red interna, con secreto compartido o mTLS entre ambos para impedir bypass, y solo confía en cabeceras X-Forwarded-* venidas del Gateway. La sala situacional usa cookie OIDC HttpOnly/Secure/SameSite con antiforgery; el MCP usa bearer token sin cookies. Secretos fuera del repo, claves de firma rotadas y auditoría con correlation id de extremo a extremo.
- Registro de auditoría de lecturas y cambios.
- Copias de seguridad cifradas y restauración probada.
- Panel web mínimo de sala situacional con vistas por rol.
- Notificaciones inicialmente por el propio agente al consultar invitaciones; después, aviso push, correo o mensajería según el actor.

No se necesitan credenciales de la VM para diseñar ni prototipar localmente. El despliegue real se hará cuando Arlex decida dominio/subdominio y acceso.

## 9. Modo emergencia

La misma red puede ampliarse a DANA, inundación, terremoto, clima extremo o guerra cambiando escala y reglas:

- El reporte puede describir una zona afectada y muchas personas, no solo un caso individual.
- El inventario incorpora refugio, agua, comida, transporte, generadores, embarcaciones, herramientas, personal sanitario y voluntariado.
- La sala situacional muestra necesidades y capacidad por zona, con retraso y agregación cuando publicar ubicación exacta ponga en riesgo a las personas.
- El coordinador prioriza por riesgo vital y evita duplicar esfuerzos.
- La red apoya y deriva a los servicios oficiales de emergencia; no sustituye al 112 ni interfiere en rescates.
- En guerra o violencia, la seguridad de monitores, proveedores y personas atendidas manda: ubicaciones restringidas, datos mínimos y publicación diferida.

## 10. Prueba reducida

1. Un monitor con Muse y cliente MCP.
2. Servidor MCP de prueba con un caso simulado.
3. Un proveedor simulado, idealmente una iglesia, con inventario pequeño: kits, mantas y dos voluntarios.
4. Flujo completo: reporte geolocalizado → caracterización → búsqueda de inventario → invitación → aceptación → contacto registrado → cierre.
5. Medir tiempo total, preguntas necesarias, precisión de la ficha, frescura del inventario y ausencia de filtraciones.

Si funciona, se repite con un caso real de baja complejidad y consentimiento claro. Después se añaden monitores y proveedores sin cambiar el protocolo.

## 11. Dashboard de sala situacional

El servidor MCP es la interfaz para agentes. El dashboard es la interfaz humana del mismo sistema y lee la misma base de datos de casos, inventario, compromisos y resultados. El agente coordinador también podrá consultar agregados y preparar vistas mediante herramientas MCP.

### Escalas geográficas

La misma información se agrega según el nivel de zoom y el permiso del usuario:

1. **Caso:** punto exacto y detalle operativo; solo coordinador y proveedor asignado.
2. **Calle o manzana:** agrupación de casos cercanos; vista operativa restringida.
3. **Barrio:** demanda, capacidad, casos abiertos, necesidades sin cubrir y tiempos de respuesta.
4. **Distrito o municipio:** balance oferta/demanda, proveedores activos y cuellos de botella.
5. **Área metropolitana o comarca:** redistribución de recursos entre municipios.
6. **Provincia, comunidad autónoma o país:** tendencias, capacidad total, emergencias y necesidades estructurales.

Al alejar el zoom, los puntos se convierten en celdas o polígonos agregados. La vista pública nunca muestra identidad ni ubicación exacta de una persona vulnerable.

### Capas configurables

- **Demanda:** casos por tipo, urgencia, estado y necesidad.
- **Oferta:** inventario disponible, reservado, caducado y en tránsito.
- **Proveedores y nodos:** iglesias, entidades, comercios, almacenes y servicios.
- **Compromisos:** aceptados, en curso, vencidos, entregados y fallidos.
- **Cobertura:** zonas con demanda sin proveedor cercano.
- **Tiempo:** evolución por hora, día, semana o evento de emergencia.
- **Alertas:** casos sin respuesta, inventario crítico, proveedores saturados y datos caducados.

Cada usuario podrá guardar vistas: por ejemplo, “Valencia esta noche”, “manta y comida por barrio”, “capacidad de duchas esta semana” o “DANA: agua y refugio por municipio”.

### Vistas por rol

- **Pública:** agregados, tendencias, necesidades sin cubrir y llamadas a la acción.
- **Monitor:** sus reportes y estado de seguimiento.
- **Proveedor:** su inventario, invitaciones, compromisos y zona de actuación.
- **Coordinador:** operación completa, excepciones, asignaciones y escaladas.
- **Emergencia:** demanda masiva, capacidad regional, rutas o zonas inaccesibles y prioridades.

## 12. Modelo logístico

| Logística clásica | En esta red |
|---|---|
| Demanda | Casos y necesidades caracterizadas |
| Inventario | Recursos y capacidades bajo control de proveedores |
| Almacenes / nodos | Iglesias, entidades, comercios, sedes y voluntarios |
| Pedido | Compromiso de aplicar un recurso a un caso |
| Reserva | Capacidad apartada provisionalmente |
| Transporte / última milla | Voluntarios, vehículos, acompañamiento o derivación |
| Entrega | Contacto realizado y recurso aplicado |
| Excepción | Sin capacidad, no localizada, rechazo, plazo vencido |
| Indicadores | Tiempo de respuesta, cobertura, cumplimiento, necesidad no cubierta |

La diferencia con la logística comercial es el objetivo: no optimizar coste o velocidad a secas, sino **cobertura digna, prioridad por riesgo, consentimiento y no dejar zonas ni personas fuera**.

## 13. Dirección técnica

- Construcción **local primero**, con dos entornos: **develop** y **production**.
- El cliente MCP debe funcionar no solo en Muse, también en otros agentes o chatbots como ChatGPT, Claude o Gemini. Por tanto, se implementará MCP remoto estándar por Streamable HTTP, con herramientas, prompts y recursos bien descritos; cualquier limitación de un cliente concreto se cubrirá con la misma API REST/OpenAPI del servidor.
- El agente del monitor debe ser suficientemente inteligente para levantar la data en conversación y elaborar la ficha de reporte. El servidor ayuda con el esquema, prompts de caracterización, validaciones y errores accionables; no se le pide al monitor llenar un formulario largo.
- Control de versiones en GitHub.
- Código con **arquitectura limpia + vertical slices**, patrones de diseño donde aporten beneficio real, mínima cantidad de código legible y mantenible.
- Referencia de estilo y estructura: el MCP server de Arlex en `C:\NET_Dev\IgnakeeAI.McpServer.Supplier`, en .NET 10, también en GitHub como `arlexrush/IgnakeeAI.McpServer.Supplier`, con proyectos Api, Application, Domain, Infrastructure y McpTools.

### Forma propuesta del código

Monolito modular en .NET 10, sin microservicios prematuros:

- `Domain`: entidades, enums y reglas puras de casos, inventario, compromisos y transporte.
- `Application`: vertical slices por caso de uso (`CreateCase`, `PublishCapacity`, `AcceptCommitment`, `RecordOutcome`, `SituationSummary`), contratos y puertos.
- `Infrastructure`: EF Core, PostgreSQL/PostGIS, autenticación, notificaciones y adaptadores externos.
- `Api`: host ASP.NET Core que expone MCP, REST/OpenAPI y el dashboard de sala situacional.
- `McpTools`: herramientas MCP finas que delegan en los slices de Application; sin lógica de negocio duplicada.
- `Tests`: pruebas de dominio, slices e integración MCP.

Patrones solo donde paguen su coste: CQRS ligero por slice, Result para errores esperados, Specification/Strategy para emparejar recursos, Outbox para notificaciones fiables y eventos de dominio para auditoría y dashboard.

### DDD: entidades, agregados base y objetos de valor

El dominio se modelará con **DDD táctico**, con clases base mínimas y sin entidades anémicas:

- `Entity<TId>`: identidad y auditoría básica.
- `AggregateRoot<TId>`: raíz de agregado, eventos de dominio pendientes y control de concurrencia.
- `ValueObject`: igualdad por valor e inmutabilidad.
- `DomainEvent`: hecho ocurrido dentro del dominio, convertido luego en evento de integración cuando cruza procesos.

Contextos delimitados iniciales:

- **Case Intake:** agregado `CareCase`, con entidades `Observation`, `CaseNeed` y `ResourceAtScene`; objetos de valor `GeoPoint`, `PublicLocation`, `Consent`, `Urgency` y `TimeWindow`.
- **Resource Inventory:** agregado `Provider`, con entidades `ProviderNode`, `CapacityOffer` y `TransportOffer`; objetos de valor `ResourceType`, `Capacity`, `ServiceArea`, `Schedule` y `ContactChannel`.
- **Coordination/Logistics:** agregado `Commitment`, que une caso, proveedor, recurso o transporte, plazo y resultado; entidades `CommitmentLeg` para cadenas logísticas.
- **Situation Awareness:** modelo de lectura/proyección para dashboard, no agregado transaccional; se alimenta de eventos.
- **Identity/Access:** actores, roles y mandatos de agente; referencia a los demás contextos por ID, sin acoplarlos.

Estructura de carpetas del proyecto Domain, separando las estructuras de datos por contexto y por tipo:

```text
Domain/
  SharedKernel/
    Abstractions/    IEntity, IAggregateRoot, IDomainEvent, ISpecification
    Base/            Entity, AggregateRoot, ValueObject, DomainEvent
    Exceptions/
    Results/         Result, Error
    ValueObjects/    GeoPoint, TimeWindow, ContactChannel
  Cases/
    Aggregates/      CareCase
    Entities/        Observation, CaseNeed, ResourceAtScene
    ValueObjects/    PublicLocation, Consent, Urgency
    Enums/
    Events/
    Services/
  Providers/
    Aggregates/      Provider
    Entities/        ProviderNode, CapacityOffer, TransportOffer
    ValueObjects/    ResourceType, Capacity, ServiceArea, Schedule
    Enums/
    Events/
    Services/
  Coordination/
    Aggregates/      Commitment
    Entities/        CommitmentLeg
    ValueObjects/
    Enums/
    Events/
    Specifications/
    Services/
  Identity/
    Aggregates/      Actor
    Entities/        AgentMandate
    ValueObjects/
    Enums/
    Events/
```

`SharedKernel` es el núcleo compartido entre contextos: allí viven todas las abstracciones y bases del dominio —entidades, agregados, eventos, especificaciones, resultados y errores—, las excepciones de dominio y los objetos de valor realmente comunes y estables. No contiene agregados ni reglas propias de un contexto; si un concepto significa cosas distintas en dos contextos, cada uno tendrá su propio tipo. Los puertos de aplicación, como repositorios, reloj o notificaciones, viven en Application; sus implementaciones, en Infrastructure.

Reglas del modelo:

- Solo la raíz del agregado se carga y guarda como unidad consistente; otros agregados se referencian por ID.
- Las invariantes viven en el agregado: un caso no se cierra sin resultado o motivo, una capacidad no se reserva por encima de lo disponible, un compromiso vencido no puede aceptarse, y la ubicación exacta no forma parte de la vista pública.
- Los slices de Application orquestan; no contienen reglas de dominio duplicadas.
- EF Core mapea los agregados sin filtrar persistencia al dominio; repositorios solo por raíz de agregado y solo donde aporten claridad.

### Eventos de integración: Wolverine + RabbitMQ + workers

Sí habrá eventos de integración, así que se usará **Wolverine** como bus de mensajes y orquestación interna, con **RabbitMQ** como transporte entre procesos y un **Worker** separado para trabajo asíncrono.

- El host Api/MCP escribe el caso y publica el evento en la misma transacción mediante **outbox durable** en PostgreSQL.
- RabbitMQ transporta eventos como `CaseReported`, `CapacityPublished`, `CommitmentAccepted`, `CommitmentExpired`, `OutcomeRecorded` y `CaseEscalated`.
- El Worker consume y ejecuta: invitar proveedores, notificar, vigilar plazos, escalar, actualizar proyecciones del dashboard e invalidar caché.
- Cada consumidor es **idempotente** mediante inbox/deduplicación por `message_id`.
- Políticas de reintento con espera exponencial y jitter para fallos transitorios; errores permanentes o mensajes venenosos van a **dead-letter queue** con alerta, no se reintentan eternamente.
- Los eventos llevan versión de contrato y solo los datos necesarios; la ubicación exacta no viaja a consumidores que no la necesitan.

En develop, RabbitMQ y Worker corren en Docker Compose junto al servidor. En production, la misma composición en la VM de Hetzner, con la consola de RabbitMQ no expuesta públicamente.

### Caché: sí, selectiva

Conviene caché, pero no como fuente de verdad. Se usará **HybridCache** de .NET: memoria local en develop y Redis como respaldo distribuido en production cuando haya más de una instancia o el dashboard lo exija.

- **Cachear:** agregados del dashboard por zona y escala, índice caliente de capacidad por recurso y área, datos de referencia y configuración de vistas.
- **TTL corto** para capacidad e indicadores operativos, con invalidación por eventos de Wolverine al cambiar inventario o casos.
- **No cachear como verdad:** consentimiento, estado exacto de un caso, compromiso aceptado ni ubicación exacta de una persona vulnerable. Eso se lee de PostgreSQL.
- Protección contra estampida y claves por entorno, zona, escala y rol, para no mezclar vista pública con vista operativa.

### Entornos

- **Develop local:** Docker Compose con servidor Api/MCP, Worker, RabbitMQ, Redis, PostgreSQL/PostGIS y datos semilla; configuración por variables de entorno; migraciones reproducibles.
- **Production:** VM de Hetzner con la misma composición, HTTPS, copias de seguridad, secretos fuera del repo y despliegue desde GitHub.
- GitHub Actions: build, tests y publicación de imagen; promoción a production solo desde una versión etiquetada.

## 14. Decisiones de Arlex

- Nombre adoptado: red **Eleos Hope**, agente coordinador **Eleos**, repositorio `eleos-hope`.
- Primer proveedor real: iglesia o grupo cristiano local.
- Zona del primer caso y recursos iniciales del inventario.
- Primera vista del dashboard: barrio, ciudad o emergencia simulada.


## 15. Incorporación por QR público (v0.23, implementado 2026-12-16; doble atributo v0.24, 2026-12-19)

Flujo aprobado por Arlex el 2026-12-16, tras el primer end-to-end local:

1. **QR público** (redes, tarjetas, pancartas, landing) → `eleoshope.org/unirse`.
   El QR solo apunta al dominio propio verificable; nunca ordena a un agente
   conectarse a una URL arbitraria. Junto al QR impreso va la URL escrita.
2. **Página `/unirse`** (Api, pública): explica la red en lenguaje llano.
   **Cuatro agentes al mismo nivel: Muse, Gemini, ChatGPT y Claude**
   (decisión de Arlex, 2026-12-16: primero recomendó Muse y Gemini tras
   probar el flujo —Gemini construyó la mejor consola— y el mismo día
   subió ChatGPT y Claude a botones principales porque han mejorado la
   experiencia). Cuatro botones grandes con icono, responsive (2x2 o
   columna en teléfono): «Unirme con Muse» y «Unirme con Gemini» copian
   el prompt y abren el agente en un toque (muse.ai /
   gemini.google.com; ninguno soporta prompt precargado por URL, la
   página indica «pega el mensaje copiado y envíalo»); «Unirme con
   ChatGPT» (`chatgpt.com/?q=…`) y «Unirme con Claude»
   (`claude.ai/new?q=…`) enlazan directo con el prompt precargado
   (parámetro observado, no contrato oficial). Se mantienen la URL del conector
   MCP, el issuer OAuth y el enlace al registro directo.
   El prompt referencia la **especificación canónica y versionada de la
   consola** en `GET /unirse/consola` (markdown: secciones, guía paso a
   paso, protocolo de dignidad, herramientas MCP): el agente la lee y
   construye el artefacto-consola siempre igual, **una vez**, y lo
   reutiliza en sesiones futuras; solo lo actualiza si la versión de la
   especificación cambia.
   **Regla anti-simulación** (lección de la prueba con Gemini,
   2026-12-16: al no alcanzar `localhost` desde su entorno, la consola
   simuló la conexión, inventó un client_id y marcó pasos completados):
   nunca marcar conexión, registro ni reporte como
   completados sin respuesta real del servidor Eleos; si no es
   alcanzable, decirlo claramente, quedarse en modo borrador local
   etiquetado como borrador y no inventar client_id, tokens ni avisos.
   **Norma de diseño** (decisión de Arlex, 2026-12-16, reafirmada el
   mismo día: «La consola de Gemini debe ser la norma para los agentes
   y chats». La consola de referencia es la construida por Gemini
   —estructura, secciones, guía paso a paso, protocolo de dignidad,
   colores y UI/UX responsive mobile-first— y todo agente personal o
   chat debe reproducirla, no inventar otra; los monitores usarán
   esencialmente un teléfono inteligente): paleta exacta —cabecera azul
   petróleo `#0f3542`, acento verde azulado `#1f6f5c`, fondo crema
   cálido `#f7f3ea`, tarjetas blancas `#ffffff`, texto `#17323c`,
   secundario `#52676f`, acento suave `#e3efe9`, bordes `#e4ded0`—;
   cabecera oscura con marca, lema «misericordia que se mueve» e
   insignias de estado real; tarjetas blancas redondeadas con sombra
   suave; protocolo de dignidad en tarjeta oscura; guía paso a paso
   numerada con progreso real; tipografía del sistema legible (base
   17px); responsive mobile-first —una columna en el teléfono, botones
   a ancho completo con mínimo 48px de alto, sin scroll horizontal; en
   escritorio ancho máximo centrado y dos columnas donde encaje—;
   accesible (contraste, foco visible, etiquetas, objetivos táctiles
   grandes). La norma vive en la especificación canónica
   `GET /unirse/consola` (v1.5) y se aplica igual a las páginas del Api
   que ve la persona: `/unirse`, raíz, login, registro de voluntariado y
   consentimiento OAuth, con CSS en línea compartido y sin dependencias
   externas.
   **Principio gráfico y breve** (decisión de Arlex, 2026-12-16: la
   página tenía mucho texto; es un flujo corto —QR a la página, página
   al agente + prompt—): gráfico antes que texto. `/unirse` se abre con
   ilustración SVG en línea y titular corto, el flujo en 3 iconos
   (escaneas → tu agente te guía → cuidas), botones grandes de los cuatro agentes
   y tarjetas-icono de lo que la persona podrá hacer (registrarse,
   entrar, reportar, ofrecer recursos, georreferenciarse), una frase
   corta por tarjeta; lo técnico (conector/issuer, otros agentes) va en
   un detalle plegable discreto al final. Acentos alegres cálidos —sol
   `#f2b544`, coral `#e8836b`— solo para ilustración, iconos y
   destacados, con alegría sobria y digna. La consola canónica
   `GET /unirse/consola` (v1.5) refuerza las especificaciones UI/UX,
   diseño y estilos: principios (gráfico antes que texto, una acción
   principal por pantalla, iconografía consistente, estados visuales
   claros), sistema visual (paleta con acentos, espaciado, radios,
   sombras, tipografía, tamaños táctiles), patrones por tarea
   (registro, autenticación, reporte con mapa/zona, recursos,
   georreferencia con interruptor de servicio y consentimiento),
   microcopys cortos, accesibilidad y responsive teléfono primero, para
   que el agente gestione óptimamente los recursos sin exponer a nadie.
   **Animaciones del flujo** (petición de Arlex, 2026-12-16): animaciones
   CSS en línea, suaves y con propósito, para mantener la atención y
   hacer la experiencia fácil y resumida —el flujo escanea → agente →
   cuida se ilumina en secuencia, la ilustración se mueve sutilmente
   (sol que respira, corazón que late), las tarjetas aparecen al entrar
   y los botones responden al toque—, solo `transform`/`opacity`, sin
   dependencias externas ni coste en el teléfono, y respetando
   `prefers-reduced-motion`. La consola canónica v1.5 lo recoge como
   norma de movimiento para agentes y chats: qué animar, duraciones
   suaves, nada que distraiga de la acción principal, reduced-motion
   obligatorio y estados de carga/conexión animados pero honestos, sin
   simular progreso ni conexión.
   **Consola embebida en el agente** (énfasis de Arlex, 2026-12-16):
   el prompt de `/unirse` y la especificación canónica v1.5 lo dicen
   explícito y temprano —el agente o chat se encarga de construir la
   consola y esta debe quedar embebida en su espacio de trabajo
   (artefacto/canvas persistente de la conversación), no una página
   externa ni código suelto; persistente y reutilizable en sesiones
   futuras, actualizada solo si cambia la versión de la especificación.
   Prohibido derivar a la persona a webs externas para operar
   (registrarse, reportar, publicar recursos, georreferenciarse): todo
   ocurre dentro de la consola embebida vía MCP; la única salida es la
   página segura de Eleos para login/consentimiento OAuth.
   **3D didáctico tipo juego** (petición de Arlex, 2026-12-16):
   `/unirse` incluye una escena tridimensional ligera del barrio
   (casas, personas, corazón; CSS 3D en línea, sin dependencias) con
   mini-juego guiado en 5 pasos —escaneas el QR, eliges tu agente, tu
   agente construye la consola, te registras y ya cuidas, reportas/
   ofreces y el corazón llega—, interacción táctil (tocar para avanzar,
   arrastrar para girar), progreso visual, textos mínimos y celebración
   breve que desemboca en los botones de agente. Mobile-first y ligero
   en teléfono modesto (geometría simple, pausa fuera de pantalla),
   `prefers-reduced-motion` con versión estática equivalente y la
   explicación también en texto breve accesible; la página y los
   botones funcionan siempre sin el 3D. La consola canónica v1.5 lo
   recoge como principio de movimiento/diseño para agentes y chats.
3. **Conexión del agente**: registro dinámico de clientes OAuth (RFC 7591,
   ya implementado) + autorización con consentimiento explícito. En Muse no
   hay campo para pegar URL MCP ni enlace con prompt precargado documentado:
   el agente inicia el conector alojado y la persona entra en la página
   segura de Eleos. La contraseña nunca pasa por el chat.
4. **Registro de voluntariado con activación inmediata** (decisión de
   Arlex, 2026-12-16: «No estoy de acuerdo con que un usuario tenga que
   esperar una aprobación por un coordinador, esto es voluntariado»):
   `GET/POST /account/join`, también enlazado desde el login para
   continuar el flujo OAuth. Email, clave, nombre, zona y
   organización/iglesia opcional; **sin selector de rol**: entra como
   voluntaria con ambos atributos (monitor y proveedor). Crea cuenta
   Identity + Actor `Approved` (`Volunteer`) + mandato `personal-agent`
   con los scopes de ambos atributos + su perfil de proveedor vacío,
   todo atómico: la persona conecta su agente y opera al instante, sin
   espera alguna. Cuentas anteriores de un solo atributo: la migración
   `VolunteerDoubleAttributeEleosCoordinador` las pasa a `Volunteer`,
   crea el perfil vacío si falta y une los scopes del mandato activo.
5. **Suspensión/reactivación posterior** (`GET /api/actors` actores
   recientes, `POST /api/actors/{actorId}/suspend|reactivate`, scope
   `coordination:manage` + rol Eleos_Coordinador/Administrator): confianza con
   revocación posterior. Suspender ante abuso revoca los mandatos, así
   que el token deja de llevar scopes Eleos; reactivar concede mandato
   nuevo y crea el perfil Provider si falta.
6. **Invitación personal** (ya existente): camino directo equivalente
   para personas conocidas, rol activo inmediato.

Modelo: se reutiliza `Actor.ApprovalStatus` y sus columnas
(`RequestedAt`, `DecidedAt`, `DecidedByActorId`) sin migración nueva: el
enum gana `Suspended` (columna string) y `Pending|Rejected` quedan como
valores legados del breve flujo de aprobación, reactivables. Invariante:
ningún mandato puede concederse a un actor no activo (suspendido).

Pendiente de esta superficie: página `/invitacion/<token>`, aviso por
correo al suspender/reactivar y confirmación de email del voluntario.


- **Mapa botón → endpoint (2026-12-16)**: cada funcionalidad o botón
  expuesto en la UI/UX de la consola debe estar asociado a su
  correspondiente endpoint o URL real; la consola canónica v1.5
  (`GET /unirse/consola`) lleva la tabla obligatoria construida desde
  la configuración. Sin endpoint no hay botón: se omite o se marca
  «próximamente» sin simular acción, y el estado solo cambia con la
  respuesta real del servidor. El prompt de `/unirse` lo exige en una
  frase. Los endpoints de coordinación no se exponen al voluntario.

- **Configuración centralizada en .env (2026-12-16)**: todas las rutas del
  Gateway y toda la configuración de cada entorno viven en su archivo
  `.env` (`.env.dev` / `.env.prod`), única fuente de verdad. Los
  docker-compose dependen de esos archivos por interpolación `${VAR}`
  (puertos, imágenes, redes, límites y variables de cada servicio) y los
  scripts locales leen todo de `.env.dev`. El Gateway construye sus rutas
  YARP, clúster, host de auth y rate limiting desde variables
  `GATEWAY_*`; `appsettings.json` no contiene valores de entorno (ni
  issuer/resource, ni conexiones, ni rutas). `.env.*.example` documentan
  cada variable por secciones, sin secretos reales; producción sigue
  exigiendo secretos con `:?` y sin puertos de datos.

- **Base pública anunciada (2026-12-17)**: prompt de `/unirse`,
  especificación `/unirse/consola`, mapa botón→endpoint, discovery
  OAuth y PRM anuncian solo la base pública configurada en el `.env`
  (`AUTH_ISSUER`/`AUTH_RESOURCE`): la URL fija de Dev Tunnels
  `https://54d63tg5-5090.uks1.devtunnels.ms` en desarrollo,
  `auth.eleoshope.org`/`mcp.eleoshope.org` en producción. El Api honra
  `X-Forwarded-Host` solo desde el Gateway conocido y solo si coincide
  con el host configurado; nunca se anuncia `api:5080` ni `localhost`
  cuando la base pública está puesta.


## Modelo de experiencia de usuario (2026-12-17)

Decisión de Arlex: **el MCP es para los agentes, no para los humanos**.
La interfaz obligatoria del artefacto conector es solo conexión,
autenticación, registro y login; los formularios de reporte y de oferta
de recursos son opcionales, solo si la persona los desea. El flujo
principal es conversacional: el agente pregunta por chat o por voz
todos los datos del reporte o de la oferta, los prepara y los envía al
servidor MCP; Eleos responde con la confirmación logística
(`logistics`: estado, resumen, próximos pasos y compromisos con
proveedor, cantidad reservada y tramos —quién hace qué y para cuándo,
incluida la cadena de transporte—) y el agente se lo hace saber o se lo
muestra a la persona como mejor considere, si hace falta con otro
artefacto o interfaz. Sin compromiso confirmado no se promete ayuda:
«reporte recibido, ayuda en gestión». Las páginas web de Eleos sirven
solo para registro, login y consentimiento; con sesión activa la raíz
muestra «Ya estás dentro» con identidad/rol y salida, sin botones de
unirse/entrar. Especificación canónica de consola v1.10: silencio mientras el agente
construye el artefacto —ningún texto narrando el proceso; su primer
mensaje, con la consola lista, ya es la interacción (estado humano y
pregunta reporte/recurso y formulario o asistencia por texto/voz), y
solo los errores reales se comunican, en lenguaje humano—. El
descubrimiento
OAuth/MCP, el registro de cliente, los tokens y las llamadas MCP son
internos del agente; prohibido exponerlos como botones/enlaces al
humano o mostrar JSON crudo (defecto visto en Claude el 2026-12-17:
botón «Ver descubrimiento»). La UI solo muestra estados y acciones
humanas; si el agente no puede enchufar el MCP desde su chat, lo dice
en lenguaje humano y guía a los ajustes del agente.


### Flujo inicial y sesión persistente (precisión de Arlex, 2026-12-17)

El flujo inicial se mantiene: el QR lleva a la página `/unirse` y la
persona elige el agente; el agente monta el artefacto de conexión para
conectar el MCP server y dar de alta, autenticar y loguear al usuario.
Una vez logueado, no debería loguearse otra vez nunca: sesión
persistente con refresh token rotativo de larga duración (90 días sin
uso) y cookie persistente deslizante de 30 días; la consola reutiliza
la conexión entre sesiones sin pedir login de nuevo, salvo revocación
o expiración real (cierre explícito, suspensión o refresh caducado).
Ya dentro, el agente pregunta al usuario si tiene algún reporte que
hacer o si quiere poner algún recurso a disposición de la red, y
también si desea reportar por formulario o si desea que él lo asista
por texto o voz haciendo las preguntas correspondientes.

### Notificaciones slice 1 (implementado 2026-12-17)

Eleos no puede iniciar un chat dentro del agente personal de otra
persona: la conexión MCP la abre el agente de la persona. Por eso el
aviso espera en Eleos y el agente lo recoge. Al reservar, el slice de
coordinación publica `CommitmentProposed` por el outbox (caso,
proveedor, actor proveedor, zona pública, cantidad, caducidad y
tramos; sin ubicación exacta); el Worker, idempotente con su inbox,
escribe el aviso en la bandeja por actor
(`eleos.actor_notifications`, único por evento fuente, leído/no leído,
caducidad alineada con la propuesta). Al aceptar se publica
`CommitmentAccepted` y al rechazar `CommitmentDeclined`, ambos
dirigidos al monitor que reportó el caso. La herramienta MCP
`list_my_notifications` (scope `commitments:respond`, roles
voluntario (monitor y proveedor) y Eleos_Coordinador, nunca `coordination:manage` para
voluntarios) devuelve solo los avisos propios, con `commitmentId` y
tramos para aceptar/rechazar; `mark_notifications_read` los marca
leídos tras presentarlos. La consola v1.10 ordena al agente revisar
avisos al conectar y periódicamente en sesión y presentarlos en
lenguaje humano, sin endpoints de máquina visibles y con el silencio
al construir intacto. Slice 2 (2026-12-17): correo real enchufado en
el mismo `INotificationChannel` sin tocar handlers: bandeja primero
(fuente de verdad, idempotente) y correo SMTP después a la dirección
registrada del actor, en español y lenguaje humano, sin ubicación
exacta; si el correo falla, el Worker reintenta sin perder ni duplicar
el aviso. Todo por `.env`: en develop remitente de pruebas y enlaces
al túnel; en producción remitente `@eleoshope.org` con SPF/DKIM/DMARC
y enlaces al dominio. Guía: `docs/correo-notificaciones.md`.
