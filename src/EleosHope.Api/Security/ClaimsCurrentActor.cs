using System.Security.Claims;
using EleosHope.Application.Abstractions;
using EleosHope.Domain.Identity.Enums;

namespace EleosHope.Api.Security;

/// <summary>Claim names Eleos puts in access tokens.</summary>
public static class EleosClaims
{
    public const string ActorId = "actor_id";
    public const string Role = "role";
    public const string Scope = "scope";
}

/// <summary>
/// Pure claims -> actor mapping, kept separate from HttpContext so it is
/// unit-testable. Unknown/missing claims yield an empty actor, which every
/// handler rejects: fail closed.
/// </summary>
public static class CurrentActorFactory
{
    public static (Guid ActorId, ActorRole Role, IReadOnlyCollection<string> Scopes) FromClaims(
        ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true)
            return (Guid.Empty, ActorRole.None, []);

        var actorId = Guid.TryParse(user.FindFirstValue(EleosClaims.ActorId), out var parsed)
            ? parsed
            : Guid.Empty;
        // Legacy tokens may still say Monitor or Provider alone; both
        // normalise to the double volunteer attribute. Unknown/missing
        // role fails closed as None.
        var role = ActorRoleExtensions.TryParse(
            user.FindFirstValue(EleosClaims.Role), out var parsedRole)
            ? parsedRole.Normalize()
            : ActorRole.None;
        // The scope claim may arrive as one space-separated value or repeated.
        var scopes = user.FindAll(EleosClaims.Scope)
            .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return (actorId, role, scopes);
    }
}

/// <summary>ICurrentActor resolved from the validated access token.</summary>
public sealed class ClaimsCurrentActor(IHttpContextAccessor httpContextAccessor) : ICurrentActor
{
    private readonly (Guid ActorId, ActorRole Role, IReadOnlyCollection<string> Scopes) _actor =
        CurrentActorFactory.FromClaims(httpContextAccessor.HttpContext?.User);

    public Guid ActorId => _actor.ActorId;
    public ActorRole Role => _actor.Role;
    public IReadOnlyCollection<string> Scopes => _actor.Scopes;
}
