using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Identity;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// get_my_identity (Arlex, 2026-12-29): the console header must
/// always show who is authenticated, so nobody acts believing they
/// are another account. Only the caller's own session identity.
/// </summary>
public class GetMyIdentityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 15, 30, 0, TimeSpan.Zero);

    private static (GetMyIdentityHandler Handler, Actor Actor,
        FakeProviderRepository Providers, FakeUnitOfWork UnitOfWork) Build(
        ActorRole role = ActorRole.Volunteer,
        params string[] scopes)
    {
        var actor = Actor.Register(
            Guid.NewGuid().ToString(), "Arlex Guzman", role).Value;
        var actors = new FakeActorRepository();
        actors.Store[actor.Id] = actor;
        var providers = new FakeProviderRepository();
        var unitOfWork = new FakeUnitOfWork();
        var emails = new FakeAccountEmailLookup();
        emails.Store[actor.SubjectId] = "arlexrush@gmail.com";
        var current = new FakeCurrentActor(actor.Id, role,
            scopes.Length > 0 ? scopes : [Scopes.CommitmentsRespond]);
        return (new GetMyIdentityHandler(
            actors, providers, unitOfWork, emails, new FakeClock(Now), current),
            actor, providers, unitOfWork);
    }

    [Fact]
    public async Task Volunteer_GetsNameEmailAttributesAndServerTime()
    {
        var (handler, actor, providers, unitOfWork) = Build();

        var result = await handler.HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(actor.Id, result.Value.ActorId);
        Assert.Equal("Arlex Guzman", result.Value.DisplayName);
        Assert.Equal("arlexrush@gmail.com", result.Value.Email);
        Assert.Equal(["monitor", "proveedor"], result.Value.Attributes);
        Assert.True(result.Value.IsMonitor);
        Assert.True(result.Value.IsProvider);
        Assert.False(result.Value.IsAdministrator);
        Assert.False(result.Value.IsEleosCoordinador);
        Assert.Equal(Now, result.Value.ServerTimeUtc);
        // No profile seeded: identity read repairs it and exposes it,
        // so the agent never has to guess a providerId to publish.
        Assert.NotNull(result.Value.ProviderId);
        Assert.Equal("creado ahora", result.Value.ProviderProfileStatus);
        var profile = Assert.Single(providers.Store.Values);
        Assert.Equal(actor.Id, profile.ActorId);
        Assert.Equal(profile.Id, result.Value.ProviderId);
        Assert.Equal(1, unitOfWork.Saves);

        var again = await handler.HandleAsync();
        Assert.True(again.IsSuccess);
        Assert.Equal(profile.Id, again.Value.ProviderId);
        Assert.Equal("listo", again.Value.ProviderProfileStatus);
        Assert.Single(providers.Store.Values);
    }

    [Fact]
    public async Task Administrator_IsNamedAsSuch()
    {
        var (handler, _, providers, _) = Build(ActorRole.Administrator);

        var result = await handler.HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(["administrador"], result.Value.Attributes);
        Assert.True(result.Value.IsAdministrator);
        Assert.Null(result.Value.ProviderId);
        Assert.Equal("no aplica", result.Value.ProviderProfileStatus);
        Assert.Empty(providers.Store);
    }

    [Fact]
    public async Task WithoutVolunteerScope_IsForbidden()
    {
        var (handler, _, _, _) = Build(ActorRole.Volunteer, Scopes.CasesReport);

        var result = await handler.HandleAsync();

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task UnknownActor_FailsInsteadOfInventingIdentity()
    {
        var actors = new FakeActorRepository();
        var handler = new GetMyIdentityHandler(
            actors, new FakeProviderRepository(), new FakeUnitOfWork(),
            new FakeAccountEmailLookup(), new FakeClock(Now),
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.Volunteer,
                Scopes.CommitmentsRespond));

        var result = await handler.HandleAsync();

        Assert.True(result.IsFailure);
    }
}
