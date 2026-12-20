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
        .brand{max-width:64rem;margin:0 auto;display:flex;align-items:center;gap:.7rem}
        .mark{flex:0 0 auto;width:2.6rem;height:2.6rem;border-radius:.8rem;
          background:#1f6f5c;display:flex;align-items:center;justify-content:center;
          font-size:1.4rem}
        .brand h1{font-size:1.3rem;margin:0;line-height:1.2}
        .brand p{margin:0;color:#cfe0d8;font-size:.92rem}
        .brand .who{flex:1;min-width:0}
        nav.session{flex:0 0 auto;display:flex;gap:.5rem;align-items:center}
        nav.session a,nav.session button{width:auto;min-height:44px;
          padding:.5rem .9rem;font-size:.98rem;border-radius:.7rem}
        nav.session form{margin:0}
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


        /* Didactic 3D mini-game (CSS 3D, no external dependencies):
           light geometry, transform/opacity only, pauses off-screen. */
        .game{text-align:center;overflow:hidden}
        .scene{perspective:700px;height:15rem;margin:.4rem auto 0;
          touch-action:pan-y;cursor:grab}
        .world{position:relative;width:16rem;height:11rem;margin:0 auto;
          transform-style:preserve-3d;
          transform:rotateX(var(--rx,14deg)) rotateY(var(--ry,-18deg));
          transition:transform .6s ease}
        .ground{position:absolute;left:-2rem;right:-2rem;bottom:0;height:9rem;
          background:linear-gradient(#e3efe9,#cfe4d8);border-radius:1rem;
          transform:rotateX(72deg);transform-origin:bottom}
        .house3d{position:absolute;bottom:2.2rem;width:3.4rem;height:3rem;
          background:#fff;border:1px solid #e4ded0;border-radius:.3rem;
          transform-style:preserve-3d;transition:transform .5s ease,opacity .5s}
        .house3d::before{content:"";position:absolute;left:-.3rem;right:-.3rem;
          top:-1.15rem;height:1.3rem;background:#e8836b;
          clip-path:polygon(50% 0,100% 100%,0 100%)}
        .house3d::after{content:"";position:absolute;left:1.25rem;bottom:0;
          width:.9rem;height:1.5rem;background:#1f6f5c;border-radius:.2rem .2rem 0 0}
        .house3d.b{left:.4rem}.house3d.c{right:.4rem;bottom:3rem;transform:scale(.85)}
        .house3d.c::before{background:#0f3542}
        .person3d{position:absolute;bottom:1.6rem;width:1.1rem;height:1.1rem;
          border-radius:50%;background:#f2b544;
          box-shadow:0 1.25rem 0 -.15rem #0f3542;transition:transform .5s ease}
        .person3d.a{left:5.2rem}.person3d.b{right:5rem;background:#e8836b;
          box-shadow:0 1.25rem 0 -.15rem #1f6f5c}
        .qr3d{position:absolute;left:6.6rem;bottom:5.2rem;width:2.8rem;height:2.8rem;
          background:#fff;border:3px solid #0f3542;border-radius:.4rem;
          display:flex;align-items:center;justify-content:center;font-size:1.5rem;
          transform:translateZ(2.2rem);transition:transform .5s ease,opacity .5s}
        .console3d{position:absolute;left:5.9rem;bottom:4.4rem;width:4.2rem;
          height:5.4rem;background:#0f3542;border-radius:.7rem;color:#fff;
          font-size:1.6rem;display:flex;align-items:center;justify-content:center;
          transform:translateZ(3rem) rotateY(8deg);opacity:0;
          transition:transform .5s ease,opacity .5s}
        .heart3d{position:absolute;left:7.3rem;bottom:6.4rem;font-size:2.2rem;
          color:#e8836b;transform:translateZ(3.4rem);
          animation:heartbeat 2.4s ease-in-out infinite;transition:opacity .5s}
        .game[data-step="0"] .console3d,.game[data-step="1"] .console3d{opacity:0}
        .game[data-step="2"] .console3d,.game[data-step="3"] .console3d,
        .game[data-step="4"] .console3d{opacity:1}
        .game[data-step="0"] .qr3d{transform:translateZ(3rem) scale(1.18)}
        .game[data-step="1"] .qr3d,.game[data-step="2"] .qr3d,
        .game[data-step="3"] .qr3d,.game[data-step="4"] .qr3d{opacity:.25}
        .game[data-step="4"] .heart3d{transform:translateZ(3.4rem) translateX(3.2rem) scale(1.25)}
        .game.paused *{animation-play-state:paused!important}
        .game-caption{min-height:3.2rem;font-weight:650;font-size:1.08rem;margin:.4rem 0}
        .game-caption span{display:block;font-weight:400;color:#52676f;font-size:.95rem}
        .dots{display:flex;gap:.45rem;justify-content:center;margin:.5rem 0}
        .dots i{width:.7rem;height:.7rem;border-radius:50%;background:#e4ded0}
        .dots i.on{background:#1f6f5c}
        .game-nav{display:grid;grid-template-columns:1fr 2fr;gap:.7rem}
        .celebrate{font-size:1.6rem;letter-spacing:.4rem;color:#e8836b}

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
    public sealed record SessionNav(bool SignedIn, string? AntiforgeryToken = null);

    private static string HeaderActions(SessionNav? session) => session switch
    {
        null => "",
        { SignedIn: false } =>
            "<nav class=\"session\" aria-label=\"Sesión\">" +
            "<a class=\"btn ghost\" href=\"/account/login\">Entrar</a>" +
            "<a class=\"btn\" href=\"/account/join\">Registrarme</a></nav>",
        _ =>
            "<nav class=\"session\" aria-label=\"Sesión\">" +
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
        "<header><div class=\"brand\">" +
        "<div class=\"mark\" aria-hidden=\"true\">&#10084;</div>" +
        "<div class=\"who\"><h1>Eleos Hope <span class=\"badge\">Red Valencia</span></h1>" +
        "<p>Misericordia que se mueve · Privacidad y dignidad primero</p></div>" +
        HeaderActions(session) +
        "</div></header>" +
        "<main>" + bodyHtml + "</main>" +
        "<footer>Eleos Hope — red de cuidado en Valencia. Emergencia: 112 · " +
        "Riesgo suicida: 024.</footer>" +
        "</body></html>";
}
