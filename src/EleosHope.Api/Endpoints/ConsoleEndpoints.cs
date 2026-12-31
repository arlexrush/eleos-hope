using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Coordination;
using EleosHope.Domain.Audit.Enums;
using Microsoft.AspNetCore.Antiforgery;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// The Eleos console, served by Eleos itself (Arlex, 2026-12-31:
/// «este tipo de consola por especificaciones no funciona»). One
/// single console, identical for everyone, next to /unirse; the
/// personal agent no longer builds any interface — it presents this
/// page (link, or embedded where its environment allows) and stays
/// for chat: report, offer, proactive email/Telegram notices,
/// confirm. Identity is the same account confirmed when joining /
/// authorising the agent (cookie session enriched with actor +
/// active mandate by ActorClaimsTransformation): no manual volunteer
/// login, no password, nobody acts as another account. App-minimal:
/// header with logo + authenticated user only, the report flow
/// advancing by real server states, map from the report with the
/// orientative route after departure, addresses and resources for
/// monitor/provider after acceptance, page &lt;-&gt; console
/// navigation, and silent datum-by-datum updates that never repaint
/// the page or interrupt reading. Anti-simulation: every state,
/// step, pin and button comes from real server data; buttons map to
/// real endpoints that re-check scope, role and ownership.
/// </summary>
public static class ConsoleEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static void MapConsoleEndpoints(this WebApplication app)
    {
        app.MapGet("/consola", PageAsync);
        app.MapGet("/consola/datos", DataAsync);
        app.MapPost("/consola/compromisos/{commitmentId:guid}/aceptar",
            (Guid commitmentId, HttpContext context, IAntiforgery antiforgery,
                AcceptCommitmentHandler handler, CancellationToken cancellationToken) =>
                ActionAsync(context, antiforgery,
                    () => handler.HandleAsync(new AcceptCommitmentCommand(commitmentId), cancellationToken)));
        app.MapPost("/consola/compromisos/{commitmentId:guid}/rechazar",
            (Guid commitmentId, HttpContext context, IAntiforgery antiforgery,
                DeclineInvitationHandler handler, CancellationToken cancellationToken) =>
                ActionAsync(context, antiforgery,
                    () => handler.HandleAsync(new DeclineInvitationCommand(commitmentId), cancellationToken)));
        app.MapPost("/consola/compromisos/{commitmentId:guid}/salida",
            (Guid commitmentId, HttpContext context, IAntiforgery antiforgery,
                ConfirmResourceDepartureHandler handler, CancellationToken cancellationToken) =>
                ActionAsync(context, antiforgery,
                    () => handler.HandleAsync(
                        new ConfirmResourceDepartureCommand(commitmentId, ConfirmationChannel.Console),
                        cancellationToken)));
        app.MapPost("/consola/compromisos/{commitmentId:guid}/llegada",
            (Guid commitmentId, HttpContext context, IAntiforgery antiforgery,
                ConfirmResourceArrivalHandler handler, CancellationToken cancellationToken) =>
                ActionAsync(context, antiforgery,
                    () => handler.HandleAsync(
                        new ConfirmResourceArrivalCommand(commitmentId, ConfirmationChannel.Console),
                        cancellationToken)));
    }

    private static async Task<IResult> PageAsync(
        HttpContext context, IAntiforgery antiforgery,
        IActorRepository actors, CancellationToken cancellationToken)
    {
        // Embeddable in the agent's environment where the host allows
        // framing a URL; state-changing posts still require the
        // antiforgery token only this page holds. The session cookie
        // stays SameSite=Lax, so a cross-site frame may arrive
        // anonymous: the page then says so honestly and offers the
        // top-level open, where the 30-day session lives.
        context.Response.Headers.ContentSecurityPolicy = "frame-ancestors https:";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";

        var signedIn = context.User.Identity?.IsAuthenticated == true;
        string? displayName = null, email = null, token = null;
        if (signedIn)
        {
            token = antiforgery.GetAndStoreTokens(context).RequestToken;
            var subject = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            var actor = subject is null
                ? null
                : await actors.GetBySubjectIdAsync(subject, cancellationToken);
            displayName = actor?.DisplayName ?? context.User.Identity?.Name;
            var session = PageShell.SessionNav.FromUser(context.User);
            email = session.Email;
            if (email is not null && email.EndsWith("@eleos.local", StringComparison.OrdinalIgnoreCase))
                email = null; // internal filler, never the person's email
        }
        return Results.Content(
            BuildConsolePage(signedIn, displayName, email, token),
            "text/html; charset=utf-8");
    }

    private static async Task<IResult> DataAsync(
        HttpContext context, ListMyIncidentsHandler handler,
        CancellationToken cancellationToken)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return Results.Json(
                new { error = "auth.required", message = "Sin sesión en Eleos." },
                JsonOptions, statusCode: StatusCodes.Status401Unauthorized);
        var result = await handler.HandleAsync(new ListMyIncidentsQuery(), cancellationToken);
        if (result.IsFailure)
            return Results.Json(
                new { error = result.Error.Code, message = result.Error.Message },
                JsonOptions, statusCode: StatusFor(result.Error.Code));
        return Results.Json(result.Value, JsonOptions);
    }

    private static async Task<IResult> ActionAsync<T>(
        HttpContext context, IAntiforgery antiforgery, Func<Task<EleosHope.Domain.SharedKernel.Results.Result<T>>> run)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return Results.Json(
                new { error = "auth.required", message = "Sin sesión en Eleos." },
                JsonOptions, statusCode: StatusCodes.Status401Unauthorized);
        if (!await antiforgery.IsRequestValidAsync(context))
            return Results.Json(
                new { error = "antiforgery", message = "Vuelve a intentarlo desde tu consola de Eleos." },
                JsonOptions, statusCode: StatusCodes.Status400BadRequest);
        var result = await run();
        if (result.IsFailure)
            return Results.Json(
                new { error = result.Error.Code, message = result.Error.Message },
                JsonOptions, statusCode: StatusFor(result.Error.Code));
        return Results.Json(result.Value, JsonOptions);
    }

    private static int StatusFor(string code) => code switch
    {
        var c when c.Contains("forbidden", StringComparison.OrdinalIgnoreCase)
            || c.Contains("unauthorized", StringComparison.OrdinalIgnoreCase)
            => StatusCodes.Status403Forbidden,
        var c when c.Contains("not_found", StringComparison.OrdinalIgnoreCase)
            || c.Contains("notfound", StringComparison.OrdinalIgnoreCase)
            => StatusCodes.Status404NotFound,
        _ => StatusCodes.Status400BadRequest
    };

    /// <summary>
    /// The whole console document. Pure and testable: header is logo +
    /// authenticated user only; the script updates datum by datum
    /// into keyed nodes and never repaints the page.
    /// </summary>
    public static string BuildConsolePage(
        bool signedIn, string? displayName, string? email, string? antiforgeryToken)
    {
        var who = signedIn
            ? "<strong>" + WebUtility.HtmlEncode(displayName ?? "Sesión activa") + "</strong>"
              + (string.IsNullOrWhiteSpace(email)
                  ? ""
                  : "<small>" + WebUtility.HtmlEncode(email) + "</small>")
            : "<strong>Sin sesión</strong>";
        var main = signedIn ? SignedInMain : AnonymousMain;
        return $$"""
            <!DOCTYPE html>
            <html lang="es"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="eleos-antiforgery" content="{{WebUtility.HtmlEncode(antiforgeryToken ?? "")}}">
            <title>Mi consola · Eleos Hope</title>
            <style>{{Css}}</style></head><body>
            <header><div class="brand">
              <span class="mark" aria-hidden="true">&#10084;</span>
              <span class="name">Eleos Hope</span>
              <span class="who">{{who}}</span>
            </div></header>
            <main id="contenido">{{main}}
              <p class="connect"><a href="/unirse">Conectar a mi gente</a></p>
            </main>
            <script>{{Script}}</script>
            </body></html>
            """;
    }

    private const string AnonymousMain = """
        <section class="card center">
          <video class="flow" autoplay muted loop playsinline
            src="/unirse/videos/fase-1.mp4"></video>
          <h2>Tu consola vive en Eleos</h2>
          <p>Sin sesión todavía. Únete desde tu agente: él te trae a
          Eleos, confirmas una vez y esta consola queda amarrada a ti,
          sin usuario ni contraseña.</p>
          <div class="actions">
            <a class="btn" href="/unirse">Autoriza a tu agente</a>
            <a class="btn ghost" href="/consola" target="_top">Abrir mi consola</a>
          </div>
        </section>
        """;

    private const string SignedInMain = """
        <p id="estado" class="estado" role="status">Cargando tu ayuda en curso…</p>
        <div id="flujos"></div>
        """;

    private const string Css = """
        *{box-sizing:border-box}
        html{-webkit-text-size-adjust:100%}
        body{margin:0;background:#f7f3ea;color:#17323c;
          font-family:system-ui,-apple-system,"Segoe UI",Roboto,sans-serif;
          font-size:17px;line-height:1.55}
        header{background:#0f3542;color:#fff;padding:.8rem 1rem;
          position:sticky;top:0;z-index:5}
        .brand{max-width:44rem;margin:0 auto;display:flex;align-items:center;gap:.6rem}
        .mark{width:2.2rem;height:2.2rem;border-radius:.7rem;background:#1f6f5c;
          display:flex;align-items:center;justify-content:center;font-size:1.15rem;flex:0 0 auto}
        .brand .name{font-weight:700;font-size:1.1rem}
        .brand .who{margin-left:auto;text-align:right;line-height:1.25;min-width:0}
        .brand .who strong{display:block;overflow-wrap:anywhere}
        .brand .who small{color:#cfe0d8;overflow-wrap:anywhere}
        main{max-width:44rem;margin:0 auto;padding:1rem}
        .card{background:#fff;border:1px solid #e4ded0;border-radius:1rem;
          box-shadow:0 2px 10px rgba(15,53,66,.08);padding:1.1rem;margin-bottom:1rem}
        .card.center{text-align:center}
        .card h2{margin:.2rem 0 .5rem;font-size:1.15rem}
        .flow{width:100%;border-radius:.8rem;background:#0f3542}
        .estado{color:#52676f;margin:.2rem 0 1rem}
        .actions{display:grid;gap:.7rem;margin-top:1rem}
        button,.btn{display:flex;align-items:center;justify-content:center;
          min-height:52px;padding:.8rem 1rem;border:0;border-radius:.8rem;
          background:#1f6f5c;color:#fff;font-size:1.05rem;font-weight:650;
          cursor:pointer;text-decoration:none;text-align:center;width:100%}
        button.ghost,.btn.ghost{background:#e3efe9;color:#0f3542}
        button:disabled{opacity:.55;cursor:wait}
        a{color:#1f6f5c}
        a:focus-visible,button:focus-visible{outline:3px solid #1f6f5c;outline-offset:2px}
        .zone{color:#52676f;margin:.1rem 0 .6rem}
        .map{width:100%;height:auto;background:#e3efe9;border-radius:.8rem;display:block}
        .map text{font-size:11px;fill:#0f3542;font-weight:650}
        ol.steps{list-style:none;margin:.9rem 0;padding:0;display:grid;gap:.45rem}
        ol.steps li{display:flex;gap:.6rem;align-items:center;color:#52676f}
        ol.steps .dot{flex:0 0 auto;width:1.5rem;height:1.5rem;border-radius:50%;
          border:2px solid #c9c2b2;display:flex;align-items:center;justify-content:center;
          font-size:.8rem;background:#fff}
        ol.steps li.done{color:#17323c}
        ol.steps li.done .dot{background:#1f6f5c;border-color:#1f6f5c;color:#fff}
        ol.steps li.now{color:#17323c;font-weight:700}
        ol.steps li.now .dot{border-color:#1f6f5c;color:#1f6f5c}
        .addr{margin:.35rem 0}
        .addr b{color:#0f3542}
        .res{margin:.35rem 0}
        .error{color:#8a2a1b;margin:.6rem 0 0}
        .connect{text-align:center;margin:1.2rem 0}
        @media (prefers-reduced-motion:reduce){*{animation:none!important;transition:none!important}}
        """;

    // Silent datum-by-datum updates (Arlex, 2026-12-29/31): nodes are
    // keyed by case and kept; a poll only writes text/attributes that
    // actually changed, rebuilds steps/map/buttons only when their
    // signature changes, and never repaints the page, moves scroll,
    // steals focus or blanks visible data. A failed poll keeps the
    // last real state and says so in the status line.
    private const string Script = """
        (function(){
        "use strict";
        var token=(document.querySelector('meta[name="eleos-antiforgery"]')||{}).content||"";
        var estado=document.getElementById("estado");
        var flujos=document.getElementById("flujos");
        if(!estado||!flujos)return;
        var cards=new Map();
        var RESOURCE={Food:"comida",Water:"agua",Blanket:"manta",Clothing:"ropa",
          Hygiene:"higiene",Medicine:"medicina",Transport:"transporte",
          Shelter:"refugio",Other:"recurso"};
        function el(tag,cls,text){var n=document.createElement(tag);
          if(cls)n.className=cls;if(text!=null)n.textContent=text;return n;}
        function setText(node,text){if(node&&node.textContent!==text)node.textContent=text;}
        function bestStatus(inc){
          var order=["Proposed","Accepted","DepartureConfirmed","ArrivalConfirmed"];
          var best=-1;(inc.resources||[]).forEach(function(r){
            var i=order.indexOf(r.status);if(i>best)best=i;});
          return best;}
        function stepsFor(inc){
          var provider=inc.myRole==="proveedor";
          var labels=provider
            ?["Solicitud recibida","Ayuda aceptada","Salida confirmada · en camino","Llegada confirmada"]
            :["Reporte recibido","Eleos está buscando ayuda","Proveedor propuesto",
              "Ayuda aceptada","Salida confirmada · en camino","Llegada confirmada"];
          var best=bestStatus(inc);
          var now=provider?Math.max(best,0):(best<0?1:best+2);
          return{labels:labels,now:Math.min(now,labels.length-1)};}
        function pins(inc){
          var out=[];
          (inc.resources||[]).forEach(function(r){
            if(r.originLatitude!=null&&r.originLongitude!=null)
              out.push({lat:r.originLatitude,lon:r.originLongitude,label:"Desde",kind:"origin"});});
          if(inc.deliveryPoint)
            out.push({lat:inc.deliveryPoint.latitude,lon:inc.deliveryPoint.longitude,
              label:"Hasta",kind:"dest"});
          return out;}
        function drawMap(box,inc){
          var ps=pins(inc);
          var departed=(inc.resources||[]).some(function(r){
            return r.status==="DepartureConfirmed"||r.status==="ArrivalConfirmed";});
          var sig=JSON.stringify([ps,departed,inc.publicArea]);
          if(box.dataset.sig===sig)return;
          box.dataset.sig=sig;
          while(box.firstChild)box.removeChild(box.firstChild);
          if(ps.length===0){
            box.appendChild(el("p","zone","Zona: "+inc.publicArea+
              ". El punto exacto se muestra al aceptar."));
            return;}
          var W=640,H=300,pad=46;
          var lats=ps.map(function(p){return p.lat;}),lons=ps.map(function(p){return p.lon;});
          var minLat=Math.min.apply(null,lats),maxLat=Math.max.apply(null,lats);
          var minLon=Math.min.apply(null,lons),maxLon=Math.max.apply(null,lons);
          if(maxLat-minLat<0.004){maxLat+=0.002;minLat-=0.002;}
          if(maxLon-minLon<0.004){maxLon+=0.002;minLon-=0.002;}
          function X(lon){return pad+(lon-minLon)/(maxLon-minLon)*(W-2*pad);}
          function Y(lat){return H-pad-(lat-minLat)/(maxLat-minLat)*(H-2*pad);}
          var svg=document.createElementNS("http://www.w3.org/2000/svg","svg");
          svg.setAttribute("viewBox","0 0 "+W+" "+H);
          svg.setAttribute("class","map");
          svg.setAttribute("role","img");
          svg.setAttribute("aria-label","Mapa orientativo en "+inc.publicArea);
          var origin=ps.filter(function(p){return p.kind==="origin";})[0];
          var dest=ps.filter(function(p){return p.kind==="dest";})[0];
          if(departed&&origin&&dest){
            var line=document.createElementNS(svg.namespaceURI,"line");
            line.setAttribute("x1",X(origin.lon));line.setAttribute("y1",Y(origin.lat));
            line.setAttribute("x2",X(dest.lon));line.setAttribute("y2",Y(dest.lat));
            line.setAttribute("stroke","#1f6f5c");line.setAttribute("stroke-width","4");
            line.setAttribute("stroke-dasharray","10 7");line.setAttribute("stroke-linecap","round");
            svg.appendChild(line);
            var cap=document.createElementNS(svg.namespaceURI,"text");
            cap.setAttribute("x",W/2);cap.setAttribute("y",24);
            cap.setAttribute("text-anchor","middle");
            cap.textContent="Ruta orientativa";
            svg.appendChild(cap);}
          ps.forEach(function(p){
            var c=document.createElementNS(svg.namespaceURI,"circle");
            c.setAttribute("cx",X(p.lon));c.setAttribute("cy",Y(p.lat));
            c.setAttribute("r","13");
            c.setAttribute("fill",p.kind==="dest"?"#e8836b":"#1f6f5c");
            c.setAttribute("stroke","#fff");c.setAttribute("stroke-width","3");
            svg.appendChild(c);
            var t=document.createElementNS(svg.namespaceURI,"text");
            t.setAttribute("x",X(p.lon));t.setAttribute("y",Y(p.lat)-20);
            t.setAttribute("text-anchor","middle");t.textContent=p.label;
            svg.appendChild(t);});
          var zone=document.createElementNS(svg.namespaceURI,"text");
          zone.setAttribute("x",pad);zone.setAttribute("y",H-12);
          zone.textContent=inc.publicArea;
          svg.appendChild(zone);
          box.appendChild(svg);}
        function actionsFor(inc){
          var out=[];
          (inc.resources||[]).forEach(function(r){
            if(r.isMine&&r.status==="Proposed"){
              out.push({id:r.commitmentId,verb:"aceptar",label:"Aceptar",ghost:false});
              out.push({id:r.commitmentId,verb:"rechazar",label:"No puedo",ghost:true});}
            else if(r.isMine&&r.status==="Accepted"){
              out.push({id:r.commitmentId,verb:"salida",label:"Confirmar salida",ghost:false});}
            else if(inc.myRole!=="proveedor"&&
              (r.status==="DepartureConfirmed"||r.status==="Accepted")){
              out.push({id:r.commitmentId,verb:"llegada",label:"Confirmar llegada",ghost:false});}});
          return out;}
        function drawActions(box,inc,card){
          var acts=actionsFor(inc);
          var sig=JSON.stringify(acts);
          if(box.dataset.sig===sig)return;
          box.dataset.sig=sig;
          while(box.firstChild)box.removeChild(box.firstChild);
          acts.forEach(function(a){
            var b=el("button",a.ghost?"ghost":"",a.label);
            b.type="button";
            b.addEventListener("click",function(){act(a,b,card);});
            box.appendChild(b);});}
        function act(a,button,card){
          button.disabled=true;
          setText(card.error,"");
          fetch("/consola/compromisos/"+a.id+"/"+a.verb,{
            method:"POST",
            headers:{"RequestVerificationToken":token},
            credentials:"same-origin"})
          .then(function(r){return r.json().then(function(j){return{ok:r.ok,j:j};});})
          .then(function(res){
            if(!res.ok){button.disabled=false;
              setText(card.error,(res.j&&res.j.message)||
                "Eleos no pudo hacerlo. Inténtalo otra vez.");return;}
            refresh();})
          .catch(function(){button.disabled=false;
            setText(card.error,"Eleos no responde ahora. Inténtalo otra vez.");});}
        function cardFor(inc){
          var card=cards.get(inc.caseId);
          if(card)return card;
          var root=el("section","card");
          var title=el("h2");root.appendChild(title);
          var zone=el("p","zone");root.appendChild(zone);
          var map=el("div");root.appendChild(map);
          var steps=el("ol","steps");root.appendChild(steps);
          var detail=el("div");root.appendChild(detail);
          var actions=el("div","actions");root.appendChild(actions);
          var error=el("p","error");error.setAttribute("role","alert");root.appendChild(error);
          card={root:root,title:title,zone:zone,map:map,steps:steps,
            detail:detail,actions:actions,error:error};
          cards.set(inc.caseId,card);
          flujos.appendChild(root);
          return card;}
        function updateCard(inc){
          var card=cardFor(inc);
          setText(card.title,inc.myRole==="proveedor"
            ?"Solicitud de ayuda":"Tu reporte");
          setText(card.zone,inc.publicArea);
          drawMap(card.map,inc);
          var st=stepsFor(inc);
          var sig=st.labels.join("|")+"#"+st.now;
          if(card.steps.dataset.sig!==sig){
            card.steps.dataset.sig=sig;
            while(card.steps.firstChild)card.steps.removeChild(card.steps.firstChild);
            st.labels.forEach(function(label,i){
              var li=el("li",i<st.now?"done":(i===st.now?"now":""));
              li.appendChild(el("span","dot",i<st.now?"✓":String(i+1)));
              li.appendChild(el("span","",label));
              card.steps.appendChild(li);});}
          var lines=[];
          (inc.resources||[]).forEach(function(r){
            var name=RESOURCE[r.resource]||"recurso";
            lines.push("Recurso en camino: "+r.reservedQuantity+" × "+name+
              (r.providerName?" · "+r.providerName:""));
            if(r.originName||r.originAddress)
              lines.push("Desde: "+[r.originName,r.originAddress]
                .filter(Boolean).join(", "));
            if(r.status==="Proposed"&&r.expiresAt)
              lines.push("Responde antes de las "+
                new Date(r.expiresAt).toLocaleTimeString([],{hour:"2-digit",minute:"2-digit"}));});
          if(inc.deliveryPoint)
            lines.push("Hasta: "+inc.deliveryPoint.publicArea+" · "+
              inc.deliveryPoint.latitude.toFixed(5)+", "+
              inc.deliveryPoint.longitude.toFixed(5));
          var dsig=lines.join("\n");
          if(card.detail.dataset.sig!==dsig){
            card.detail.dataset.sig=dsig;
            while(card.detail.firstChild)card.detail.removeChild(card.detail.firstChild);
            lines.forEach(function(line){
              var p=el("p",line.indexOf("Desde:")===0||line.indexOf("Hasta:")===0?"addr":"res");
              var cut=line.indexOf(":");
              if(cut>0){p.appendChild(el("b","",line.slice(0,cut+1)));
                p.appendChild(document.createTextNode(line.slice(cut+1)));}
              else p.textContent=line;
              card.detail.appendChild(p);});}
          drawActions(card.actions,inc,card);}
        function refresh(){
          fetch("/consola/datos",{credentials:"same-origin",
            headers:{"Accept":"application/json"}})
          .then(function(r){return r.json().then(function(j){return{ok:r.ok,j:j};});})
          .then(function(res){
            if(!res.ok){
              setText(estado,(res.j&&res.j.message)||
                "Eleos no responde ahora; se muestra el último estado real.");
              return;}
            var incs=(res.j.active||[]).concat(res.j.awaitingConfirmation||[]);
            var seen=new Set();
            incs.forEach(function(inc){seen.add(inc.caseId);updateCard(inc);});
            cards.forEach(function(card,id){
              if(!seen.has(id)){card.root.remove();cards.delete(id);}});
            setText(estado,incs.length===0
              ?"Sin ayuda en curso. Dile a tu agente qué reportar u ofrecer, por chat o por voz."
              :"Ayuda en curso: el flujo avanza con el estado real de Eleos.");})
          .catch(function(){
            setText(estado,"Eleos no responde ahora; se muestra el último estado real.");});}
        refresh();
        setInterval(function(){if(!document.hidden)refresh();},15000);
        })();
        """;
}
