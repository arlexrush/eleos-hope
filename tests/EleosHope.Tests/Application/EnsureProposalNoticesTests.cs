using EleosHope.Application.Features.Notifications;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Notifications.Aggregates;
using EleosHope.Domain.Notifications.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Recovery for the real failure of 2026-12-30: commitment proposed and
/// visible in the provider's incidents, but no notice in their inbox
/// (the proposal event dead-lettered). The sweep re-emits the event
/// exactly once per missing notice; with the notice present it is a
/// no-op, so running it every tick can never duplicate a notice.
/// </summary>
public class EnsureProposalNoticesTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 12, 30, 0, 1, 0, TimeSpan.Zero);
    private readonly FakeCareCaseRepository _cases = new();
    private readonly FakeProviderRepository _providers = new();
    private readonly FakeCommitmentRepository _commitments = new();
    private readonly FakeNotificationInbox _inbox = new();
    private readonly FakeEventPublisher _events = new();
    private readonly Guid _providerActorId = Guid.NewGuid();

    private EnsureProposalNoticesHandler Handler() => new(
        _commitments, _providers, _cases, _inbox, _events,
        new FakeUnitOfWork(), new FakeClock(Now));

    private Commitment SeedProposedCommitment()
    {
        var careCase = CareCase.Report(
            Guid.NewGuid(), GeoPoint.Create(39.5027, -0.4186).Value,
            PublicLocation.Create("Benimàmet").Value, 1,
            Urgency.Of(UrgencyLevel.High), Consent.Unknown(), Now).Value;
        careCase.AddNeed(NeedType.Food, 1);
        _cases.Store[careCase.Id] = careCase;

        var provider = Provider.Register(
            _providerActorId, ProviderKind.Church, "Ensupresencia").Value;
        var node = provider.AddNode("Ensupresencia",
            ServiceArea.Create(GeoPoint.Create(39.47, -0.38).Value, 10).Value);
        var offer = provider.PublishCapacity(
            node.Id, ResourceType.Food, Capacity.Create(5).Value,
            new Schedule(TimeWindow.Create(Now.AddHours(-1), Now.AddHours(23)).Value),
            Now, Now.AddHours(23));
        _providers.Store[provider.Id] = provider;

        var commitment = Commitment.Propose(
            careCase.Id, provider.Id, offer.Id, 1, Now.AddMinutes(15));
        commitment.AddLeg(_providerActorId,
            "Llevar 1 × Food a Benimàmet (llegada estimada, no prometida).",
            Now.AddMinutes(32));
        _commitments.Store[commitment.Id] = commitment;
        return commitment;
    }

    [Fact]
    public async Task ProposedWithoutNotice_ReemitsProposalWithCaseZoneResourceAndExpiry()
    {
        var commitment = SeedProposedCommitment();

        var recovered = await Handler().HandleAsync();

        Assert.Equal(1, recovered);
        var proposal = Assert.Single(_events.Published.OfType<CommitmentProposed>());
        Assert.Equal(commitment.Id, proposal.CommitmentId);
        Assert.Equal(commitment.CaseId, proposal.CaseId);
        Assert.Equal(_providerActorId, proposal.ProviderActorId);
        Assert.Equal("Benimàmet", proposal.PublicArea);
        Assert.Equal("Food", proposal.Resource);
        Assert.Equal(Now.AddMinutes(15), proposal.ExpiresAt);
    }

    [Fact]
    public async Task NoticeAlreadyInInbox_NeverReemits()
    {
        var commitment = SeedProposedCommitment();
        await _inbox.AddAsync(ActorNotification.Create(
            _providerActorId, NotificationKind.CommitmentProposed,
            Guid.NewGuid(), commitment.CaseId, commitment.Id, "Benimàmet",
            "Eleos te propone un compromiso en Benimàmet.", null, 1,
            Now, commitment.ExpiresAt));

        Assert.Equal(0, await Handler().HandleAsync());
        Assert.Empty(_events.Published);
    }
}
