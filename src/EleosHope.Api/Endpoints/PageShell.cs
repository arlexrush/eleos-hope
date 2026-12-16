namespace EleosHope.Api.Endpoints;

/// <summary>
/// Shared visual identity for every HTML page the Api serves to people
/// (landing, /unirse, login, applicant registration, OAuth consent).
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
        @media (min-width:44rem){
          .grid.two{grid-template-columns:1fr 1fr}
          .actions{grid-template-columns:1fr 1fr}
          main{padding:1.5rem 1rem}
        }
        """;

    /// <summary>Full HTML document with the Eleos Hope header and shell.</summary>
    public static string Wrap(string title, string bodyHtml) =>
        "<!DOCTYPE html>\n<html lang=\"es\"><head><meta charset=\"utf-8\">" +
        "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">" +
        "<title>" + System.Net.WebUtility.HtmlEncode(title) + " · Eleos Hope</title>" +
        "<style>" + Css + "</style></head><body>" +
        "<header><div class=\"brand\">" +
        "<div class=\"mark\" aria-hidden=\"true\">&#10084;</div>" +
        "<div><h1>Eleos Hope <span class=\"badge\">Red Valencia</span></h1>" +
        "<p>Misericordia que se mueve · Privacidad y dignidad primero</p></div>" +
        "</div></header>" +
        "<main>" + bodyHtml + "</main>" +
        "<footer>Eleos Hope — red de cuidado en Valencia. Emergencia: 112 · " +
        "Riesgo suicida: 024.</footer>" +
        "</body></html>";
}
