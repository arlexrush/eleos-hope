using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Coordination;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Audit.Enums;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Notifications.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Confirmation audit (Arlex, 2026-12-29): «El servidor deberia
/// registrar las confirmaciones, es importante por muchas razones
/// entre ellas, auditoria y seguimiento.» Each real departure/arrival
/// transition appends exactly one immutable entry — who, in which
/// capacity, commitment/offer/case, previous/new status, server time,
/// channel and the notification generated. Idempotent repeats append
/// nothing: the audit records transitions, not attempts.
/// </summary>
public class ConfirmationAuditTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 19, 0, TimeSpan.Zero);
    private readonly Guid _monitorId = Guid.NewGuid();
    private readonly Guid _providerActorId = Guid.NewGuid();
    private readonly Guid _offerId = Guid.NewGuid();
    private readonly FakeCareCaseRepository _cases = new();
    private readonly FakeProviderRepository _providers = new();
    private readonly FakeCommitmentRepository _commitments = new();
    private readonly FakeEventPublisher _events = new();
    private readonly FakeConfirmationAuditLog _audit = new();
    private readonly FakeClock _clock = new(Now);
    private Guid _caseId;
    private Guid _providerId;
    private Guid _commitmentId;

    public ConfirmationAuditTests()
    {
        var careCase = CareCase.Report(
            _monitorId, GeoPoint.Create(39.4699, -0.3763).Value,
            PublicLocation.Create("Benimaclet").Value, 1,
            Urgency.Of(UrgencyLevel.High), Consent.Unknown(), Now).Value;
        careCase.AddNeed(NeedType.Blanket, 1);
        _cases.Store[careCase.Id] = careCase;
        _caseId = careCase.Id;

        var provider = Provider.Register(
            _providerActorId, ProviderKind.Person, "Proveedor").Value;
        _providers.Store[provider.Id] = provider;
        _providerId = provider.Id;

        var commitment = Commitment.Propose(
            _caseId, provider.Id, _offerId, 1, Now.AddHours(3));
        Assert.True(commitment.Accept(Now).IsSuccess);
        _commitments.Store[commitment.Id] = commitment;
        _commitmentId = commitment.Id;
    }

    private ConfirmResourceDepartureHandler Departure(Guid actorId) => new(
        _cases, _commitments, _providers, new FakeUnitOfWork(), _events, _audit, _clock,
        new FakeCurrentActor(actorId, ActorRole.Monitor | ActorRole.Provider,
            Scopes.CommitmentsRespond));

    private ConfirmResourceArrivalHandler Arrival(Guid actorId) => new(
        _cases, _commitments, _providers, new FakeUnitOfWork(), _events, _audit, _clock,
        new FakeCurrentActor(actorId, ActorRole.Monitor | ActorRole.Provider,
            Scopes.CasesReadOwn));

    [Fact]
    public async Task DepartureAndArrival_EachAppendOneCompleteAuditEntry()
    {
        await Departure(_providerActorId).HandleAsync(
            new ConfirmResourceDepartureCommand(_commitmentId));
        _clock.UtcNow = Now.AddMinutes(40);
        await Arrival(_monitorId).HandleAsync(
            new ConfirmResourceArrivalCommand(_commitmentId));

        var entries = await _audit.ListByCommitmentIdAsync(_commitmentId);
        Assert.Equal(2, entries.Count);

        var departure = entries[0];
        Assert.Equal(ConfirmationKind.Departure, departure.Kind);
        Assert.Equal(_caseId, departure.CaseId);
        Assert.Equal(_providerId, departure.ProviderId);
        Assert.Equal(_offerId, departure.OfferId);
        Assert.Equal(_providerActorId, departure.ConfirmedByActorId);
        Assert.Equal(ConfirmerRole.Provider, departure.ConfirmerRole);
        Assert.Equal(CommitmentStatus.Accepted, departure.PreviousStatus);
        Assert.Equal(CommitmentStatus.DepartureConfirmed, departure.NewStatus);
        Assert.Equal(Now, departure.OccurredAt);
        Assert.Equal(ConfirmationChannel.Agent, departure.Channel);
        Assert.Equal(NotificationKind.ResourceDepartureConfirmed, departure.NotificationKind);
        Assert.Equal(_monitorId, departure.NotificationRecipientActorId);
        var departureEvent = Assert.Single(
            _events.Published.OfType<ResourceDepartureConfirmed>());
        Assert.Equal(departureEvent.EventId, departure.NotificationEventId);

        var arrival = entries[1];
        Assert.Equal(ConfirmationKind.Arrival, arrival.Kind);
        Assert.Equal(_monitorId, arrival.ConfirmedByActorId);
        Assert.Equal(ConfirmerRole.Monitor, arrival.ConfirmerRole);
        Assert.Equal(CommitmentStatus.DepartureConfirmed, arrival.PreviousStatus);
        Assert.Equal(CommitmentStatus.ArrivalConfirmed, arrival.NewStatus);
        Assert.Equal(Now.AddMinutes(40), arrival.OccurredAt);
        Assert.Equal(NotificationKind.ResourceArrivalConfirmed, arrival.NotificationKind);
        Assert.Equal(_providerActorId, arrival.NotificationRecipientActorId);
        var arrivalEvent = Assert.Single(
            _events.Published.OfType<ResourceArrivalConfirmed>());
        Assert.Equal(arrivalEvent.EventId, arrival.NotificationEventId);

        // Same entries readable by case, oldest first.
        var byCase = await _audit.ListByCaseIdAsync(_caseId);
        Assert.Equal(entries.Select(e => e.Id), byCase.Select(e => e.Id));
    }

    [Fact]
    public async Task RepeatsAndForbiddenAttempts_AppendNothing()
    {
        // Forbidden: monitor cannot confirm departure, nothing recorded.
        var forbidden = await Departure(_monitorId).HandleAsync(
            new ConfirmResourceDepartureCommand(_commitmentId));
        Assert.True(forbidden.IsFailure);
        Assert.Empty(_audit.Store);

        await Departure(_providerActorId).HandleAsync(
            new ConfirmResourceDepartureCommand(_commitmentId));
        var repeatDeparture = await Departure(_providerActorId).HandleAsync(
            new ConfirmResourceDepartureCommand(_commitmentId));
        Assert.True(repeatDeparture.Value.AlreadyConfirmed);
        Assert.Single(_audit.Store);

        await Arrival(_monitorId).HandleAsync(
            new ConfirmResourceArrivalCommand(_commitmentId));
        var repeatArrival = await Arrival(_monitorId).HandleAsync(
            new ConfirmResourceArrivalCommand(_commitmentId));
        Assert.True(repeatArrival.Value.AlreadyConfirmed);
        Assert.Equal(2, _audit.Store.Count);
    }

    [Fact]
    public async Task ArrivalWithoutDeparture_RecordsAcceptedAsPreviousStatus()
    {
        await Arrival(_monitorId).HandleAsync(
            new ConfirmResourceArrivalCommand(_commitmentId));

        var entry = Assert.Single(_audit.Store);
        Assert.Equal(ConfirmationKind.Arrival, entry.Kind);
        Assert.Equal(CommitmentStatus.Accepted, entry.PreviousStatus);
        Assert.Equal(CommitmentStatus.ArrivalConfirmed, entry.NewStatus);
    }
}
