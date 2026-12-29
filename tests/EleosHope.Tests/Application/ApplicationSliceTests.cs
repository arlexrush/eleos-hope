using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Coordination;
using EleosHope.Application.Features.Providers;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Microsoft.Extensions.Options;
using Xunit;

namespace EleosHope.Tests.Application;

public class ApplicationSliceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _monitorId = Guid.NewGuid();
    private readonly Guid _providerActorId = Guid.NewGuid();
    private readonly Guid _coordinatorId = Guid.NewGuid();

    private FakeCurrentActor Monitor() =>
        new(_monitorId, ActorRole.Monitor, Scopes.CasesReport, Scopes.CasesReadOwn);

    private FakeCurrentActor Coordinator() =>
        new(_coordinatorId, ActorRole.EleosCoordinador, Scopes.CoordinationManage, Scopes.CasesReport);

    private async Task<(FakeCareCaseRepository Cases, Guid CaseId)> SeedCaseAsync()
    {
        var cases = new FakeCareCaseRepository();
        var handler = new CreateCaseHandler(
            cases, new FakeUnitOfWork(), new FakeEventPublisher(), new FakeClock(Now), Monitor());
        var result = await handler.HandleAsync(new CreateCaseCommand(
            39.4699, -0.3763, "Benimaclet", 1, UrgencyLevel.High, ConsentStatus.Granted,
            [new NeedInput(NeedType.Blanket, 2), new NeedInput(NeedType.Food, 1)],
            [new ResourceAtSceneInput(NeedType.Food, 1)],
            "Person sleeping under the bridge."));
        Assert.True(result.IsSuccess);
        return (cases, result.Value.CaseId);
    }

    private Provider SeedProvider(
        FakeProviderRepository providers, string name, double lat, double lon, Guid? actorId = null)
    {
        var provider = Provider.Register(actorId ?? _providerActorId, ProviderKind.Church, name).Value;
        provider.AddNode(name, ServiceArea.Create(GeoPoint.Create(lat, lon).Value, 10).Value);
        providers.Store[provider.Id] = provider;
        return provider;
    }

    [Fact]
    public async Task CreateCase_ReturnsPublicViewWithoutExactLocation_AndRemainingNeeds()
    {
        var cases = new FakeCareCaseRepository();
        var events = new FakeEventPublisher();
        var handler = new CreateCaseHandler(
            cases, new FakeUnitOfWork(), events, new FakeClock(Now), Monitor());

        var result = await handler.HandleAsync(new CreateCaseCommand(
            39.4699, -0.3763, "Benimaclet", 1, UrgencyLevel.High, ConsentStatus.Unknown,
            [new NeedInput(NeedType.Blanket, 2), new NeedInput(NeedType.Food, 1)],
            [new ResourceAtSceneInput(NeedType.Food, 1)]));

        Assert.True(result.IsSuccess);
        Assert.Equal("Benimaclet", result.Value.PublicView.Area);
        // Food is covered at scene; only blankets remain.
        Assert.Single(result.Value.RemainingNeeds);
        Assert.Equal(NeedType.Blanket, result.Value.RemainingNeeds[0].Type);
        Assert.Single(events.Published.OfType<CaseReported>());
        // Logistics confirmation for the agent to relay (Arlex, 2026-12-17).
        Assert.Equal("received", result.Value.Logistics.State);
        Assert.NotEmpty(result.Value.Logistics.NextSteps);
        Assert.Empty(result.Value.Logistics.Commitments);
    }

    [Fact]
    public async Task CreateCase_WithoutScope_IsForbidden()
    {
        var handler = new CreateCaseHandler(
            new FakeCareCaseRepository(), new FakeUnitOfWork(), new FakeEventPublisher(),
            new FakeClock(Now), new FakeCurrentActor(_monitorId, ActorRole.Monitor));

        var result = await handler.HandleAsync(new CreateCaseCommand(
            39.4699, -0.3763, "Benimaclet", 1, UrgencyLevel.Low, ConsentStatus.Unknown, [], []));

        Assert.True(result.IsFailure);
        Assert.Equal("auth.forbidden", result.Error.Code);
    }

    [Fact]
    public async Task PublishCapacity_ThenFindResources_OrdersByDistance()
    {
        var providers = new FakeProviderRepository();
        var nearActorId = Guid.NewGuid();
        var farActorId = Guid.NewGuid();
        var near = SeedProvider(providers, "Near church", 39.4700, -0.3760, nearActorId);
        var far = SeedProvider(providers, "Far church", 39.5200, -0.4200, farActorId);

        foreach (var provider in new[] { far, near })
        {
            // No providerId: derived from the authenticated actor.
            var publish = new PublishCapacityHandler(
                providers, new FakeActorRepository(), new FakeUnitOfWork(),
                new FakeEventPublisher(), new FakeClock(Now),
                new FakeCurrentActor(provider.ActorId, ActorRole.Provider, Scopes.CapacityPublish));
            var nodeId = provider.Nodes.First().Id;
            var published = await publish.HandleAsync(new PublishCapacityCommand(
                null, nodeId, ResourceType.Blanket, 5,
                Now.AddHours(-1), Now.AddHours(6), Now.AddHours(6)));
            Assert.True(published.IsSuccess);
            Assert.Equal(provider.Id, published.Value.ProviderId);
        }

        var find = new FindResourcesHandler(providers, new FakeActorRepository(), new FakeClock(Now), Coordinator());
        var result = await find.HandleAsync(new FindResourcesQuery(ResourceType.Blanket, 39.4699, -0.3763));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.Count);
        Assert.Equal(near.Id, result.Value[0].ProviderId);
        Assert.True(result.Value[0].DistanceKm < result.Value[1].DistanceKm);
    }

    [Fact]
    public async Task ReserveResource_ThenAcceptCommitment()
    {
        var (cases, caseId) = await SeedCaseAsync();
        var providers = new FakeProviderRepository();
        var provider = SeedProvider(providers, "Church", 39.4700, -0.3760);
        var offer = provider.PublishCapacity(
            provider.Nodes.First().Id, ResourceType.Blanket, Capacity.Create(5).Value,
            new Schedule(TimeWindow.Create(Now.AddHours(-1), Now.AddHours(6)).Value),
            Now, Now.AddHours(6));
        var commitments = new FakeCommitmentRepository();
        var events = new FakeEventPublisher();

        var reserve = new ReserveResourceHandler(
            cases, providers, commitments, new FakeUnitOfWork(), events, new FakeClock(Now), Coordinator());
        var reserved = await reserve.HandleAsync(new ReserveResourceCommand(
            caseId, provider.Id, offer.Id, 2,
            [new CommitmentLegInput(_providerActorId, "Deliver 2 blankets", Now.AddHours(2))],
            Now.AddHours(3)));

        Assert.True(reserved.IsSuccess);
        Assert.Equal(CommitmentStatus.Proposed, reserved.Value.Status);
        Assert.Equal("resources_proposed", reserved.Value.Logistics.State);
        Assert.Equal("Church", reserved.Value.Logistics.Commitments[0].ProviderName);
        Assert.Equal("Deliver 2 blankets",
            reserved.Value.Logistics.Commitments[0].Legs[0].Description);
        Assert.Equal(3, offer.Capacity.Available);

        var accept = new AcceptCommitmentHandler(
            cases, commitments, providers, new FakeUnitOfWork(), events, new FakeClock(Now),
            new FakeCurrentActor(_providerActorId, ActorRole.Provider, Scopes.CommitmentsRespond));
        var accepted = await accept.HandleAsync(new AcceptCommitmentCommand(reserved.Value.CommitmentId));

        Assert.True(accepted.IsSuccess);
        Assert.Equal(CommitmentStatus.Accepted, accepted.Value.Status);
        Assert.Equal(caseId, accepted.Value.CaseId);
        Assert.Equal("resources_confirmed", accepted.Value.Logistics.State);

        // The monitor's agent reads the confirmed logistics operation.
        var status = await new GetCaseStatusHandler(
            cases, commitments, providers, new FakeActorRepository(),
            new FakeClock(Now), Monitor(), Options.Create(new CoverageOptions()))
            .HandleAsync(new GetCaseStatusQuery(caseId));
        Assert.True(status.IsSuccess);
        Assert.Equal("resources_confirmed", status.Value.Logistics.State);
        Assert.Equal(2, status.Value.Logistics.Commitments[0].ReservedQuantity);
        Assert.Single(events.Published.OfType<CommitmentAccepted>());
        // Slice 1 notifications: proposal event for the provider actor,
        // confirmation event addressed to the monitor who reported.
        var proposed = Assert.Single(events.Published.OfType<CommitmentProposed>());
        Assert.Equal(_providerActorId, proposed.ProviderActorId);
        Assert.Equal("Benimaclet", proposed.PublicArea);
        Assert.Equal("Deliver 2 blankets", proposed.Legs[0].Description);
        var acceptedEvent = Assert.Single(events.Published.OfType<CommitmentAccepted>());
        Assert.Equal(_monitorId, acceptedEvent.ReportedByActorId);
    }

    [Fact]
    public async Task RecordOutcome_ClosesCase_AndPublishesEvent()
    {
        var (cases, caseId) = await SeedCaseAsync();
        var events = new FakeEventPublisher();
        var handler = new RecordOutcomeHandler(
            cases, new FakeUnitOfWork(), events, new FakeClock(Now), Coordinator());

        var result = await handler.HandleAsync(
            new RecordOutcomeCommand(caseId, "Shelter place accepted for tonight."));

        Assert.True(result.IsSuccess);
        Assert.Equal(CaseStatus.Closed, result.Value.Status);
        Assert.Single(events.Published.OfType<OutcomeRecorded>());
    }

    [Fact]
    public async Task GetCaseStatus_OtherMonitor_IsForbidden()
    {
        var (cases, caseId) = await SeedCaseAsync();
        var other = new FakeCurrentActor(Guid.NewGuid(), ActorRole.Monitor, Scopes.CasesReadOwn);
        var handler = new GetCaseStatusHandler(
            cases, new FakeCommitmentRepository(), new FakeProviderRepository(),
            new FakeActorRepository(), new FakeClock(Now), other,
            Options.Create(new CoverageOptions()));

        var result = await handler.HandleAsync(new GetCaseStatusQuery(caseId));

        Assert.True(result.IsFailure);
        Assert.Equal("auth.forbidden", result.Error.Code);
    }
}
