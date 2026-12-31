using System.Security.Claims;
using EleosHope.Application.Abstractions;
using EleosHope.Domain.Identity.Enums;
using Microsoft.AspNetCore.Authentication;

namespace EleosHope.Api.Security;

/// <summary>
/// Web-session identity for the Eleos-served console (Arlex,
/// 2026-12-31: «este tipo de consola por especificaciones no
/// funciona» — Eleos serves one console itself, next to /unirse).
/// The browser session is the same account the person confirmed when
/// joining/authorising their agent: the cookie principal only carries
/// the Identity subject, so this transformation enriches it with the
/// actor id, role and the scopes of the actor's currently active
/// mandate — exactly what the OAuth token carries for the agent.
/// No manual volunteer login and no password are introduced: without
/// the join/authorise confirmation there is no cookie, and a
/// suspended actor (mandates revoked) gets no scopes, so every
/// handler fails closed. Token principals already carry actor_id
/// and are left untouched.
/// </summary>
public sealed class ActorClaimsTransformation(IActorRepository actors)
    : IClaimsTransformation
{
    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true
            || principal.FindFirstValue(EleosClaims.ActorId) is not null)
            return principal;

        var subject = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (subject is null)
            return principal;

        var actor = await actors.GetBySubjectIdAsync(subject, CancellationToken.None);
        if (actor is null)
            return principal;

        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(EleosClaims.ActorId, actor.Id.ToString()));
        identity.AddClaim(new Claim(EleosClaims.Role, actor.Role.ToPersistedName()));
        foreach (var scope in actor.Mandates
                     .Where(m => m.IsActive)
                     .SelectMany(m => m.Scopes)
                     .Distinct(StringComparer.Ordinal))
            identity.AddClaim(new Claim(EleosClaims.Scope, scope));
        principal.AddIdentity(identity);
        return principal;
    }
}
