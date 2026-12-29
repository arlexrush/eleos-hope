using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Coordination;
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
using EleosHope.Domain.SharedKernel.ValueObjects;
using EleosHope.Worker;
using EleosHope.Worker.Handlers;
using EleosHope.Worker.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Departure/arrival confirmations per resource (Arlex, 2026-12-29):
/// the provider tells their agent the resource left, the monitor tells
/// theirs it arrived, both agents confirm in the system and Eleos
/// generates the notifications. Console cards stay visible while the
/// resource travels plus one day after arrival.
/// </summary>
public class ResourceMovementTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _monitorId = Guid.NewGuid();
    private readonly Guid _providerActorId = Guid.NewGuid();
    private readonly FakeCareCaseRepository _cases = new();
    private readonly FakeProviderRepository _providers = new();
    private readonly FakeCommitmentRepository _commitments = new();
    private readonly FakeEventPublisher _events = new();
    private readonly FakeConfirmationAuditLog _audit = new();
    private readonly FakeClock _clock = new(Now);
    private Guid _caseId;
    private Guid _commitmentId;

    public ResourceMovementTests()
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

        var commitment = Commitment.Propose(
            _caseId, provider.Id, Guid.NewGuid(), 1, Now.AddHours(3));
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

    private ListMyIncidentsHandler Incidents(Guid actorId) => new(
        _cases, _commitments, _providers, _clock,
        new FakeCurrentActor(actorId, ActorRole.Monitor | ActorRole.Provider,
            Scopes.CasesReadOwn));

    [Fact]
    public async Task Departure_OnlyTheProvider_AndNotifiesMonitorOnce()
    {
        var byMonitor = await Departure(_monitorId).HandleAsync(
            new ConfirmResourceDepartureCommand(_commitmentId));
        Assert.True(byMonitor.IsFailure);

        var byProvider = await Departure(_providerActorId).HandleAsync(
            new ConfirmResourceDepartureCommand(_commitmentId));
        Assert.True(byProvider.IsSuccess);
        Assert.Equal(CommitmentStatus.DepartureConfirmed, byProvider.Value.Status);
        Assert.Equal("salida_confirmada", byProvider.Value.HumanState);
        Assert.False(byProvider.Value.AlreadyConfirmed);
        var notice = Assert.Single(_events.Published.OfType<ResourceDepartureConfirmed>());
        Assert.Equal(_monitorId, notice.ReportedByActorId);

        // Idempotent: second confirmation changes and notifies nothing.
        var again = await Departure(_providerActorId).HandleAsync(
            new ConfirmResourceDepartureCommand(_commitmentId));
        Assert.True(again.IsSuccess);
        Assert.True(again.Value.AlreadyConfirmed);
        Assert.Single(_events.Published.OfType<ResourceDepartureConfirmed>());
    }

    [Fact]
    public async Task Arrival_OnlyTheReportingMonitor_AndNotifiesProviderOnce()
    {
        await Departure(_providerActorId).HandleAsync(
            new ConfirmResourceDepartureCommand(_commitmentId));

        var byProvider = await Arrival(_providerActorId).HandleAsync(
            new ConfirmResourceArrivalCommand(_commitmentId));
        Assert.True(byProvider.IsFailure);

        var byMonitor = await Arrival(_monitorId).HandleAsync(
            new ConfirmResourceArrivalCommand(_commitmentId));
        Assert.True(byMonitor.IsSuccess);
        Assert.Equal(CommitmentStatus.ArrivalConfirmed, byMonitor.Value.Status);
        Assert.Equal("llegada_confirmada", byMonitor.Value.HumanState);
        var notice = Assert.Single(_events.Published.OfType<ResourceArrivalConfirmed>());
        Assert.Equal(_providerActorId, notice.ProviderActorId);

        var again = await Arrival(_monitorId).HandleAsync(
            new ConfirmResourceArrivalCommand(_commitmentId));
        Assert.True(again.IsSuccess);
        Assert.True(again.Value.AlreadyConfirmed);
        Assert.Single(_events.Published.OfType<ResourceArrivalConfirmed>());
    }

    [Fact]
    public async Task Worker_TurnsConfirmationsIntoInboxNotices()
    {
        var inbox = new FakeInbox();
        var channel = new FakeChannel();
        await IntegrationEventHandler.HandleAsync(
            new ResourceDepartureConfirmed(Guid.NewGuid(), Now, _commitmentId, _caseId,
                Guid.NewGuid(), _monitorId, "Benimaclet", _providerActorId),
            inbox, channel, _clock, Options.Create(new WorkerOptions()),
            NullLogger<ResourceDepartureConfirmed>.Instance, CancellationToken.None);
        await IntegrationEventHandler.HandleAsync(
            new ResourceArrivalConfirmed(Guid.NewGuid(), Now, _commitmentId, _caseId,
                Guid.NewGuid(), _monitorId, "Benimaclet", _providerActorId),
            inbox, channel, _clock, Options.Create(new WorkerOptions()),
            NullLogger<ResourceArrivalConfirmed>.Instance, CancellationToken.None);

        Assert.Equal(2, channel.Notices.Count);
        Assert.Equal(_monitorId, channel.Notices[0].RecipientActorId);
        Assert.Equal(NotificationKind.ResourceDepartureConfirmed, channel.Notices[0].Kind);
        Assert.Contains("Salida confirmada", channel.Notices[0].Summary);
        Assert.Equal(_providerActorId, channel.Notices[1].RecipientActorId);
        Assert.Equal(NotificationKind.ResourceArrivalConfirmed, channel.Notices[1].Kind);
        Assert.Contains("Llegada confirmada", channel.Notices[1].Summary);
    }

    [Fact]
    public async Task Console_VisibleWhileTravelling_AndOneDayAfterArrival_ThenGone()
    {
        await Departure(_providerActorId).HandleAsync(
            new ConfirmResourceDepartureCommand(_commitmentId));

        var travelling = await Incidents(_monitorId).HandleAsync(new ListMyIncidentsQuery());
        Assert.True(travelling.IsSuccess);
        var card = Assert.Single(travelling.Value.AwaitingConfirmation);
        Assert.Equal("por_confirmar", card.Section);
        var resource = Assert.Single(card.Resources);
        Assert.Equal("salida_confirmada", resource.HumanState);
        Assert.True(resource.AwaitingMyConfirmation);

        await Arrival(_monitorId).HandleAsync(
            new ConfirmResourceArrivalCommand(_commitmentId));

        _clock.UtcNow = Now.AddHours(23);
        var withinDay = await Incidents(_monitorId).HandleAsync(new ListMyIncidentsQuery());
        Assert.Single(withinDay.Value.AwaitingConfirmation);
        Assert.Equal(Now.AddDays(1),
            withinDay.Value.AwaitingConfirmation[0].VisibleUntil);

        _clock.UtcNow = Now.AddHours(25);
        var afterDay = await Incidents(_monitorId).HandleAsync(new ListMyIncidentsQuery());
        Assert.Empty(afterDay.Value.Active);
        Assert.Empty(afterDay.Value.AwaitingConfirmation);
    }

    private sealed class FakeInbox : IInboxStore
    {
        public Task<InboxClaimResult> ClaimAsync(Guid eventId, string eventType,
            DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken = default) =>
            Task.FromResult(new InboxClaimResult(InboxClaimOutcome.Claimed, now));
        public Task<bool> CompleteAsync(Guid eventId, DateTimeOffset claimedAt,
            DateTimeOffset completedAt, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
        public Task ReleaseAsync(Guid eventId, DateTimeOffset claimedAt,
            CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeChannel : INotificationChannel
    {
        public List<ActorNotification> Notices { get; } = [];
        public Task NotifyAsync(ActorNotification notification,
            CancellationToken cancellationToken = default)
        {
            Notices.Add(notification);
            return Task.CompletedTask;
        }
    }
}
