using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Situation;
using EleosHope.Domain.Identity.Enums;
using Microsoft.AspNetCore.Antiforgery;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Situational room (Arlex, corrected 2026-12-20): the Administrator
/// user's view of the whole system — every geography where an
/// incident or a service/resource offer was generated, map pins with
/// exact case positions included. It is NOT public and NOT a
/// volunteer view: /sala and /sala/datos require a session whose
/// actor holds the Administrator role (the owner's key;
/// Eleos_Coordinador is the coordinating software itself, not a
/// user). Anonymous -> login; signed in without the role -> human
/// no-permission page (403 JSON on the data route). Zero exposure
/// holds everywhere outside this room.
/// </summary>
public static class SituationRoomEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static void MapSituationRoomEndpoints(this WebApplication app)
    {
        app.MapGet("/sala", async (
            HttpContext context, IAntiforgery antiforgery,
            IActorRepository actors, CancellationToken cancellationToken) =>
        {
            var gate = await GateAsync(context, actors, cancellationToken);
            if (gate == Gate.Anonymous)
                return Results.Redirect(
                    "/account/login?returnUrl=" + Uri.EscapeDataString("/sala"));
            var token = antiforgery.GetAndStoreTokens(context).RequestToken;
            if (gate == Gate.Forbidden)
                return Results.Content(
                    PageShell.Wrap("Sala situacional", NoPermissionBody,
                        PageShell.SessionNav.FromUser(context.User, token)),
                    "text/html; charset=utf-8", statusCode: StatusCodes.Status403Forbidden);
            return Results.Content(
                PageShell.Wrap("Sala situacional", Body,
                    PageShell.SessionNav.FromUser(context.User, token)),
                "text/html; charset=utf-8");
        });

        app.MapGet("/sala/datos", async (
            string? escala,
            HttpContext context,
            IActorRepository actors,
            SituationalRoomHandler handler,
            CancellationToken cancellationToken) =>
        {
            var gate = await GateAsync(context, actors, cancellationToken);
            if (gate == Gate.Anonymous)
                return Results.Json(
                    new { error = "auth.required", message = "Inicia sesión para ver la sala situacional." },
                    JsonOptions, statusCode: StatusCodes.Status401Unauthorized);
            if (gate == Gate.Forbidden)
                return Results.Json(
                    new { error = "auth.forbidden", message = "La sala situacional es solo para administración." },
                    JsonOptions, statusCode: StatusCodes.Status403Forbidden);
            var admin = await AdministratorAsync(context, actors, cancellationToken);
            var room = await handler.LoadForAdministratorAsync(
                admin!.Id, escala, cancellationToken);
            return Results.Json(room, JsonOptions);
        });
    }

    private enum Gate { Anonymous, Forbidden, Administrator }

    private static async Task<EleosHope.Domain.Identity.Aggregates.Actor?> AdministratorAsync(
        HttpContext context, IActorRepository actors, CancellationToken cancellationToken)
    {
        var subject = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var actor = subject is null
            ? null
            : await actors.GetBySubjectIdAsync(subject, cancellationToken);
        return actor is not null && actor.Role.Has(ActorRole.Administrator) ? actor : null;
    }

    private static async Task<Gate> GateAsync(
        HttpContext context, IActorRepository actors, CancellationToken cancellationToken)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return Gate.Anonymous;
        var subject = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var actor = subject is null
            ? null
            : await actors.GetBySubjectIdAsync(subject, cancellationToken);
        return actor is not null && actor.Role.Has(ActorRole.Administrator)
            ? Gate.Administrator
            : Gate.Forbidden;
    }

    private const string NoPermissionBody = """
        <section class="card center">
          <h2>Sala situacional</h2>
          <p>Esta sala es solo para administración: muestra todo el
          sistema, con la geografía de cada incidencia y cada oferta.
          Tu cuenta de voluntario/a no tiene ese permiso.</p>
          <p class="muted">Reportar y ofrecer se hace hablando con tu
          agente; ahí ves la ayuda de tus propias incidencias.</p>
          <div class="actions"><a class="btn" href="/">Volver a mi consola</a></div>
        </section>
        """;

    private const string Body = """
        <section class="hero">
          <h2>Sala situacional</h2>
          <p>Dashboard de administración, configurable por lenguaje
          natural a través de tu agente: todo el sistema en el mapa,
          indicadores en vivo, históricos, movilización e impacto.
          Solo tú ves esta geografía exacta.</p>
        </section>
        <section class="card dark" aria-label="Reporte administrativo">
          <h2>Reporte administrativo</h2>
          <p id="report">Cargando indicadores…</p>
        </section>
        <div id="dashboard"></div>
        <section class="card" data-card="map">
          <div id="map" role="img" aria-label="Mapa de incidencias y ofertas"
               style="position:relative;height:22rem;border-radius:.8rem;overflow:hidden;background:#e3efe9"></div>
          <p class="small muted" id="mapLegend">Cargando pines…</p>
          <div class="actions" role="group" aria-label="Filtrar pines">
            <button type="button" id="fltAll">Todo</button>
            <button type="button" id="fltCases" class="ghost">Incidencias</button>
            <button type="button" id="fltOffers" class="ghost">Ofertas</button>
          </div>
          <label for="fltUrgency">Urgencia de las incidencias</label>
          <select id="fltUrgency">
            <option value="">Todas</option>
            <option value="Critical">Crítica</option>
            <option value="High">Alta</option>
            <option value="Medium">Media</option>
            <option value="Low">Baja</option>
          </select>
          <section id="pins" aria-label="Pines"></section>
        </section>
        <section class="card" data-card="live"><h2>En vivo</h2><div id="live"></div></section>
        <section class="card" data-card="history"><h2>Histórico</h2><div id="history"></div></section>
        <section class="card" data-card="mobilization"><h2>Movilización</h2><div id="mobilization"></div></section>
        <section class="card" data-card="impact"><h2>Impacto por zona</h2><div id="impact"></div></section>
        <div class="actions" role="group" aria-label="Escala geográfica">
          <button type="button" id="btnBarrio">Por barrio</button>
          <button type="button" id="btnCiudad" class="ghost">Toda Valencia</button>
        </div>
        <p class="small muted center" id="updated" aria-live="polite">Cargando…</p>
        <section class="grid" id="zones" data-card="zones" aria-label="Zonas"></section>
        <script>
        var scale = 'barrio';
        var pinFilter = 'all';
        var room = null;
        var labels = {
          Food:'Comida', Water:'Agua', Blanket:'Mantas', Clothing:'Ropa',
          Hygiene:'Higiene', HygieneKit:'Kits de higiene', Shower:'Duchas',
          Bed:'Camas', Shelter:'Refugio', ShelterPlace:'Plazas de refugio',
          Transport:'Transporte', Accompaniment:'Acompañamiento',
          Healthcare:'Salud', CoveredSpace:'Espacio cubierto',
          Electricity:'Electricidad', Presence:'Presencia',
          VolunteerPair:'Parejas voluntarias',
          Low:'urgencia baja', Medium:'urgencia media',
          High:'urgencia alta', Critical:'urgencia crítica'
        };
        function esc(t) {
          return String(t == null ? '' : t).replace(/[&<>"']/g, function (c) {
            return {'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c];
          });
        }
        function label(kind) { return labels[kind] || kind; }
        function counts(list) {
          if (!list || !list.length) return '';
          return '<p>' + list.map(function (c) {
            return '<span class="badge">' + esc(label(c.kind)) + ': ' + c.count + '</span>';
          }).join(' ') + '</p>';
        }
        function zoneCard(z) {
          return '<article class="card"><h2>' + esc(z.zone) + '</h2>'
            + '<p><strong>' + z.activeCases + '</strong> situaciones activas</p>'
            + counts(z.casesByUrgency)
            + (z.needs.length ? '<p class="muted">Necesidades:</p>' + counts(z.needs) : '')
            + (z.resourcesAvailable.length
                ? '<p class="muted">Recursos disponibles:</p>' + counts(z.resourcesAvailable)
                : '<p class="muted">Sin recursos publicados ahora mismo.</p>')
            + '<p>Ayuda en camino: <strong>' + z.commitmentsOnTheWay + '</strong>'
            + ' · Voluntarios de servicio: <strong>' + z.volunteersOnDuty + '</strong></p>'
            + '</article>';
        }
        function visiblePins() {
          if (!room) return [];
          var urgency = document.getElementById('fltUrgency').value;
          return room.pins.filter(function (p) {
            if (pinFilter === 'case' && p.kind !== 'case') return false;
            if (pinFilter === 'offer' && p.kind !== 'offer') return false;
            if (urgency && p.kind === 'case' && p.urgency !== urgency) return false;
            return true;
          });
        }
        function pinText(p) {
          if (p.kind === 'case') {
            return 'Incidencia en ' + p.zone + ' · ' + label(p.urgency)
              + ' · ' + p.quantity + ' persona(s)'
              + (p.needs.length ? ' · necesita ' + p.needs.map(function (n) {
                  return label(n.kind) + ' x' + n.count; }).join(', ') : '');
          }
          return 'Oferta de ' + label(p.resource) + ' x' + p.quantity
            + ' · ' + (p.provider || '') + ' · ' + p.zone
            + (p.address ? ' · ' + p.address : '');
        }
        function renderPins() {
          var pins = visiblePins();
          var cases = pins.filter(function (p) { return p.kind === 'case'; }).length;
          document.getElementById('mapLegend').textContent =
            pins.length + ' pines: ' + cases + ' incidencias (coral) y '
            + (pins.length - cases) + ' ofertas (verde).';
          document.getElementById('pins').innerHTML = pins.length
            ? '<ul>' + pins.map(function (p) {
                return '<li>' + esc(pinText(p)) + '</li>'; }).join('') + '</ul>'
            : '<p class="muted">Sin pines con este filtro.</p>';
          var map = document.getElementById('map');
          map.innerHTML = '';
          if (!pins.length) return;
          // Schematic map: pins projected by latitude/longitude over
          // their bounding box (no external tiles or dependencies).
          var lats = pins.map(function (p) { return p.latitude; });
          var lons = pins.map(function (p) { return p.longitude; });
          var minLat = Math.min.apply(null, lats), maxLat = Math.max.apply(null, lats);
          var minLon = Math.min.apply(null, lons), maxLon = Math.max.apply(null, lons);
          var padLat = Math.max((maxLat - minLat) * 0.15, 0.005);
          var padLon = Math.max((maxLon - minLon) * 0.15, 0.005);
          pins.forEach(function (p) {
            var x = (p.longitude - (minLon - padLon))
              / ((maxLon + padLon) - (minLon - padLon)) * 100;
            var y = (1 - (p.latitude - (minLat - padLat))
              / ((maxLat + padLat) - (minLat - padLat))) * 100;
            var dot = document.createElement('span');
            dot.title = pinText(p);
            dot.setAttribute('aria-label', pinText(p));
            dot.style.cssText = 'position:absolute;width:1.1rem;height:1.1rem;'
              + 'border-radius:50%;border:2px solid #fff;transform:translate(-50%,-50%);'
              + 'left:' + x + '%;top:' + y + '%;background:'
              + (p.kind === 'case' ? '#e8836b' : '#1f6f5c');
            map.appendChild(dot);
          });
        }
        function renderDashboard() {
          var d = room.dashboard, live = d.live, hist = d.history, mob = d.mobilization;
          document.getElementById('report').textContent =
            live.activeCases + ' incidencias activas · '
            + live.commitmentsOnTheWay + ' ayudas en camino · '
            + live.volunteersOnDuty + ' voluntarios de servicio · '
            + mob.completed + ' compromisos completados · '
            + hist.closedTotal + ' casos resueltos en total.';
          document.getElementById('live').innerHTML =
            '<p><strong>' + live.activeCases + '</strong> activas</p>'
            + counts(live.casesByUrgency)
            + '<p class="muted">Necesidades pendientes:</p>' + counts(live.pendingNeeds)
            + '<p class="muted">Recursos disponibles:</p>' + counts(live.resourcesAvailable)
            + '<p>Ayuda en camino: <strong>' + live.commitmentsOnTheWay + '</strong>'
            + ' · Voluntarios de servicio: <strong>' + live.volunteersOnDuty + '</strong></p>';
          document.getElementById('history').innerHTML =
            '<p>Últimos ' + hist.periodDays + ' días: <strong>' + hist.reportedInPeriod
            + '</strong> reportadas, <strong>' + hist.closedInPeriod + '</strong> de ellas resueltas; '
            + hist.closedTotal + ' resueltas en total.</p>'
            + '<ul>' + hist.buckets.filter(function (b) { return b.reported > 0; })
                .map(function (b) { return '<li>' + b.period + ': ' + b.reported
                  + ' reportadas, ' + b.closed + ' resueltas</li>'; }).join('') + '</ul>'
            + '<p class="small muted">' + esc(hist.responseTimesNote) + '</p>';
          document.getElementById('mobilization').innerHTML =
            counts(mob.commitmentsByStatus)
            + '<p>Aceptados o completados: <strong>' + mob.acceptedOrCompleted + '</strong>'
            + ' · Completados: <strong>' + mob.completed + '</strong>'
            + (mob.acceptanceRate == null ? ''
                : ' · Aceptación: <strong>' + Math.round(mob.acceptanceRate * 100) + '%</strong>')
            + '</p><p class="muted">Recursos movilizados por tipo:</p>'
            + counts(mob.resourcesMobilizedByType)
            + '<p class="muted">Por zona:</p>' + counts(mob.resourcesMobilizedByZone);
          document.getElementById('impact').innerHTML = d.impactByZone.length
            ? '<ul>' + d.impactByZone.map(function (z) {
                return '<li><strong>' + esc(z.zone) + '</strong>: ' + z.casesTotal
                  + ' casos (' + z.casesActive + ' activos, ' + z.casesClosed + ' resueltos'
                  + (z.resolvedShare == null ? ''
                      : ', ' + Math.round(z.resolvedShare * 100) + '% resuelto')
                  + ') · ' + z.resourcesMobilized + ' recursos movilizados · '
                  + z.resourcesAvailable + ' disponibles · '
                  + z.volunteersOnDuty + ' voluntarios de servicio</li>';
              }).join('') + '</ul>'
            : '<p class="muted">Sin actividad por zona todavía.</p>';
          // Configurable dashboard: cards in the Administrator's
          // persisted order; unlisted cards stay hidden.
          var host = document.getElementById('dashboard');
          d.config.cards.forEach(function (name) {
            var el = document.querySelector('[data-card="' + name + '"]');
            if (el) host.appendChild(el);
          });
          document.querySelectorAll('[data-card]').forEach(function (el) {
            el.style.display = d.config.cards.indexOf(el.getAttribute('data-card')) >= 0
              ? '' : 'none';
          });
        }
        function load() {
          fetch('/sala/datos?escala=' + scale)
            .then(function (r) {
              if (!r.ok) throw new Error('sala ' + r.status);
              return r.json();
            })
            .then(function (data) {
              room = data;
              renderDashboard();
              renderPins();
              document.getElementById('zones').innerHTML =
                room.zones.length ? room.zones.map(zoneCard).join('')
                : '<section class="card center"><p>Sin actividad registrada todavía.</p></section>';
              document.getElementById('updated').textContent =
                'Actualizado ' + new Date(room.generatedAt).toLocaleTimeString('es-ES')
                + ' · indicadores en vivo, se refresca solo cada 30 segundos';
            })
            .catch(function () {
              document.getElementById('updated').textContent =
                'Sin conexión con Eleos ahora mismo; reintentando…';
            });
        }
        function setScale(next) {
          scale = next;
          document.getElementById('btnBarrio').className = next === 'barrio' ? '' : 'ghost';
          document.getElementById('btnCiudad').className = next === 'ciudad' ? '' : 'ghost';
          load();
        }
        function setFilter(next) {
          pinFilter = next;
          document.getElementById('fltAll').className = next === 'all' ? '' : 'ghost';
          document.getElementById('fltCases').className = next === 'case' ? '' : 'ghost';
          document.getElementById('fltOffers').className = next === 'offer' ? '' : 'ghost';
          renderPins();
        }
        document.getElementById('btnBarrio').onclick = function () { setScale('barrio'); };
        document.getElementById('btnCiudad').onclick = function () { setScale('ciudad'); };
        document.getElementById('fltAll').onclick = function () { setFilter('all'); };
        document.getElementById('fltCases').onclick = function () { setFilter('case'); };
        document.getElementById('fltOffers').onclick = function () { setFilter('offer'); };
        document.getElementById('fltUrgency').onchange = renderPins;
        load();
        setInterval(load, 30000);
        </script>
        """;
}
