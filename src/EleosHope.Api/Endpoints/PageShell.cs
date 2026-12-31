using System.Security.Claims;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Shared visual identity for every HTML page the Api serves to people
/// (landing, /unirse, login, volunteer registration, OAuth consent).
/// The palette and layout come from the console Gemini built in the
/// 2026-12-16 onboarding test, adopted by Arlex as the design norm for
/// every personal agent and chat: dark petrol header, teal-green accent,
/// warm cream background, white rounded cards, numbered step guide,
/// status badges and the dignity protocol on a dark card. Mobile-first:
/// monitors work from a smartphone, so one column, full-width touch
/// targets of at least 48px and no horizontal scroll; wider screens get
/// a centred max width and two columns where it fits. Inline CSS only,
/// no external dependencies. The same norm is published for agents in
/// the canonical console specification (GET /unirse/consola).
/// </summary>
public static class PageShell
{
    /// <summary>Design palette (hex), the norm for agents and chats.</summary>
    public const string Petrol = "#0f3542";
    public const string Accent = "#1f6f5c";
    public const string Cream = "#f7f3ea";
    public const string Card = "#ffffff";
    public const string Ink = "#17323c";
    public const string Muted = "#52676f";
    public const string AccentSoft = "#e3efe9";
    public const string Border = "#e4ded0";
    /// <summary>Cheerful warm accents for hero art, icons and highlights.</summary>
    public const string Sun = "#f2b544";
    public const string Coral = "#e8836b";

    private const string Css = """
        *{box-sizing:border-box}
        html{-webkit-text-size-adjust:100%}
        body{margin:0;background:#f7f3ea;color:#17323c;
          font-family:system-ui,-apple-system,"Segoe UI",Roboto,sans-serif;
          font-size:17px;line-height:1.55}
        header{background:#0f3542;color:#fff;padding:1rem}
        .brand{max-width:64rem;margin:0 auto;display:flex;align-items:center;gap:.7rem;flex-wrap:wrap}
        .mark{flex:0 0 auto;width:2.6rem;height:2.6rem;border-radius:.8rem;
          background:#1f6f5c;display:flex;align-items:center;justify-content:center;
          font-size:1.4rem}
        .brand h1{font-size:1.3rem;margin:0;line-height:1.2}
        .brand p{margin:0;color:#cfe0d8;font-size:.92rem}
        .brand .who{flex:1;min-width:0}
        nav.session{flex:1 1 100%;display:flex;gap:.5rem;align-items:center;flex-wrap:wrap;justify-content:flex-end}
        nav.session a,nav.session button{width:auto;min-height:44px;
          padding:.5rem .9rem;font-size:.98rem;border-radius:.7rem}
        nav.session form{margin:0}
        nav.session .session-user{color:#fff;font-size:.92rem;line-height:1.25;text-align:left;max-width:16rem;overflow-wrap:anywhere;margin-right:auto}
        nav.session .session-user strong{display:block}
        nav.session .ghost{background:transparent;color:#fff;
          border:1px solid #cfe0d8}
        .badge{display:inline-block;background:#1f6f5c;color:#fff;border-radius:999px;
          padding:.1rem .6rem;font-size:.78rem;font-weight:600;vertical-align:middle}
        .badge.warn{background:#8a5a12}
        main{max-width:64rem;margin:0 auto;padding:1rem}
        .grid{display:grid;gap:1rem}
        .card{background:#fff;border:1px solid #e4ded0;border-radius:1rem;
          box-shadow:0 2px 10px rgba(15,53,66,.08);padding:1.1rem}
        .card h2{margin:.1rem 0 .6rem;font-size:1.15rem}
        .card p{margin:.5rem 0}
        .muted{color:#52676f}
        .dark{background:#0f3542;color:#eef4f1;border-color:#0f3542}
        .dark h2{color:#fff}
        .dark a{color:#9fd8c3}
        .actions{display:grid;gap:.7rem;margin:1rem 0}
        button,.btn{display:flex;align-items:center;justify-content:center;gap:.5rem;
          width:100%;min-height:52px;padding:.8rem 1rem;border:0;border-radius:.8rem;
          background:#1f6f5c;color:#fff;font-size:1.05rem;font-weight:650;
          cursor:pointer;text-decoration:none;text-align:center}
        button.secondary,.btn.secondary{background:#0f3542}
        button.ghost,.btn.ghost{background:#e3efe9;color:#0f3542}
        a{color:#1f6f5c}
        a:focus-visible,button:focus-visible,input:focus-visible,
        select:focus-visible,textarea:focus-visible{
          outline:3px solid #1f6f5c;outline-offset:2px}
        label{display:block;font-weight:600;margin:.8rem 0 .3rem}
        input,select,textarea{width:100%;min-height:48px;padding:.65rem .8rem;
          border:1px solid #c9c2b2;border-radius:.7rem;background:#fff;
          color:#17323c;font:inherit}
        textarea{min-height:0;font-size:.95rem}
        code{overflow-wrap:anywhere;background:#e3efe9;border-radius:.35rem;
          padding:.05rem .35rem;font-size:.92em}
        ol.steps{list-style:none;margin:0;padding:0;display:grid;gap:.7rem}
        ol.steps li{display:flex;gap:.7rem;align-items:flex-start}
        ol.steps .n{flex:0 0 auto;width:1.9rem;height:1.9rem;border-radius:50%;
          background:#e3efe9;color:#0f3542;font-weight:700;
          display:flex;align-items:center;justify-content:center}
        .small{font-size:.9rem}
        .notice{background:#e3efe9;border-radius:.8rem;padding:.8rem 1rem}
        .notice.warn{background:#fdf0d8}
        footer{max-width:64rem;margin:0 auto;padding:0 1rem 2rem;color:#52676f;
          font-size:.9rem}

        .hero{text-align:center;padding:1.2rem 1rem .4rem}
        .hero h2{font-size:1.7rem;line-height:1.2;margin:.4rem 0 .3rem}
        .hero p{color:#52676f;margin:.2rem 0 0}
        .hero-art{max-width:22rem;width:100%;height:auto;margin:0 auto;display:block}
        .flow{display:flex;align-items:flex-start;justify-content:center;gap:.4rem;
          margin:1rem 0 .2rem;text-align:center}
        .flow .step{flex:1;max-width:8rem;font-size:.92rem;font-weight:600}
        .flow .arrow{align-self:center;color:#e8836b;font-size:1.3rem;font-weight:700}
        .icon{width:3.2rem;height:3.2rem;margin:0 auto .35rem;border-radius:50%;
          background:#e3efe9;display:flex;align-items:center;justify-content:center}
        .icon svg{width:1.7rem;height:1.7rem;stroke:#1f6f5c;fill:none;
          stroke-width:1.8;stroke-linecap:round;stroke-linejoin:round}
        .icon.sun{background:#fdf0d8}.icon.sun svg{stroke:#b97a10}
        .icon.coral{background:#fbe7e0}.icon.coral svg{stroke:#c2502f}
        .tiles{display:grid;grid-template-columns:repeat(auto-fit,minmax(6.2rem,1fr));
          gap:.7rem;margin:1rem 0}
        .tile{background:#fff;border:1px solid #e4ded0;border-radius:1rem;
          box-shadow:0 2px 10px rgba(15,53,66,.08);padding:.9rem .5rem;
          text-align:center;font-size:.92rem}
        .tile strong{display:block;font-size:1rem;margin-bottom:.15rem}
        .tile span{color:#52676f}
        .btn-icon{font-size:1.25rem;line-height:1}
        details.tech{margin-top:1rem;color:#52676f;font-size:.9rem}
        details.tech summary{cursor:pointer;min-height:48px;display:flex;
          align-items:center;font-weight:600}
        .page-icon{text-align:center;margin:.2rem 0}
        .center{text-align:center}


        /* Five-click flow guide (Arlex, 2026-12-29): whole path
           visible, current phase highlighted, done phases marked.
           Replaces the draggable 3D scene; no drag, no 3D. */
        .game{text-align:center;overflow:hidden}
        .flow-video{margin:0 auto .4rem;max-width:34rem}
        .flow-video video{display:block;width:100%;aspect-ratio:16/9;
          border-radius:1rem;background:#0f3542;object-fit:cover}
        .flow-video figcaption{color:#52676f;font-size:.9rem;margin-top:.35rem}
        .flow-wrap{position:relative;margin:.6rem auto 0;max-width:34rem}
        .flow-path{list-style:none;margin:0;padding:0;display:grid;
          grid-template-columns:repeat(5,1fr);gap:.3rem;position:relative;z-index:1}
        .flow-track{position:absolute;left:10%;right:10%;top:1.6rem;height:.3rem;
          background:#e4ded0;border-radius:999px;overflow:hidden}
        .flow-fill{display:block;height:100%;width:0;background:#1f6f5c;
          border-radius:999px;transition:width .45s ease}
        .phase{display:flex;flex-direction:column;align-items:center;gap:.35rem;
          opacity:.45;transition:opacity .3s ease}
        .phase-icon{width:3.2rem;height:3.2rem;border-radius:50%;background:#fff;
          border:2px solid #e4ded0;display:flex;align-items:center;justify-content:center;
          transition:transform .3s ease,border-color .3s ease,background .3s ease}
        .phase-icon svg{width:1.7rem;height:1.7rem;stroke:#1f6f5c;fill:none;
          stroke-width:1.8;stroke-linecap:round;stroke-linejoin:round}
        .phase-icon.sun svg{stroke:#b97a10}
        .phase-icon.coral svg{stroke:#c2502f}
        .phase-name{font-size:.82rem;font-weight:600;line-height:1.25;color:#52676f}
        .phase.done{opacity:1}
        .phase.done .phase-icon{background:#e3efe9;border-color:#1f6f5c}
        .phase.done .phase-name{color:#0f3542}
        .phase.current{opacity:1}
        .phase.current .phase-icon{border-color:#f2b544;background:#fdf0d8;
          transform:scale(1.14);box-shadow:0 0 0 5px rgba(242,181,68,.3)}
        .phase.current .phase-name{color:#0f3542;font-weight:750}
        @media (max-width:26rem){.phase-icon{width:2.7rem;height:2.7rem}
          .phase-icon svg{width:1.4rem;height:1.4rem}
          .flow-track{top:1.35rem}.phase-name{font-size:.74rem}}
        .game-caption{min-height:3.2rem;font-weight:650;font-size:1.08rem;margin:.4rem 0}
        .game-caption span{display:block;font-weight:400;color:#52676f;font-size:.95rem}
        .dots{display:flex;gap:.45rem;justify-content:center;margin:.5rem 0}
        .dots i{width:.7rem;height:.7rem;border-radius:50%;background:#e4ded0}
        .dots i.on{background:#1f6f5c}

        @keyframes rise{from{opacity:0;transform:translateY(10px)}
          to{opacity:1;transform:none}}
        @keyframes flowGlow{0%,100%{transform:scale(1);box-shadow:0 0 0 0 rgba(242,181,68,0)}
          12%{transform:scale(1.12);box-shadow:0 0 0 8px rgba(242,181,68,.35)}
          30%{transform:scale(1);box-shadow:0 0 0 0 rgba(242,181,68,0)}}
        @keyframes breathe{0%,100%{transform:scale(1)}50%{transform:scale(1.06)}}
        @keyframes heartbeat{0%,100%{transform:scale(1)}12%{transform:scale(1.12)}
          24%{transform:scale(1)}}
        .hero,.card,.tile{animation:rise .55s ease-out both}
        .tiles .tile:nth-child(2){animation-delay:.07s}
        .tiles .tile:nth-child(3){animation-delay:.14s}
        .tiles .tile:nth-child(4){animation-delay:.21s}
        .tiles .tile:nth-child(5){animation-delay:.28s}
        .flow .step .icon{animation:flowGlow 3.6s ease-in-out infinite}
        .flow .step:nth-child(3) .icon{animation-delay:1.2s}
        .flow .step:nth-child(5) .icon{animation-delay:2.4s}
        .anim-sun{transform-origin:268px 38px;animation:breathe 4s ease-in-out infinite}
        .anim-heart{transform-origin:158px 78px;animation:heartbeat 2.4s ease-in-out infinite}
        button,.btn{transition:transform .15s ease,filter .15s ease}
        button:active,.btn:active{transform:scale(.97);filter:brightness(1.08)}
        .notice{animation:rise .35s ease-out both}

        /* /unirse rebuild (Arlex, 2026-12-31): one primary action,
           four equal agents, progressive disclosure, plain trust. */
        .skip{position:absolute;left:-999px;top:0;background:#0f3542;color:#fff;
          padding:.7rem 1rem;border-radius:0 0 .8rem 0;z-index:10}
        .skip:focus{left:0}
        .join{max-width:46rem;margin:0 auto;display:grid;gap:1.1rem}
        .join section{scroll-margin-top:1rem}
        .eyebrow{text-transform:uppercase;letter-spacing:.14em;font-size:.8rem;
          font-weight:750;color:#1f6f5c;margin:0 0 .5rem}
        .hero2{text-align:left;padding:1.4rem .2rem .2rem}
        .hero2 h2{font-size:clamp(2rem,7vw,2.9rem);line-height:1.08;
          letter-spacing:-.02em;margin:0 0 .7rem;color:#0f3542}
        .hero2 .lead{font-size:1.15rem;line-height:1.5;color:#33474f;margin:0 0 1.1rem;max-width:34rem}
        .cta-row{display:grid;gap:.6rem}
        .cta-row .btn{min-height:58px;font-size:1.12rem;border-radius:1rem}
        .trust{list-style:none;display:flex;flex-wrap:wrap;gap:.45rem;padding:0;margin:1rem 0 0}
        .console-access{display:flex;align-items:center;gap:.8rem;background:#0f3542;
          color:#eef4f1;border-radius:1rem;padding:1rem 1.1rem;text-decoration:none}
        .console-access strong{display:block;font-size:1.08rem;color:#fff}
        .console-access small{color:#cfe0d8;font-size:.92rem}
        .console-access .chev{margin-left:auto;color:#9fd8c3;font-size:1.5rem;font-weight:700}
        .trust li{background:#e3efe9;color:#0f3542;border-radius:999px;
          padding:.32rem .8rem;font-size:.9rem;font-weight:650}
        .section-head{margin:0 0 .8rem}
        .section-head h2{font-size:1.45rem;letter-spacing:-.01em;margin:0 0 .3rem;color:#0f3542}
        .section-head p{margin:0;color:#52676f}
        .agents{display:grid;gap:.7rem}
        .agent{display:flex;align-items:center;gap:.9rem;width:100%;min-height:72px;
          padding:.9rem 1rem;border:2px solid #1f6f5c;border-radius:1rem;background:#fff;
          color:#0f3542;text-align:left;cursor:pointer;text-decoration:none;
          font:inherit;transition:border-color .15s ease,background .15s ease,transform .15s ease}
        .agent:hover{background:#e3efe9}
        .agent:active{transform:scale(.99)}
        .agent .glyph{flex:0 0 auto;width:2.9rem;height:2.9rem;border-radius:50%;
          background:#e3efe9;color:#1f6f5c;display:flex;align-items:center;
          justify-content:center;font-size:1.35rem}
        .agent strong{display:block;font-size:1.12rem;line-height:1.25}
        .agent small{display:block;color:#52676f;font-size:.92rem;line-height:1.35;margin-top:.15rem}
        .agent .chev{margin-left:auto;color:#1f6f5c;font-size:1.4rem;font-weight:700}
        details.agent-help{border:1px solid #e4ded0;border-radius:1rem;background:#fff;margin:.7rem 0}
        details.agent-help summary{cursor:pointer;min-height:56px;display:flex;
          align-items:center;padding:.6rem 1rem;font-weight:700;font-size:1.05rem;color:#0f3542}
        details.agent-help .body{padding:0 1rem 1rem}
        details.agent-help ol{margin:.4rem 0;padding-left:1.4rem;display:grid;gap:.45rem}
        .invite{text-align:center}
        .invite img{width:min(280px,80vw);height:auto;background:#fff;padding:12px;
          border-radius:16px;border:1px solid #e4ded0}
        .invite .join-url{overflow-wrap:anywhere;font-weight:650}
        @media (min-width:44rem){.cta-row{grid-template-columns:auto auto;justify-content:start}
          .cta-row .btn{padding-left:1.6rem;padding-right:1.6rem}
          .agents{grid-template-columns:1fr 1fr}}
        @media (prefers-reduced-motion:reduce){
          *,*::before,*::after{animation:none!important;transition:none!important}
        }
        @media (min-width:44rem){
          .grid.two{grid-template-columns:1fr 1fr}
          .actions{grid-template-columns:1fr 1fr}
          main{padding:1.5rem 1rem}
        }
        """;

    /// <summary>
    /// Header session actions (Arlex, 2026-12-20): where Entrar /
    /// Registrarme sit for anonymous visitors, Cerrar sesión sits for
    /// signed-in people — same place in the header on every page.
    /// </summary>
    /// <summary>
    /// Who is signed in must always be visible (Arlex, 2026-12-29):
    /// name and email of the Eleos account in the header of every
    /// page with a session, and an explicit «Sin sesión» otherwise,
    /// so nobody acts thinking they are another account. Only the
    /// signed-in person's own data, never anyone else's.
    /// </summary>
    public sealed record SessionNav(
        bool SignedIn,
        string? AntiforgeryToken = null,
        string? DisplayName = null,
        string? Email = null)
    {
        public static SessionNav FromUser(ClaimsPrincipal user, string? antiforgeryToken = null)
        {
            if (user.Identity?.IsAuthenticated != true)
                return new SessionNav(false);
            var email = user.FindFirstValue(ClaimTypes.Email)
                ?? user.FindFirstValue("email")
                ?? user.FindFirstValue("preferred_username");
            var name = user.FindFirstValue(ClaimTypes.Name)
                ?? user.Identity.Name;
            // Identity.Name is usually the email itself; do not repeat it.
            if (string.Equals(name, email, StringComparison.OrdinalIgnoreCase))
                name = null;
            return new SessionNav(true, antiforgeryToken, name, email);
        }
    }

    private static string HeaderActions(SessionNav? session) => session switch
    {
        null => "",
        { SignedIn: false } =>
            "<nav class=\"session\" aria-label=\"Sesión\">" +
            "<span class=\"session-user\">Sin sesión</span>" +
            "<a class=\"btn ghost\" href=\"/account/login\">Entrar</a>" +
            "<a class=\"btn ghost\" href=\"/account/join\">Registrarme</a></nav>",
        _ =>
            "<nav class=\"session\" aria-label=\"Sesión\">" +
            "<span class=\"session-user\">" +
            (string.IsNullOrWhiteSpace(session.DisplayName) ? "" :
                "<strong>" + System.Net.WebUtility.HtmlEncode(session.DisplayName) + "</strong>") +
            (string.IsNullOrWhiteSpace(session.Email) ? "Sesión activa" :
                System.Net.WebUtility.HtmlEncode(session.Email)) +
            "</span>" +
            "<form method=\"post\" action=\"/account/logout\">" +
            "<input type=\"hidden\" name=\"__RequestVerificationToken\" value=\"" +
            System.Net.WebUtility.HtmlEncode(session.AntiforgeryToken ?? "") + "\" />" +
            "<input type=\"hidden\" name=\"returnUrl\" value=\"/account/login\" />" +
            "<button type=\"submit\" class=\"ghost\">Cambiar de cuenta</button></form>" +
            "<form method=\"post\" action=\"/account/logout\">" +
            "<input type=\"hidden\" name=\"__RequestVerificationToken\" value=\"" +
            System.Net.WebUtility.HtmlEncode(session.AntiforgeryToken ?? "") + "\" />" +
            "<button type=\"submit\" class=\"ghost\">Cerrar sesión</button></form></nav>",
    };

    /// <summary>Full HTML document with the Eleos Hope header and shell.</summary>
    public static string Wrap(string title, string bodyHtml, SessionNav? session = null) =>
        "<!DOCTYPE html>\n<html lang=\"es\"><head><meta charset=\"utf-8\">" +
        "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">" +
        "<title>" + System.Net.WebUtility.HtmlEncode(title) + " · Eleos Hope</title>" +
        "<style>" + Css + "</style></head><body>" +
        "<a class=\"skip\" href=\"#contenido\">Saltar al contenido</a>" +
        "<header><div class=\"brand\">" +
        "<div class=\"mark\" aria-hidden=\"true\">&#10084;</div>" +
        "<div class=\"who\"><h1>Eleos Hope <span class=\"badge\">Red Valencia</span></h1>" +
        "<p>Misericordia que se mueve · Privacidad y dignidad primero</p></div>" +
        "<nav aria-label=\"Navegación\"><a class=\"btn ghost\" " +
        "href=\"/unirse#agentes\">Mi consola</a></nav>" +
        HeaderActions(session) +
        "</div></header>" +
        "<main id=\"contenido\">" + bodyHtml + "</main>" +
        "<footer>Eleos Hope — red de cuidado en Valencia. Emergencia: 112 · " +
        "Riesgo suicida: 024.</footer>" +
        "</body></html>";
}
