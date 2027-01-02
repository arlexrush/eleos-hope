using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Coordination;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Microsoft.Extensions.Options;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Geographic coverage by ETA waves (Arlex, 2026-12-21): sensible limit,
/// full coverage, nearest viable provider however far.
/// Case point: 39.4699,-0.3763. At 25 km/h, 30 min ≈ 12.5 km.
/// </summary>
public class CoverageWavesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _monitorId = Guid.NewGuid();
    private readonly FakeCareCaseRepository _cases = new();
    private readonly FakeProviderRepository _providers = new();
    private readonly FakeCommitmentRepository _commitments = new();
    private readonly FakeEventPublisher _events = new();
    private readonly FakeClock _clock = new(Now);

    private CoordinateCaseHandler Coordinator() => new(
        _cases, _providers, new FakeActorRepository(), _commitments,
        new FakeUnitOfWork(), _events, _clock,
        new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador, Scopes.CoordinationManage),
        Options.Create(new CoverageOptions()));

    private Guid SeedCase(int blankets)
    {
        var careCase = CareCase.Report(
            _monitorId, GeoPoint.Create(39.4699, -0.3763).Value,
            PublicLocation.Create("Benimaclet").Value, blankets,
            Urgency.Of(UrgencyLevel.High),
            Consent.Unknown(), Now).Value;
        careCase.AddNeed(NeedType.Blanket, blankets);
        _cases.Store[careCase.Id] = careCase;
        return careCase.Id;
    }

    private (Provider Provider, Guid OfferId, Guid ActorId) SeedProvider(
        string name, double lat, int quantity, double radiusKm = 50)
    {
        var actorId = Guid.NewGuid();
        var provider = Provider.Register(actorId, ProviderKind.Church, name).Value;
        var node = provider.AddNode(name,
            ServiceArea.Create(GeoPoint.Create(lat, -0.3763).Value, radiusKm).Value);
        var offer = provider.PublishCapacity(
            node.Id, ResourceType.Blanket, Capacity.Create(quantity).Value,
            new Schedule(TimeWindow.Create(Now.AddHours(-1), Now.AddHours(12)).Value),
            Now, Now.AddHours(12));
        _providers.Store[provider.Id] = provider;
        return (provider, offer.Id, actorId);
    }

    [Fact]
    public async Task InitialWave_ProposesOnlyNearestEnoughToCover()
    {
        var caseId = SeedCase(blankets: 2);
        var near = SeedProvider("Near", 39.4700, quantity: 2);
        SeedProvider("AlsoNear", 39.4800, quantity: 5);
        SeedProvider("Far", 40.0000, quantity: 5, radiusKm: 200);

        var result = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));

        Assert.True(result.IsSuccess);
        var proposed = Assert.Single(result.Value.ProposedCommitmentIds);
        Assert.Equal(near.Provider.Id, _commitments.Store[proposed].ProviderId);
        Assert.Equal("searching_near", result.Value.Coverage.State);
        Assert.Equal(30, result.Value.Coverage.WaveEtaThresholdMinutes);
        Assert.Single(_events.Published.OfType<CommitmentProposed>());
        // Response window is the wave deadline.
        Assert.Equal(Now.AddMinutes(15), _commitments.Store[proposed].ExpiresAt);
    }

    [Fact]
    public async Task Decline_EntersNextWaveAutomatically()
    {
        var caseId = SeedCase(blankets: 2);
        var near = SeedProvider("Near", 39.4700, quantity: 2);
        // ~14.5 km: ETA ~35 min, outside the first 30-minute wave.
        var mid = SeedProvider("Mid", 39.6000, quantity: 2);

        var first = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));
        var firstId = Assert.Single(first.Value.ProposedCommitmentIds);
        Assert.Equal(near.Provider.Id, _commitments.Store[firstId].ProviderId);

        var decline = new DeclineInvitationHandler(
            _cases, _commitments, _providers, new FakeUnitOfWork(), _events, _clock,
            new FakeCurrentActor(near.ActorId, ActorRole.Provider, Scopes.CommitmentsRespond));
        Assert.True((await decline.HandleAsync(new DeclineInvitationCommand(firstId))).IsSuccess);

        var second = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));

        var secondId = Assert.Single(second.Value.ProposedCommitmentIds);
        Assert.Equal(mid.Provider.Id, _commitments.Store[secondId].ProviderId);
        Assert.Equal("expanding_search", second.Value.Coverage.State);
        Assert.Equal(45, second.Value.Coverage.WaveEtaThresholdMinutes);
    }

    [Fact]
    public async Task Expiry_EntersNextWaveAutomatically()
    {
        var caseId = SeedCase(blankets: 1);
        var near = SeedProvider("Near", 39.4700, quantity: 1);
        var mid = SeedProvider("Mid", 39.6000, quantity: 1);

        var first = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));
        var firstId = Assert.Single(first.Value.ProposedCommitmentIds);

        _clock.UtcNow = Now.AddMinutes(16);
        var expire = new ExpireCommitmentsHandler(
            _commitments, _providers, new FakeUnitOfWork(), _events, _clock);
        var expired = await expire.HandleAsync(new ExpireCommitmentsCommand());
        Assert.Equal(1, expired.Value.Expired);
        Assert.Equal(CommitmentStatus.Expired, _commitments.Store[firstId].Status);
        Assert.Equal(1, near.Provider.CapacityOffers.First().Capacity.Available);

        var second = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));
        var secondId = Assert.Single(second.Value.ProposedCommitmentIds);
        Assert.Equal(mid.Provider.Id, _commitments.Store[secondId].ProviderId);
    }

    /// <summary>
    /// Real failure 2026-12-30: Benimàmet case needing 1, the only
    /// viable offer (Food x5, still active) proposed once and expired
    /// unanswered; the sweep then left the case in no_providers
    /// forever because every attempted offer was excluded for good.
    /// Silence is not a no: with no untried viable offer left, the
    /// next wave re-proposes the same offer with a fresh response
    /// window and a new provider notice, and a pending re-proposal is
    /// never duplicated by later sweeps.
    /// </summary>
    [Fact]
    public async Task Expiry_OnlyViableProvider_ReproposedInNextWaveWithNewWindowAndNotice()
    {
        var caseId = SeedCase(blankets: 1);
        var only = SeedProvider("Only", 39.4700, quantity: 5);

        var first = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));
        var firstId = Assert.Single(first.Value.ProposedCommitmentIds);
        Assert.Equal(only.Provider.Id, _commitments.Store[firstId].ProviderId);

        _clock.UtcNow = Now.AddMinutes(16);
        var expire = new ExpireCommitmentsHandler(
            _commitments, _providers, new FakeUnitOfWork(), _events, _clock);
        Assert.Equal(1, (await expire.HandleAsync(new ExpireCommitmentsCommand())).Value.Expired);
        Assert.Equal(CommitmentStatus.Expired, _commitments.Store[firstId].Status);
        Assert.Equal(5, only.Provider.CapacityOffers.First().Capacity.Available);

        // Before the sweep runs, the status is honest: not stranded
        // in no_providers, and nothing re-proposed yet.
        var before = await new GetCaseStatusHandler(
                _cases, _commitments, _providers, new FakeActorRepository(), _clock,
                new FakeCurrentActor(_monitorId, ActorRole.Monitor, Scopes.CasesReadOwn),
                Options.Create(new CoverageOptions()))
            .HandleAsync(new GetCaseStatusQuery(caseId));
        Assert.True(before.IsSuccess);
        Assert.NotEqual("no_providers", before.Value.Coverage.State);
        Assert.Equal(0, before.Value.Coverage.ProposedCount);
        Assert.Contains("expiró sin respuesta", before.Value.Coverage.Message);
        Assert.DoesNotContain("volvió a avisar", before.Value.Coverage.Message);

        var sweep = await Coordinator().HandleActiveCasesAsync();

        Assert.True(sweep.IsSuccess);
        Assert.Equal(1, sweep.Value);
        var second = Assert.Single(_commitments.Store.Values,
            c => c.Status == CommitmentStatus.Proposed);
        Assert.NotEqual(firstId, second.Id);
        Assert.Equal(only.Provider.Id, second.ProviderId);
        Assert.Equal(1, second.ReservedQuantity);
        // Fresh response window from the re-proposal, not the old one.
        Assert.Equal(_clock.UtcNow.AddMinutes(15), second.ExpiresAt);
        Assert.Equal(4, only.Provider.CapacityOffers.First().Capacity.Available);
        // A new commitment means a new notice for the provider; the
        // inbox dedupes by commitment, so this one is not swallowed.
        var notices = _events.Published.OfType<CommitmentProposed>().ToList();
        Assert.Equal(2, notices.Count);
        Assert.Equal(second.Id, notices[1].CommitmentId);
        Assert.Equal(only.ActorId, notices[1].ProviderActorId);

        var after = await new GetCaseStatusHandler(
                _cases, _commitments, _providers, new FakeActorRepository(), _clock,
                new FakeCurrentActor(_monitorId, ActorRole.Monitor, Scopes.CasesReadOwn),
                Options.Create(new CoverageOptions()))
            .HandleAsync(new GetCaseStatusQuery(caseId));
        Assert.True(after.IsSuccess);
        Assert.Equal("waiting_wave", after.Value.Coverage.State);
        Assert.Equal(1, after.Value.Coverage.ProposedCount);

        // Cadence: while the re-proposal is pending, later sweeps
        // never duplicate it or re-notify the provider.
        var again = await Coordinator().HandleActiveCasesAsync();
        Assert.True(again.IsSuccess);
        Assert.Equal(0, again.Value);
        Assert.Equal(2, _commitments.Store.Count);
        Assert.Equal(2, _events.Published.OfType<CommitmentProposed>().Count());
    }

    /// <summary>
    /// An explicit decline is a no, unlike expiry: the same offer is
    /// never re-proposed for the case, and the state says honestly
    /// why nobody is being asked instead of claiming no viable
    /// provider exists.
    /// </summary>
    [Fact]
    public async Task Decline_OnlyViableProvider_NeverReproposed_AndStateSaysWhy()
    {
        var caseId = SeedCase(blankets: 1);
        var only = SeedProvider("Only", 39.4700, quantity: 5);

        var first = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));
        var firstId = Assert.Single(first.Value.ProposedCommitmentIds);

        var decline = new DeclineInvitationHandler(
            _cases, _commitments, _providers, new FakeUnitOfWork(), _events, _clock,
            new FakeCurrentActor(only.ActorId, ActorRole.Provider, Scopes.CommitmentsRespond));
        Assert.True((await decline.HandleAsync(new DeclineInvitationCommand(firstId))).IsSuccess);

        var sweep = await Coordinator().HandleActiveCasesAsync();

        Assert.True(sweep.IsSuccess);
        Assert.Equal(0, sweep.Value);
        Assert.Single(_commitments.Store);
        Assert.Single(_events.Published.OfType<CommitmentProposed>());

        var status = await new GetCaseStatusHandler(
                _cases, _commitments, _providers, new FakeActorRepository(), _clock,
                new FakeCurrentActor(_monitorId, ActorRole.Monitor, Scopes.CasesReadOwn),
                Options.Create(new CoverageOptions()))
            .HandleAsync(new GetCaseStatusQuery(caseId));
        Assert.True(status.IsSuccess);
        Assert.Equal("no_providers", status.Value.Coverage.State);
        Assert.Contains("ya la rechazaron", status.Value.Coverage.Message);
    }

    [Fact]
    public async Task OnlyFarProvider_FullCoverageProposesNearestViable()
    {
        var caseId = SeedCase(blankets: 1);
        // ~59 km: ETA ~142 min, beyond every wave ceiling.
        var far = SeedProvider("Far", 40.0000, quantity: 1, radiusKm: 200);

        var result = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));

        var proposed = Assert.Single(result.Value.ProposedCommitmentIds);
        Assert.Equal(far.Provider.Id, _commitments.Store[proposed].ProviderId);
        Assert.Equal("nearest_provider", result.Value.Coverage.State);
        Assert.True(result.Value.Coverage.NearestEtaMinutes > 120);
        Assert.Contains("más cercano", result.Value.Coverage.Message);
    }

    [Fact]
    public async Task NoProviders_ClearState_AndRetryWhenCapacityAppears()
    {
        var caseId = SeedCase(blankets: 1);

        var result = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value.ProposedCommitmentIds);
        Assert.Equal("no_providers", result.Value.Coverage.State);
        Assert.Contains("seguir", result.Value.Coverage.Message);

        // The monitor reads the same human state, nothing invented.
        var status = await new GetCaseStatusHandler(
                _cases, _commitments, _providers, new FakeActorRepository(), _clock,
                new FakeCurrentActor(_monitorId, ActorRole.Monitor, Scopes.CasesReadOwn),
                Options.Create(new CoverageOptions()))
            .HandleAsync(new GetCaseStatusQuery(caseId));
        Assert.True(status.IsSuccess);
        Assert.Equal("no_providers", status.Value.Coverage.State);

        SeedProvider("Late", 39.4700, quantity: 1);
        var retry = await Coordinator().HandleActiveCasesAsync();
        Assert.True(retry.IsSuccess);
        Assert.Equal(1, retry.Value);
        Assert.Single(_commitments.Store.Values,
            c => c.Status == CommitmentStatus.Proposed);
    }

    [Fact]
    public async Task PartialNearWave_WaitsThenExpandsForRemainderAfterAccept()
    {
        var caseId = SeedCase(blankets: 4);
        var near = SeedProvider("Near", 39.4700, quantity: 2);
        var mid = SeedProvider("Mid", 39.6000, quantity: 4);

        var first = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));
        var firstId = Assert.Single(first.Value.ProposedCommitmentIds);
        Assert.Equal(near.Provider.Id, _commitments.Store[firstId].ProviderId);
        Assert.Equal(2, _commitments.Store[firstId].ReservedQuantity);

        // While the wave is pending, far providers are not notified yet.
        var waiting = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));
        Assert.Empty(waiting.Value.ProposedCommitmentIds);
        Assert.Equal("waiting_wave", waiting.Value.Coverage.State);

        var accept = new AcceptCommitmentHandler(
            _cases, _commitments, _providers, new FakeUnitOfWork(), _events, _clock,
            new FakeCurrentActor(near.ActorId, ActorRole.Provider, Scopes.CommitmentsRespond));
        Assert.True((await accept.HandleAsync(new AcceptCommitmentCommand(firstId))).IsSuccess);

        var expanded = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));
        var secondId = Assert.Single(expanded.Value.ProposedCommitmentIds);
        Assert.Equal(mid.Provider.Id, _commitments.Store[secondId].ProviderId);
        Assert.Equal(2, _commitments.Store[secondId].ReservedQuantity);
    }

    [Fact]
    public async Task OutsideDeclaredServiceArea_IsNotViable()
    {
        var caseId = SeedCase(blankets: 1);
        // Provider 59 km away declaring only a 10 km service area: its
        // own limit excludes it, however far the wave expands.
        SeedProvider("FarSmallArea", 40.0000, quantity: 1, radiusKm: 10);

        var result = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));

        Assert.Empty(result.Value.ProposedCommitmentIds);
        Assert.Equal("no_providers", result.Value.Coverage.State);
    }

    /// <summary>
    /// Real failure 2026-12-30: case in Benimàmet needing 1, viable
    /// offer of 5 nearby, yet no commitment and no provider notice —
    /// while get_case_status claimed searching_near with proposedCount
    /// 1. The read model counted the wave that would be proposed as
    /// already notified, masking that coordination never ran. Status
    /// must say nothing was proposed yet, and the recovery sweep
    /// (HandleActiveCasesAsync, run periodically by the Worker) must
    /// create the commitment and the provider notification event.
    /// </summary>
    [Fact]
    public async Task StatusBeforeCoordination_NeverClaimsProposalSent_AndSweepRecovers()
    {
        var caseId = SeedCase(blankets: 1);
        var provider = SeedProvider("Son", 39.4700, quantity: 5);

        var status = await new GetCaseStatusHandler(
                _cases, _commitments, _providers, new FakeActorRepository(), _clock,
                new FakeCurrentActor(_monitorId, ActorRole.Monitor, Scopes.CasesReadOwn),
                Options.Create(new CoverageOptions()))
            .HandleAsync(new GetCaseStatusQuery(caseId));

        Assert.True(status.IsSuccess);
        Assert.Equal("searching_near", status.Value.Coverage.State);
        Assert.Equal(0, status.Value.Coverage.ProposedCount);
        Assert.DoesNotContain("avisó", status.Value.Coverage.Message);
        Assert.Contains("pendiente de envío", status.Value.Coverage.Message);
        Assert.Empty(_commitments.Store);
        Assert.Empty(_events.Published.OfType<CommitmentProposed>());

        // The Worker's periodic recovery sweep proposes what the lost
        // event missed: commitment on record plus provider notice.
        var sweep = await Coordinator().HandleActiveCasesAsync();

        Assert.True(sweep.IsSuccess);
        Assert.Equal(1, sweep.Value);
        var commitment = Assert.Single(_commitments.Store.Values);
        Assert.Equal(provider.Provider.Id, commitment.ProviderId);
        Assert.Equal(CommitmentStatus.Proposed, commitment.Status);
        Assert.Equal(1, commitment.ReservedQuantity);
        var notice = Assert.Single(_events.Published.OfType<CommitmentProposed>());
        Assert.Equal(provider.ActorId, notice.ProviderActorId);
        Assert.Equal(commitment.Id, notice.CommitmentId);

        // Now the status counts the real pending proposal.
        var after = await new GetCaseStatusHandler(
                _cases, _commitments, _providers, new FakeActorRepository(), _clock,
                new FakeCurrentActor(_monitorId, ActorRole.Monitor, Scopes.CasesReadOwn),
                Options.Create(new CoverageOptions()))
            .HandleAsync(new GetCaseStatusQuery(caseId));
        Assert.True(after.IsSuccess);
        Assert.Equal("waiting_wave", after.Value.Coverage.State);
        Assert.Equal(1, after.Value.Coverage.ProposedCount);
    }
}
