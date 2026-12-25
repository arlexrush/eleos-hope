using System.Security.Claims;
using EleosHope.Api.Security;
using EleosHope.Domain.Identity.Enums;
using Xunit;

namespace EleosHope.Tests.Api;

public sealed class ClaimsCurrentActorTests
{
    [Fact]
    public void Maps_actor_role_and_space_separated_scopes()
    {
        var actorId = Guid.NewGuid();
        var user = Principal(
            new Claim(EleosClaims.ActorId, actorId.ToString()),
            new Claim(EleosClaims.Role, "Coordinator"),
            new Claim(EleosClaims.Scope, "cases:report coordination:manage"));

        var (id, role, scopes) = CurrentActorFactory.FromClaims(user);

        Assert.Equal(actorId, id);
        Assert.Equal(ActorRole.EleosCoordinador, role);
        Assert.Equal(["cases:report", "coordination:manage"], scopes);
    }

    [Fact]
    public void Maps_repeated_scope_claims_without_duplicates()
    {
        var user = Principal(
            new Claim(EleosClaims.ActorId, Guid.NewGuid().ToString()),
            new Claim(EleosClaims.Scope, "cases:report"),
            new Claim(EleosClaims.Scope, "cases:report cases:read-own"));

        var (_, _, scopes) = CurrentActorFactory.FromClaims(user);

        Assert.Equal(["cases:report", "cases:read-own"], scopes);
    }

    [Fact]
    public void Unauthenticated_or_missing_claims_fail_closed()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());
        var (id, _, scopes) = CurrentActorFactory.FromClaims(anonymous);
        Assert.Equal(Guid.Empty, id);
        Assert.Empty(scopes);

        var (nullId, _, nullScopes) = CurrentActorFactory.FromClaims(null);
        Assert.Equal(Guid.Empty, nullId);
        Assert.Empty(nullScopes);
    }

    private static ClaimsPrincipal Principal(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, authenticationType: "test"));
}
