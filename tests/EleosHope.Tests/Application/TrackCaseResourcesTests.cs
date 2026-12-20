using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Presence;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Route tracking (Arlex, 2026-12-20): the monitor at the scene sees
/// where committed resources are coming from, distance and estimated
/// arrival; unknown position means unknown ETA; exact provider position
/// only for the reporting monitor/coordinator while active; nearby
/// alert exactly once per commitment.
/// </summary>
public sealed class TrackCaseResourcesTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    // Case in Benimàmet; provider ~2.5 km east.
    private static readonly GeoPoint CasePoint = GeoPoint.Create(39.4837, -0.4150).Value;
    private static readonly GeoPoint ProviderPoint = GeoPoint.Create(39.4837, -0.3860).Value;

    private sealed record Fixture(
        Actor Monitor,
        Actor ProviderActor,
        Provider Provider,
        CareCase Case,
        Commitment Commitment,
        FakeCareCaseRepository Cases,
        FakeCommitmentRepository Commitments,
        FakeProviderRepository Providers,
        FakeActorRepository Actors);

    private static Fixture Build(bool providerSharing, bool offerLocated, bool accepted = true)
    {
        var monitor = Actor.RegisterVolunteer("monitor", "Monitor", null, "Benimàmet", Now).Value;
        var providerActor = Actor.RegisterVolunteer("provider", "Proveedora", null, "Benimàmet", Now).Value;
        if (providerSharing)
            providerActor.ShareDutyLocation(ProviderPoint, Now, TimeSpan.FromHours(2));

        var provider = Provider.Register(providerActor.Id, ProviderKind.Person, "Vecina").Value;
        Guid? nodeId = null;
        if (offerLocated)
            nodeId = provider.AddNode("Base",
                ServiceArea.Create(ProviderPoint, 10).Value, "Calle Ejemplo 1").Id;
        var offer = provider.PublishCapacity(nodeId, ResourceType.Food, Capacity.Create(5).Value,
            new Schedule(TimeWindow.Create(Now.AddHours(-1), Now.AddDays(1)).Value),
            Now, Now.AddDays(2));

        var careCase = CareCase.Report(monitor.Id, CasePoint,
            PublicLocation.Create("Benimàmet").Value, 1,
            Urgency.Of(UrgencyLevel.High),
            Consent.Granted(), Now).Value;

        var commitment = Commitment.Propose(careCase.Id, provider.Id, offer.Id, 2, Now.AddHours(4));
        commitment.AddLeg(providerActor.Id, "Llevar comida", Now.AddHours(2));
        if (accepted)
            Assert.True(commitment.Accept(Now).IsSuccess);

        var cases = new FakeCareCaseRepository(); cases.Store[careCase.Id] = careCase;
        var commitments = new FakeCommitmentRepository(); commitments.Store[commitment.Id] = commitment;
        var providers = new FakeProviderRepository(); providers.Store[provider.Id] = provider;
        var actors = new FakeActorRepository();
        actors.Store[monitor.Id] = monitor;
        actors.Store[providerActor.Id] = providerActor;
        return new Fixture(monitor, providerActor, provider, careCase, commitment,
            cases, commitments, providers, actors);
    }

    private static TrackCaseResourcesHandler Handler(Fixture f, FakeCurrentActor current) =>
        new(f.Cases, f.Commitments, f.Providers, f.Actors, new FakeClock(Now), current);

    [Fact]
    public async Task Track_LivePosition_GivesDistanceAndEta()
    {
        var f = Build(providerSharing: true, offerLocated: true);
        var handler = Handler(f, new FakeCurrentActor(
            f.Monitor.Id, ActorRole.Volunteer, Scopes.CasesReadOwn));

        var result = await handler.HandleAsync(new TrackCaseResourcesQuery(f.Case.Id));

        Assert.True(result.IsSuccess);
        var tracked = Assert.Single(result.Value.Resources);
        Assert.Equal(TrackedPositionSource.Live, tracked.PositionSource);
        Assert.Equal(ResourceType.Food, tracked.Resource);
        Assert.Equal(ProviderPoint.Latitude, tracked.Latitude);
        Assert.NotNull(tracked.DistanceKm);
        Assert.InRange(tracked.DistanceKm!.Value, 2.0, 3.0);
        // ~2.5 km at 25 km/h urban default ≈ 6 min.
        Assert.NotNull(tracked.EtaMinutes);
        Assert.InRange(tracked.EtaMinutes!.Value, 5, 8);
        Assert.Equal(Now, tracked.PositionUpdatedAt);
    }

    [Fact]
    public async Task Track_NoLiveShare_FallsBackToOfferNode()
    {
        var f = Build(providerSharing: false, offerLocated: true);
        var handler = Handler(f, new FakeCurrentActor(
            f.Monitor.Id, ActorRole.Volunteer, Scopes.CasesReadOwn));

        var result = await handler.HandleAsync(new TrackCaseResourcesQuery(f.Case.Id));

        var tracked = Assert.Single(result.Value.Resources);
        Assert.Equal(TrackedPositionSource.Node, tracked.PositionSource);
        Assert.NotNull(tracked.EtaMinutes);
        Assert.Null(tracked.PositionUpdatedAt);
    }

    [Fact]
    public async Task Track_NoPosition_EtaUnknownNeverInvented()
    {
        var f = Build(providerSharing: false, offerLocated: false);
        var handler = Handler(f, new FakeCurrentActor(
            f.Monitor.Id, ActorRole.Volunteer, Scopes.CasesReadOwn));

        var result = await handler.HandleAsync(new TrackCaseResourcesQuery(f.Case.Id));

        var tracked = Assert.Single(result.Value.Resources);
        Assert.Equal(TrackedPositionSource.Unknown, tracked.PositionSource);
        Assert.Null(tracked.Latitude);
        Assert.Null(tracked.DistanceKm);
        Assert.Null(tracked.EtaMinutes);
    }

    [Fact]
    public async Task Track_ExpiredShare_IsNotLive()
    {
        var f = Build(providerSharing: true, offerLocated: false);
        var handler = new TrackCaseResourcesHandler(
            f.Cases, f.Commitments, f.Providers, f.Actors,
            new FakeClock(Now.AddHours(3)),
            new FakeCurrentActor(f.Monitor.Id, ActorRole.Volunteer, Scopes.CasesReadOwn));

        var result = await handler.HandleAsync(new TrackCaseResourcesQuery(f.Case.Id));

        var tracked = Assert.Single(result.Value.Resources);
        Assert.Equal(TrackedPositionSource.Unknown, tracked.PositionSource);
        Assert.Null(tracked.EtaMinutes);
    }

    [Fact]
    public async Task Track_OtherMonitor_ForbiddenNoExactPosition()
    {
        var f = Build(providerSharing: true, offerLocated: true);
        var stranger = Actor.RegisterVolunteer("stranger", "Otra", null, null, Now).Value;
        var handler = Handler(f, new FakeCurrentActor(
            stranger.Id, ActorRole.Volunteer, Scopes.CasesReadOwn));

        var result = await handler.HandleAsync(new TrackCaseResourcesQuery(f.Case.Id));

        Assert.True(result.IsFailure);
        Assert.Equal("auth.forbidden", result.Error.Code);
    }

    [Fact]
    public async Task Track_Coordinator_Allowed()
    {
        var f = Build(providerSharing: true, offerLocated: false);
        var handler = Handler(f, new FakeCurrentActor(
            Guid.NewGuid(), ActorRole.EleosCoordinador, Scopes.CoordinationManage));

        var result = await handler.HandleAsync(new TrackCaseResourcesQuery(f.Case.Id));

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value.Resources);
    }

    [Fact]
    public async Task Track_DeclinedCommitment_NotTracked()
    {
        var f = Build(providerSharing: true, offerLocated: true, accepted: false);
        Assert.True(f.Commitment.Decline().IsSuccess);
        var handler = Handler(f, new FakeCurrentActor(
            f.Monitor.Id, ActorRole.Volunteer, Scopes.CasesReadOwn));

        var result = await handler.HandleAsync(new TrackCaseResourcesQuery(f.Case.Id));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value.Resources);
    }

    [Fact]
    public async Task NearbyAlert_FiresOnceWhenProviderEntersRadius()
    {
        var f = Build(providerSharing: false, offerLocated: true);
        var events = new FakeEventPublisher();
        var handler = new UpdateMyLocationHandler(
            f.Actors, f.Providers, f.Commitments, f.Cases,
            new FakeUnitOfWork(), events, new FakeClock(Now),
            new FakeCurrentActor(f.ProviderActor.Id, ActorRole.Volunteer, Scopes.CasesReport));

        // Far away first (~5.6 km, ETA ~14 min: outside both the
        // 500 m radius and the 10-minute ETA threshold): no alert.
        // ProviderPoint itself is only ~2.5 km away, ETA ~6 min, so
        // it already counts as nearby by ETA and must not be the
        // "far" fixture here.
        var far = await handler.HandleAsync(new UpdateMyLocationCommand(
            39.4837, -0.3500, Consent: true));
        Assert.True(far.IsSuccess);
        Assert.Empty(events.Published);
        Assert.Null(f.Commitment.NearbyAlertSentAt);

        // ~200 m from the case: alert fires.
        var near = await handler.HandleAsync(new UpdateMyLocationCommand(
            39.4837, -0.4127, Consent: true));
        Assert.True(near.IsSuccess);
        var alert = Assert.Single(events.Published.OfType<ResourceNearby>());
        Assert.Equal(f.Monitor.Id, alert.ReportedByActorId);
        Assert.Equal(f.Commitment.Id, alert.CommitmentId);
        Assert.True(alert.EtaMinutes < 10);
        Assert.NotNull(f.Commitment.NearbyAlertSentAt);

        // Still nearby on the next update: never twice.
        var again = await handler.HandleAsync(new UpdateMyLocationCommand(
            39.4837, -0.4135, Consent: true));
        Assert.True(again.IsSuccess);
        Assert.Single(events.Published.OfType<ResourceNearby>());
    }
}
