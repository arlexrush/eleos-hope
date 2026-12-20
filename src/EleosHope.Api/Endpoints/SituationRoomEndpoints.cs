using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using System.Text.Json.Serialization;
using EleosHope.Application.Features.Situation;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Public situational room (Arlex, 2026-12-20): open in aggregate to
/// raise awareness and call to action, exposing nobody. No
/// authentication by design — the aggregate carries counts per zone
/// only, case numbers are suppressed in zones with fewer than 3
/// active cases, and exact positions/names/ids never leave the
/// server (enforced by the response shape). The Gateway already
/// routes /sala here.
/// </summary>
public static class SituationRoomEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static void MapSituationRoomEndpoints(this WebApplication app)
    {
        app.MapGet("/sala", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var signedIn = context.User.Identity?.IsAuthenticated == true;
            return Results.Content(
                PageShell.Wrap("Sala situacional", Body, new PageShell.SessionNav(
                    signedIn,
                    signedIn ? antiforgery.GetAndStoreTokens(context).RequestToken : null)),
                "text/html; charset=utf-8");
        });

        app.MapGet("/sala/datos", async (
            string? escala,
            SituationalRoomHandler handler,
            CancellationToken cancellationToken) =>
        {
            var scale = string.Equals(escala, "ciudad", StringComparison.OrdinalIgnoreCase)
                ? SituationScale.City
                : SituationScale.Neighborhood;
            var room = await handler.LoadAsync(scale, cancellationToken);
            return Results.Json(room, JsonOptions);
        });
    }

    private const string Body = """
        <section class="hero">
          <h2>Sala situacional</h2>
          <p>Así está el cuidado en Valencia ahora mismo, en agregado.
          Sin nombres, sin fotos, sin posiciones exactas: solo dónde
          hace falta ayuda y dónde ya se mueve.</p>
        </section>
        <div class="actions" role="group" aria-label="Escala geográfica">
          <button type="button" id="btnBarrio">Por barrio</button>
          <button type="button" id="btnCiudad" class="ghost">Toda Valencia</button>
        </div>
        <p class="small muted center" id="updated" aria-live="polite">Cargando…</p>
        <section class="grid" id="zones" aria-label="Zonas"></section>
        <section class="card dark center">
          <h2>¿Te sumas a cuidar?</h2>
          <p>Cada persona puede reportar y ofrecer: tiempo, comida,
          transporte, compañía. Sin límites.</p>
          <p><a class="btn" href="/unirse">Unirme a Eleos Hope</a></p>
        </section>
        <script>
        var scale = 'barrio';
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
        function label(kind) { return labels[kind] || kind; }
        function counts(list) {
          if (!list || !list.length) return '';
          return '<p>' + list.map(function (c) {
            return '<span class="badge">' + label(c.kind) + ': ' + c.count + '</span>';
          }).join(' ') + '</p>';
        }
        function zoneCard(z) {
          var cases = z.casesSuppressed
            ? '<p><strong>Hay situaciones activas</strong> (pocas: no mostramos el número para no exponer a nadie).</p>'
            : '<p><strong>' + z.activeCases + '</strong> situaciones activas</p>'
              + counts(z.casesByUrgency)
              + (z.needs.length ? '<p class="muted">Necesidades:</p>' + counts(z.needs) : '');
          var resources = z.resourcesAvailable.length
            ? '<p class="muted">Recursos disponibles:</p>' + counts(z.resourcesAvailable)
            : '<p class="muted">Sin recursos publicados ahora mismo.</p>';
          return '<article class="card"><h2>' + z.zone + '</h2>' + cases + resources
            + '<p>Ayuda en camino: <strong>' + z.commitmentsOnTheWay + '</strong>'
            + ' · Voluntarios de servicio: <strong>' + z.volunteersOnDuty + '</strong></p>'
            + '</article>';
        }
        function load() {
          fetch('/sala/datos?escala=' + scale)
            .then(function (r) { return r.json(); })
            .then(function (room) {
              document.getElementById('zones').innerHTML =
                room.zones.length ? room.zones.map(zoneCard).join('')
                : '<section class="card center"><p>Sin actividad registrada todavía. Sé la primera persona en cuidar tu barrio.</p></section>';
              document.getElementById('updated').textContent =
                'Actualizado ' + new Date(room.generatedAt).toLocaleTimeString('es-ES')
                + ' · se refresca solo cada minuto';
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
        document.getElementById('btnBarrio').onclick = function () { setScale('barrio'); };
        document.getElementById('btnCiudad').onclick = function () { setScale('ciudad'); };
        load();
        setInterval(load, 60000);
        </script>
        """;
}
