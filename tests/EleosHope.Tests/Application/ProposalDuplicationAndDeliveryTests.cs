using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Coordination;
using EleosHope.Application.Features.Notifications;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Notifications.Aggregates;
using EleosHope.Domain.Notifications.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Microsoft.Extensions.Options;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Real failure 2026-12-31: Benimàmet, Food x1 needed, the son's
/// Food x5 offer proposed twice in Claude's view (01:27 and 01:31),
/// he accepted and the need was covered — but every notice only
/// named the neighbourhood and he could not consult the case, so
/// there was no exact place to bring the ration. These tests pin:
/// dead proposals never coexist with the live one as actionable,
/// accepting withdraws duplicates/surplus, and the exact meeting
/// point reaches only the accepting provider, only after acceptance.
/// </summary>
public class ProposalDuplicationAndDeliveryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 1, 20, 0, TimeSpan.Zero);
    private const double CaseLat = 39.5028;
    private const double CaseLon = -0.4186;
    private readonly Guid _monitorId = Guid.NewGuid();
    private readonly Guid _providerActorId = Guid.NewGuid();
    private readonly FakeCareCaseRepository _cases = new();
    private readonly FakeProviderRepository _providers = new();
    private readonly FakeCommitmentRepository _commitments = new();
    private readonly FakeNotificationInbox _inbox = new();
    private readonly FakeEventPublisher _events = new();
    private readonly FakeClock _clock = new(Now);
    private Provider _provider = null!;
    private Guid _offerId;
    private Guid _caseId;

    private void Seed(int need = 1, int offerQuantity = 5)
    {
        var careCase = CareCase.Report(
            _monitorId, GeoPoint.Create(CaseLat, CaseLon).Value,
            PublicLocation.Create("Benimàmet").Value, 1,
            Urgency.Of(UrgencyLevel.High), Consent.Granted(), Now).Value;
        careCase.AddNeed(NeedType.Food, need);
        _cases.Store[careCase.Id] = careCase;
        _caseId = careCase.Id;

        _provider = Provider.Register(
            _providerActorId, ProviderKind.Person, "Hijo").Value;
        var node = _provider.AddNode("San Marcelino",
            ServiceArea.Create(GeoPoint.Create(39.4550, -0.3880).Value, 10).Value,
            "Calle Ejemplo 1, San Marcelino");
        var offer = _provider.PublishCapacity(
            node.Id, ResourceType.Food, Capacity.Create(offerQuantity).Value,
            new Schedule(TimeWindow.Create(Now.AddHours(-1), Now.AddHours(12)).Value),
            Now, Now.AddHours(12));
        _offerId = offer.Id;
        _providers.Store[_provider.Id] = _provider;
    }

    private CoordinateCaseHandler Coordinator() => new(
        _cases, _providers, new FakeActorRepository(), _commitments,
        new FakeUnitOfWork(), _events, _clock,
        new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador,
            Scopes.CoordinationManage),
        Options.Create(new CoverageOptions()));

    private AcceptCommitmentHandler Acceptor() => new(
        _cases, _commitments, _providers, new FakeUnitOfWork(), _events, _clock,
        new FakeCurrentActor(_providerActorId, ActorRole.Provider,
            Scopes.CommitmentsRespond));

    private ListMyNotificationsHandler Notices() => new(
        _inbox, _commitments, _clock,
        new FakeCurrentActor(_providerActorId, ActorRole.Provider,
            Scopes.CommitmentsRespond));

    private GetCaseStatusHandler StatusFor(Guid actorId, ActorRole role) => new(
        _cases, _commitments, _providers, new FakeActorRepository(), _clock,
        new FakeCurrentActor(actorId, role, Scopes.CasesReadOwn),
        Options.Create(new CoverageOptions()));

    private async Task<Guid> ProposeAsync()
    {
        var result = await Coordinator().HandleAsync(new CoordinateCaseCommand(_caseId));
        Assert.True(result.IsSuccess);
        return Assert.Single(result.Value.ProposedCommitmentIds);
    }

    private async Task AddProposalNoticeAsync(Guid commitmentId, DateTimeOffset createdAt)
    {
        var commitment = _commitments.Store[commitmentId];
        await _inbox.AddAsync(ActorNotification.Create(
            _providerActorId, NotificationKind.CommitmentProposed, Guid.NewGuid(),
            _caseId, commitmentId, "Benimàmet",
            "Eleos te propone un compromiso en Benimàmet: 1 unidad(es) de Food reservadas.",
            null, commitment.ReservedQuantity, createdAt, commitment.ExpiresAt));
    }

    [Fact]
    public async Task ExpiredProposalNotice_DoesNotCoexistWithLiveReproposal()
    {
        Seed();
        var firstId = await ProposeAsync();
        await AddProposalNoticeAsync(firstId, Now.AddMinutes(7));

        // Silence, expiry, re-proposal with a fresh window (2026-12-30 rule).
        _clock.UtcNow = Now.AddMinutes(16);
        var expire = new ExpireCommitmentsHandler(
            _commitments, _providers, new FakeUnitOfWork(), _events, _clock);
        Assert.Equal(1, (await expire.HandleAsync(new ExpireCommitmentsCommand())).Value.Expired);
        var secondId = await ProposeAsync();
        Assert.NotEqual(firstId, secondId);
        await AddProposalNoticeAsync(secondId, Now.AddMinutes(11));

        // Claude's view: exactly one actionable proposal, the live one.
        var list = await Notices().HandleAsync(new ListMyNotificationsQuery());
        Assert.True(list.IsSuccess);
        var item = Assert.Single(list.Value.Notifications);
        Assert.Equal(secondId, item.CommitmentId);
        Assert.Equal(CommitmentStatus.Proposed, item.CommitmentStatus);

        // History keeps both, honestly labelled.
        var history = await Notices().HandleAsync(
            new ListMyNotificationsQuery(IncludeRead: true));
        Assert.Equal(2, history.Value.Notifications.Count);
        Assert.Contains(history.Value.Notifications,
            n => n.CommitmentId == firstId
                && n.CommitmentStatus == CommitmentStatus.Expired);
    }

    [Fact]
    public async Task Accept_ReturnsExactMeetingPoint_AndWithdrawsDuplicate()
    {
        Seed();
        var acceptedId = await ProposeAsync();
        // A duplicate live proposal for the same case/provider (the
        // race the partial unique index now backstops): seeded
        // directly, reserving a second unit.
        Assert.True(_provider.ReserveCapacity(_offerId, 1).IsSuccess);
        var duplicate = Commitment.Propose(
            _caseId, _provider.Id, _offerId, 1, Now.AddMinutes(15));
        _commitments.Store[duplicate.Id] = duplicate;
        await AddProposalNoticeAsync(acceptedId, Now);
        await AddProposalNoticeAsync(duplicate.Id, Now.AddMinutes(4));

        var accepted = await Acceptor().HandleAsync(
            new AcceptCommitmentCommand(acceptedId));

        Assert.True(accepted.IsSuccess);
        Assert.NotNull(accepted.Value.DeliveryPoint);
        Assert.Equal(CaseLat, accepted.Value.DeliveryPoint!.Latitude);
        Assert.Equal(CaseLon, accepted.Value.DeliveryPoint.Longitude);
        Assert.Equal("Benimàmet", accepted.Value.DeliveryPoint.PublicArea);
        // The duplicate is terminal and its capacity released: it can
        // never be accepted as a second delivery.
        Assert.Equal(CommitmentStatus.Expired, duplicate.Status);
        Assert.Equal(4, _provider.CapacityOffers.First().Capacity.Available);
        var secondAccept = await Acceptor().HandleAsync(
            new AcceptCommitmentCommand(duplicate.Id));
        Assert.True(secondAccept.IsFailure);
        // And its notice no longer shows as actionable.
        var list = await Notices().HandleAsync(new ListMyNotificationsQuery());
        Assert.DoesNotContain(list.Value.Notifications,
            n => n.CommitmentId == duplicate.Id);
    }

    [Fact]
    public async Task CaseStatus_AndIncidents_ExactPointOnlyAfterAcceptance()
    {
        Seed();
        var commitmentId = await ProposeAsync();

        // Proposed is not accepted: no case access, no point.
        var beforeAccept = await StatusFor(_providerActorId, ActorRole.Provider)
            .HandleAsync(new GetCaseStatusQuery(_caseId));
        Assert.True(beforeAccept.IsFailure);
        var incidentsBefore = await new ListMyIncidentsHandler(
                _cases, _commitments, _providers, _clock,
                new FakeCurrentActor(_providerActorId, ActorRole.Provider,
                    Scopes.CasesReadOwn))
            .HandleAsync(new ListMyIncidentsQuery());
        var cardBefore = Assert.Single(incidentsBefore.Value.Active);
        Assert.Null(cardBefore.DeliveryPoint);
        // The resource is named from the proposal on, but its origin
        // address/point stay hidden until acceptance (2026-12-31).
        var resourceBefore = Assert.Single(cardBefore.Resources);
        Assert.Equal(ResourceType.Food, resourceBefore.Resource);
        Assert.Equal(1, resourceBefore.ReservedQuantity);
        Assert.Null(resourceBefore.OriginName);
        Assert.Null(resourceBefore.OriginAddress);
        Assert.Null(resourceBefore.OriginLatitude);
        Assert.Null(resourceBefore.OriginLongitude);

        Assert.True((await Acceptor().HandleAsync(
            new AcceptCommitmentCommand(commitmentId))).IsSuccess);

        // Accepted: tracking access and the exact meeting point.
        var afterAccept = await StatusFor(_providerActorId, ActorRole.Provider)
            .HandleAsync(new GetCaseStatusQuery(_caseId));
        Assert.True(afterAccept.IsSuccess);
        Assert.Equal(CaseLat, afterAccept.Value.DeliveryPoint!.Latitude);
        Assert.Equal(CaseLon, afterAccept.Value.DeliveryPoint.Longitude);

        var incidentsAfter = await new ListMyIncidentsHandler(
                _cases, _commitments, _providers, _clock,
                new FakeCurrentActor(_providerActorId, ActorRole.Provider,
                    Scopes.CasesReadOwn))
            .HandleAsync(new ListMyIncidentsQuery());
        var cardAfter = Assert.Single(incidentsAfter.Value.AwaitingConfirmation);
        Assert.Equal(CaseLat, cardAfter.DeliveryPoint!.Latitude);
        // After acceptance the provider sees what travels, from where
        // (origin address + point) and to which meeting point, so the
        // app-minimal console can draw origin -> destination.
        var resourceAfter = Assert.Single(cardAfter.Resources);
        Assert.Equal(ResourceType.Food, resourceAfter.Resource);
        Assert.Equal("San Marcelino", resourceAfter.OriginName);
        Assert.Equal("Calle Ejemplo 1, San Marcelino", resourceAfter.OriginAddress);
        Assert.Equal(39.4550, resourceAfter.OriginLatitude);
        Assert.Equal(-0.3880, resourceAfter.OriginLongitude);

        // The reporting monitor sees the same origin/destination pair.
        var monitorIncidents = await new ListMyIncidentsHandler(
                _cases, _commitments, _providers, _clock,
                new FakeCurrentActor(_monitorId, ActorRole.Monitor,
                    Scopes.CasesReadOwn))
            .HandleAsync(new ListMyIncidentsQuery());
        var monitorCard = Assert.Single(monitorIncidents.Value.AwaitingConfirmation);
        Assert.Equal(CaseLat, monitorCard.DeliveryPoint!.Latitude);
        Assert.Equal("Calle Ejemplo 1, San Marcelino",
            Assert.Single(monitorCard.Resources).OriginAddress);

        // A third party still gets nothing.
        var stranger = await StatusFor(Guid.NewGuid(), ActorRole.Provider)
            .HandleAsync(new GetCaseStatusQuery(_caseId));
        Assert.True(stranger.IsFailure);

        // The reporting monitor sees their own point, as before.
        var monitor = await StatusFor(_monitorId, ActorRole.Monitor)
            .HandleAsync(new GetCaseStatusQuery(_caseId));
        Assert.True(monitor.IsSuccess);
        Assert.Equal(CaseLat, monitor.Value.DeliveryPoint!.Latitude);
    }

    [Fact]
    public async Task RepublishedOffer_SameProvider_NeverSecondLiveProposal()
    {
        Seed(need: 2, offerQuantity: 1);
        var firstId = await ProposeAsync();
        // The provider republishes the same resource (a second offer)
        // while the first proposal is still pending and the need is
        // only half covered: no second proposal to the same person.
        var node = _provider.Nodes.First();
        _provider.PublishCapacity(
            node.Id, ResourceType.Food, Capacity.Create(5).Value,
            new Schedule(TimeWindow.Create(Now.AddHours(-1), Now.AddHours(12)).Value),
            Now, Now.AddHours(12));

        var second = await Coordinator().HandleAsync(new CoordinateCaseCommand(_caseId));

        Assert.True(second.IsSuccess);
        Assert.Empty(second.Value.ProposedCommitmentIds);
        Assert.Single(_commitments.Store.Values,
            c => c.Status == CommitmentStatus.Proposed);
        Assert.Equal(firstId, _commitments.Store.Values
            .Single(c => c.Status == CommitmentStatus.Proposed).Id);
    }
}
