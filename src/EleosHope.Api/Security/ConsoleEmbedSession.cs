using System.Security.Claims;
using System.Text.Json;
using EleosHope.Application.Abstractions;
using EleosHope.Domain.Identity.Enums;
using Microsoft.AspNetCore.DataProtection;

namespace EleosHope.Api.Security;

/// <summary>
/// Embed session for the Eleos-served console (Arlex, 2026-12-31).
/// Inside the agent's environment the console runs in a cross-site
/// frame, where the normal SameSite=Lax session cookie is not sent.
/// The agent therefore presents <c>/consola?pase=…</c> with a
/// one-time pass tied to the owner's mandate; the console redeems it
/// once and sets this embed cookie instead: SameSite=None +
/// Partitioned (CHIPS), HttpOnly, short-lived, scoped to /consola.
/// The ticket is data-protected and carries only subject, actor and
/// mandate ids; every request re-checks that the mandate is still
/// active, so revoking the mandate (or suspending the owner) kills
/// the embed session immediately. Scopes are exactly the mandate's —
/// never more than the agent itself holds. When a platform cannot
/// embed at all, the top-level «Mi consola» link remains the way in.
/// </summary>
public static class ConsoleEmbedSession
{
    public const string CookieName = "eleoshope.embed";
    public const string Claim = "eleos:embed";
    public const string Scheme = "EleosEmbed";
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);

    private sealed record Ticket(
        string Subject, Guid ActorId, Guid MandateId, DateTimeOffset ExpiresAt);

    private static IDataProtector Protector(IDataProtectionProvider provider) =>
        provider.CreateProtector("EleosHope.ConsoleEmbed.v1");

    /// <summary>Sets the embed session cookie after a pass redemption.</summary>
    public static void Issue(
        HttpContext context, IDataProtectionProvider provider,
        string subject, Guid actorId, Guid mandateId, DateTimeOffset now)
    {
        var ticket = new Ticket(subject, actorId, mandateId, now + Lifetime);
        var value = Protector(provider).Protect(JsonSerializer.Serialize(ticket));
        context.Response.Cookies.Append(CookieName, value, new CookieOptions
        {
            HttpOnly = true,
            // Cross-site frame: None + Partitioned is the only way the
            // cookie travels; Secure is mandatory with None (the dev
            // tunnel and production are both https).
            SameSite = SameSiteMode.None,
            Secure = true,
            Path = "/consola",
            MaxAge = Lifetime,
            Extensions = { "Partitioned" }
        });
    }

    public static bool IsEmbedAuthenticated(ClaimsPrincipal user) =>
        user.FindFirstValue(Claim) == "1";

    /// <summary>
    /// Middleware, console paths only: when the normal session cookie
    /// did not authenticate (cross-site frame) and an embed cookie is
    /// present, validate it against the still-active mandate and
    /// populate the user. Anything invalid leaves the request
    /// anonymous — the console then says so honestly and offers the
    /// top-level open.
    /// </summary>
    public static IApplicationBuilder UseConsoleEmbedSession(
        this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (context.User.Identity?.IsAuthenticated != true
            && context.Request.Path.StartsWithSegments("/consola")
            && context.Request.Cookies.TryGetValue(CookieName, out var value)
            && !string.IsNullOrEmpty(value))
        {
            var principal = await TryAuthenticateAsync(context, value);
            if (principal is not null)
                context.User = principal;
        }
        await next(context);
    });

    private static async Task<ClaimsPrincipal?> TryAuthenticateAsync(
        HttpContext context, string value)
    {
        Ticket? ticket;
        try
        {
            var provider = context.RequestServices
                .GetRequiredService<IDataProtectionProvider>();
            ticket = JsonSerializer.Deserialize<Ticket>(
                Protector(provider).Unprotect(value));
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException
            or JsonException or FormatException)
        {
            return null;
        }
        if (ticket is null || ticket.ExpiresAt <= DateTimeOffset.UtcNow)
            return null;

        var actors = context.RequestServices
            .GetRequiredService<IActorRepository>();
        var actor = await actors.GetByIdAsync(
            ticket.ActorId, context.RequestAborted);
        var mandate = actor?.Mandates.FirstOrDefault(
            m => m.Id == ticket.MandateId && m.IsActive);
        if (actor is null || mandate is null
            || !string.Equals(actor.SubjectId, ticket.Subject,
                StringComparison.Ordinal))
            return null;

        var identity = new ClaimsIdentity(Scheme);
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, actor.SubjectId));
        identity.AddClaim(new Claim(EleosClaims.ActorId, actor.Id.ToString()));
        identity.AddClaim(new Claim(
            EleosClaims.Role, actor.Role.Normalize().ToPersistedName()));
        foreach (var scope in mandate.Scopes.Distinct(StringComparer.Ordinal))
            identity.AddClaim(new Claim(EleosClaims.Scope, scope));
        identity.AddClaim(new Claim(Claim, "1"));
        return new ClaimsPrincipal(identity);
    }
}
