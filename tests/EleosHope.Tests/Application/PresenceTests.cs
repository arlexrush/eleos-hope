using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Presence;
using EleosHope.Application.Features.Providers;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// On-duty geolocation: explicit consent, expiry, withdrawal, and exact
/// positions readable only by Eleos_Coordinador.
/// </summary>
public sealed class PresenceTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static Actor Volunteer()
    {
        var actor = Actor.RegisterVolunteer("subject-1", "Voluntaria", null, "Benimàmet", Now).Value;
        return actor;
    }

    [Fact]
    public void ShareDutyLocation_ExpiresAndStopClears()
    {
        var actor = Volunteer();
        var point = GeoPoint.Create(39.47, -0.39).Value;

        Assert.True(actor.ShareDutyLocation(point, Now, TimeSpan.FromHours(2)).IsSuccess);
        Assert.True(actor.IsOnDutyAt(Now.AddHours(1)));
        Assert.False(actor.IsOnDutyAt(Now.AddHours(3)));
        Assert.Equal(Now, actor.DutyLocationConsentedAt);

        actor.StopSharingLocation();
        Assert.False(actor.IsOnDutyAt(Now));
        Assert.Null(actor.DutyLatitude);
        Assert.Null(actor.DutyLocationConsentedAt);
    }

    [Fact]
    public void ShareDutyLocation_RejectsLongTtlAndSuspendedActor()
    {
        var actor = Volunteer();
        var point = GeoPoint.Create(39.47, -0.39).Value;
        Assert.True(actor.ShareDutyLocation(point, Now, TimeSpan.FromHours(13)).IsFailure);

        Assert.True(actor.ShareDutyLocation(point, Now, TimeSpan.FromHours(1)).IsSuccess);
        Assert.True(actor.Suspend(Guid.NewGuid(), Now).IsSuccess);
        Assert.False(actor.IsOnDutyAt(Now));
        Assert.True(actor.ShareDutyLocation(point, Now, TimeSpan.FromHours(1)).IsFailure);
    }

    [Fact]
    public async Task UpdateMyLocation_RequiresConsent()
    {
        var actor = Volunteer();
        var actors = new FakeActorRepository();
        actors.Store[actor.Id] = actor;
        var handler = new UpdateMyLocationHandler(
            actors, new FakeProviderRepository(), new FakeCommitmentRepository(),
            new FakeCareCaseRepository(), new FakeUnitOfWork(), new FakeEventPublisher(),
            new FakeClock(Now),
            new FakeCurrentActor(actor.Id, ActorRole.Volunteer, Scopes.CasesReport));

        var refused = await handler.HandleAsync(
            new UpdateMyLocationCommand(39.47, -0.39, Consent: false));
        Assert.True(refused.IsFailure);
        Assert.False(actor.IsOnDutyAt(Now));

        var accepted = await handler.HandleAsync(
            new UpdateMyLocationCommand(39.47, -0.39, Consent: true, TtlMinutes: 60));
        Assert.True(accepted.IsSuccess);
        Assert.True(accepted.Value.Sharing);
        Assert.True(actor.IsOnDutyAt(Now));
    }

    [Fact]
    public async Task ListOnDutyLocations_CoordinatorOnlyAndUnexpired()
    {
        var actor = Volunteer();
        actor.ShareDutyLocation(GeoPoint.Create(39.47, -0.39).Value, Now, TimeSpan.FromHours(1));
        var actors = new FakeActorRepository();
        actors.Store[actor.Id] = actor;

        var volunteerView = new ListOnDutyLocationsHandler(
            actors, new FakeClock(Now),
            new FakeCurrentActor(actor.Id, ActorRole.Volunteer, Scopes.CasesReport));
        Assert.True((await volunteerView.HandleAsync()).IsFailure);

        var coordinatorView = new ListOnDutyLocationsHandler(
            actors, new FakeClock(Now),
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador, Scopes.CoordinationManage));
        var listed = await coordinatorView.HandleAsync();
        Assert.True(listed.IsSuccess);
        Assert.Single(listed.Value);
        Assert.Equal(39.47, listed.Value[0].Latitude);

        var afterExpiry = new ListOnDutyLocationsHandler(
            actors, new FakeClock(Now.AddHours(2)),
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador, Scopes.CoordinationManage));
        Assert.Empty((await afterExpiry.HandleAsync()).Value);
    }

    [Fact]
    public async Task PublishCapacity_WithAddress_CreatesLocatedNode()
    {
        var actor = Volunteer();
        var provider = Provider.Register(actor.Id, ProviderKind.Person, "Vecina").Value;
        var providers = new FakeProviderRepository();
        providers.Store[provider.Id] = provider;
        var handler = new PublishCapacityHandler(
            providers, new FakeActorRepository(), new FakeUnitOfWork(), new FakeEventPublisher(), new FakeClock(Now),
            new FakeCurrentActor(actor.Id, ActorRole.Volunteer, Scopes.CapacityPublish));

        var result = await handler.HandleAsync(new PublishCapacityCommand(
            provider.Id, null, ResourceType.Food, 5,
            Now, Now.AddDays(1), Now.AddDays(2),
            Address: "Calle Ejemplo 1, Benimàmet", Latitude: 39.47, Longitude: -0.39));

        Assert.True(result.IsSuccess);
        var node = Assert.Single(provider.Nodes);
        Assert.Equal("Calle Ejemplo 1, Benimàmet", node.Address);
        Assert.Equal(node.Id, provider.CapacityOffers.Single().NodeId);
    }

    [Fact]
    public async Task FindResources_UsesDutyLocationWhenOfferHasNoNode()
    {
        var actor = Volunteer();
        actor.ShareDutyLocation(GeoPoint.Create(39.47, -0.39).Value, Now, TimeSpan.FromHours(2));
        var provider = Provider.Register(actor.Id, ProviderKind.Person, "Vecina").Value;
        provider.PublishCapacity(null, ResourceType.Food, Capacity.Create(5).Value,
            new Schedule(TimeWindow.Create(Now.AddHours(-1), Now.AddDays(1)).Value),
            Now, Now.AddDays(2));
        var providers = new FakeProviderRepository();
        providers.Store[provider.Id] = provider;
        var actors = new FakeActorRepository();
        actors.Store[actor.Id] = actor;
        var handler = new FindResourcesHandler(
            providers, actors, new FakeClock(Now),
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador, Scopes.CoordinationManage));

        var result = await handler.HandleAsync(
            new FindResourcesQuery(ResourceType.Food, 39.471, -0.391));

        Assert.True(result.IsSuccess);
        var candidate = Assert.Single(result.Value);
        Assert.NotNull(candidate.DistanceKm);
        Assert.True(candidate.DistanceKm < 1);
    }
}
