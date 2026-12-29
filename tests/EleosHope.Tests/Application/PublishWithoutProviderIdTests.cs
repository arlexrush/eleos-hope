using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Providers;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Real failure (2026-12-29): Arlex's son joined via Claude and tried to
/// publish 5 food rations; publish_capacity demanded a providerId that
/// no tool exposed, trying his father's id answered "provider not
/// found", and the agent rightly refused to invent one. The profile is
/// now derived from the authenticated actor and repaired when missing.
/// </summary>
public class PublishWithoutProviderIdTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 22, 34, 0, TimeSpan.Zero);

    private static (Actor Actor, FakeActorRepository Actors, FakeProviderRepository Providers)
        VolunteerWithoutProfile()
    {
        var actor = Actor.RegisterVolunteer(
            Guid.NewGuid().ToString(), "Hijo de Arlex", null, "San Marcelino", Now).Value;
        var actors = new FakeActorRepository();
        actors.Store[actor.Id] = actor;
        return (actor, actors, new FakeProviderRepository());
    }

    private static PublishCapacityHandler CapacityHandler(
        FakeProviderRepository providers, FakeActorRepository actors, ICurrentActor current) =>
        new(providers, actors, new FakeUnitOfWork(), new FakeEventPublisher(),
            new FakeClock(Now), current);

    [Fact]
    public async Task PublishCapacity_NoProviderIdNoProfile_RepairsAndPublishesOwn()
    {
        var (actor, actors, providers) = VolunteerWithoutProfile();
        var handler = CapacityHandler(providers, actors,
            new FakeCurrentActor(actor.Id, ActorRole.Volunteer, Scopes.CapacityPublish));

        var result = await handler.HandleAsync(new PublishCapacityCommand(
            null, null, ResourceType.Food, 5,
            Now, new DateTimeOffset(2026, 12, 30, 23, 59, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 30, 23, 59, 0, TimeSpan.Zero),
            Address: "San Marcelino, Valencia", Latitude: 39.458, Longitude: -0.401,
            RadiusKm: 10));

        Assert.True(result.IsSuccess);
        var profile = Assert.Single(providers.Store.Values);
        Assert.Equal(actor.Id, profile.ActorId);
        Assert.Equal(profile.Id, result.Value.ProviderId);
        var offer = Assert.Single(profile.CapacityOffers);
        Assert.Equal(offer.Id, result.Value.OfferId);
        Assert.Equal(5, result.Value.Available);
    }

    [Fact]
    public async Task PublishCapacity_ForeignProviderId_IsIgnoredNeverPublishesAsOther()
    {
        var (actor, actors, providers) = VolunteerWithoutProfile();
        var own = Provider.Register(actor.Id, ProviderKind.Person, actor.DisplayName).Value;
        var other = Provider.Register(Guid.NewGuid(), ProviderKind.Person, "Otra persona").Value;
        providers.Store[own.Id] = own;
        providers.Store[other.Id] = other;
        var handler = CapacityHandler(providers, actors,
            new FakeCurrentActor(actor.Id, ActorRole.Volunteer, Scopes.CapacityPublish));

        // The exact mistake from the real failure: father's provider id.
        var result = await handler.HandleAsync(new PublishCapacityCommand(
            other.Id, null, ResourceType.Food, 5,
            Now, Now.AddDays(1), Now.AddDays(1),
            Address: "San Marcelino, Valencia", Latitude: 39.458, Longitude: -0.401));

        Assert.True(result.IsSuccess);
        Assert.Equal(own.Id, result.Value.ProviderId);
        Assert.Single(own.CapacityOffers);
        Assert.Empty(other.CapacityOffers);
    }

    [Fact]
    public async Task PublishTransport_NoProviderIdNoProfile_RepairsAndPublishesOwn()
    {
        var (actor, actors, providers) = VolunteerWithoutProfile();
        var handler = new PublishTransportHandler(
            providers, actors, new FakeUnitOfWork(),
            new FakeCurrentActor(actor.Id, ActorRole.Volunteer, Scopes.CapacityPublish));

        var result = await handler.HandleAsync(new PublishTransportCommand(
            null, TransportMode.Car, 4, 50, false, 39.458, -0.401, 10,
            Now, Now.AddDays(1)));

        Assert.True(result.IsSuccess);
        var profile = Assert.Single(providers.Store.Values);
        Assert.Equal(actor.Id, profile.ActorId);
        Assert.Equal(profile.Id, result.Value.ProviderId);
        Assert.Single(profile.TransportOffers);
    }

    [Fact]
    public async Task PublishCapacity_CoordinatorMayNameProvider_UnknownNameFails()
    {
        var (_, actors, providers) = VolunteerWithoutProfile();
        var named = Provider.Register(Guid.NewGuid(), ProviderKind.Church, "Iglesia").Value;
        providers.Store[named.Id] = named;
        var handler = CapacityHandler(providers, actors,
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador,
                Scopes.CapacityPublish, Scopes.CoordinationManage));

        var ok = await handler.HandleAsync(new PublishCapacityCommand(
            named.Id, null, ResourceType.Food, 5,
            Now, Now.AddDays(1), Now.AddDays(1),
            Address: "San Marcelino, Valencia", Latitude: 39.458, Longitude: -0.401));
        Assert.True(ok.IsSuccess);
        Assert.Equal(named.Id, ok.Value.ProviderId);

        var missing = await handler.HandleAsync(new PublishCapacityCommand(
            Guid.NewGuid(), null, ResourceType.Food, 5,
            Now, Now.AddDays(1), Now.AddDays(1),
            Address: "San Marcelino, Valencia", Latitude: 39.458, Longitude: -0.401));
        Assert.True(missing.IsFailure);
        Assert.Equal("app.not_found", missing.Error.Code);
    }

    [Fact]
    public async Task PublishCapacity_UnknownActorNoProfile_FailsInsteadOfInventing()
    {
        var handler = CapacityHandler(
            new FakeProviderRepository(), new FakeActorRepository(),
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.Volunteer, Scopes.CapacityPublish));

        var result = await handler.HandleAsync(new PublishCapacityCommand(
            null, null, ResourceType.Food, 5,
            Now, Now.AddDays(1), Now.AddDays(1),
            Address: "San Marcelino, Valencia", Latitude: 39.458, Longitude: -0.401));

        Assert.True(result.IsFailure);
        Assert.Equal("app.not_found", result.Error.Code);
    }
}
