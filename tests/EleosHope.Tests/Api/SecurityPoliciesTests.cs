using EleosHope.Api.Security;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Providers;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Tests.Application;
using Xunit;

namespace EleosHope.Tests.Api;

/// <summary>Regression tests for the PR #11 review findings (pure validations).</summary>
public sealed class SecurityPoliciesTests
{
    [Theory]
    [InlineData("/connect/authorize?client_id=x")]
    [InlineData("/")]
    [InlineData("/account/login")]
    public void ReturnUrl_AcceptsSameSitePaths(string url) =>
        Assert.Equal(url, ReturnUrlPolicy.Sanitize(url));

    [Theory]
    [InlineData("//evil.com")]
    [InlineData("//evil.com/path")]
    [InlineData("/\\evil.com")]
    [InlineData("https://evil.com")]
    [InlineData("http://evil.com/%2e%2e")]
    [InlineData("javascript:alert(1)")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("/path with spaces")]
    public void ReturnUrl_RejectsExternalAndProtocolRelative(string? url) =>
        Assert.Equal("/", ReturnUrlPolicy.Sanitize(url));

    [Theory]
    [InlineData("Provider", true)]
    [InlineData("coordinator", true)]
    [InlineData("999", false)]
    [InlineData("1", false)]
    [InlineData("Provider, Eleos_Coordinador", false)]
    [InlineData("Volunteer", true)]
    [InlineData("EleosCoordinador", true)]
    [InlineData("SuperAdmin", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ActorRole_ParsesDefinedNamesOnly(string? value, bool expected)
    {
        Assert.Equal(expected, EnumParsing.TryParseDefined<ActorRole>(value, out var role));
        if (expected)
            Assert.True(Enum.IsDefined(role));
    }

    [Fact]
    public void Actor_RejectsUndefinedRole()
    {
        var result = Actor.Register("subject-x", "Alguien", (ActorRole)999);
        Assert.True(result.IsFailure);
        Assert.Equal("actor.role", result.Error.Code);
    }

    [Fact]
    public void ScopePolicy_DropsScopesRemovedFromMandate()
    {
        // Token originally granted coordination:manage; mandate no longer has it.
        var granted = ScopePolicy.IntersectWithMandate(
            ["openid", "offline_access", Scopes.CasesReport, Scopes.CoordinationManage],
            [Scopes.CasesReport, Scopes.CasesReadOwn]);
        Assert.Equal(["openid", "offline_access", Scopes.CasesReport], granted);
    }

    [Fact]
    public void ScopePolicy_VolunteerGetsRoleScopesImmediately()
    {
        // Registration activates at once: mandate scopes reach the token.
        var actor = Actor.RegisterVolunteer(
            "subject-volunteer", "Voluntaria", null, null,
            DateTimeOffset.UtcNow).Value;
        actor.GrantMandate("personal-agent", RoleScopes.For(actor.Role),
            DateTimeOffset.UtcNow);
        var granted = ScopePolicy.IntersectWithMandate(
            ["openid", "offline_access", Scopes.CasesReport, Scopes.SituationReadAggregate],
            actor.Mandates.Where(m => m.IsActive).SelectMany(m => m.Scopes));
        Assert.Contains(Scopes.CasesReport, granted);
        Assert.Contains(Scopes.SituationReadAggregate, granted);
    }

    [Fact]
    public void ScopePolicy_SuspendedActorGetsNoEleosScopes()
    {
        // Suspension revokes mandates, so the intersection is empty of
        // Eleos scopes and authorize fails with invalid_scope.
        var now = DateTimeOffset.UtcNow;
        var actor = Actor.RegisterVolunteer(
            "subject-suspended", "Voluntario", null, null, now).Value;
        actor.GrantMandate("personal-agent", RoleScopes.For(actor.Role), now);
        actor.Suspend(Guid.NewGuid(), now.AddHours(1));
        var granted = ScopePolicy.IntersectWithMandate(
            ["openid", "offline_access", Scopes.CasesReport, Scopes.SituationReadAggregate],
            actor.Mandates.Where(m => m.IsActive).SelectMany(m => m.Scopes));
        Assert.Equal(["openid", "offline_access"], granted);
        Assert.DoesNotContain(granted, s => RoleScopes.All.Contains(s));
    }

    [Fact]
    public void ScopePolicy_KeepsMandateScopesAndDeduplicates()
    {
        var granted = ScopePolicy.IntersectWithMandate(
            [Scopes.CapacityPublish, Scopes.CapacityPublish, "profile"],
            [Scopes.CapacityPublish]);
        Assert.Equal([Scopes.CapacityPublish, "profile"], granted);
    }

    [Fact]
    public async Task PublishCapacity_RejectsUndefinedResourceType()
    {
        var actorId = Guid.NewGuid();
        var handler = new PublishCapacityHandler(
            new FakeProviderRepository(), new FakeActorRepository(), new FakeUnitOfWork(),
            new FakeEventPublisher(), new FakeClock(DateTimeOffset.UtcNow),
            new FakeCurrentActor(actorId, ActorRole.Provider, Scopes.CapacityPublish));
        var now = DateTimeOffset.UtcNow;
        var result = await handler.HandleAsync(new PublishCapacityCommand(
            Guid.NewGuid(), null, (ResourceType)999, 5,
            now, now.AddHours(2), now.AddHours(3)));
        Assert.True(result.IsFailure);
        Assert.Equal("app.validation", result.Error.Code);
    }

    [Fact]
    public async Task FindResources_RejectsUndefinedResourceType()
    {
        var handler = new FindResourcesHandler(
            new FakeProviderRepository(), new FakeActorRepository(), new FakeClock(DateTimeOffset.UtcNow),
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador, Scopes.CoordinationManage));
        var result = await handler.HandleAsync(
            new FindResourcesQuery((ResourceType)(-1), 39.47, -0.37));
        Assert.True(result.IsFailure);
        Assert.Equal("app.validation", result.Error.Code);
    }
}
