using System.Security.Claims;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Design palette and session identity for the pages Eleos
/// serves. The palette comes from the console Gemini built in
/// the 2026-12-16 onboarding test, adopted by Arlex as the
/// design norm: dark petrol header, teal-green accent, warm
/// cream background. Every human page is Blazor since v4.18
/// (landing, /unirse, status, join confirmation, legacy login,
/// OAuth consent and notices, situational room, console), so
/// the hand-written HTML shell that used to live here is gone;
/// what remains is the palette constants and SessionNav, the
/// confirmed session facts each host paints. The same norm is
/// published for agents in the canonical console specification
/// (GET /unirse/consola).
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
}
