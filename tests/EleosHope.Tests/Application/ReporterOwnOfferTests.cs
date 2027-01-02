using EleosHope.Application.Abstractions;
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
/// Every monitor is a provider by default (Arlex, 2026-12-26): if the
/// reporting monitor published a compatible offer, Eleos asks expressly
/// —once per incident and need, never per wave— whether they want to
/// use it in the incident they reported, in parallel with the coverage
/// waves. Explicit yes only, never auto-assigned; declining never
/// penalises the reporter or the search.
/// </summary>
public class ReporterOwnOfferTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 11, 0, 0, TimeSpan.Zero);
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
        string name, double lat, int quantity, Guid? actorId = null)
    {
        var owner = actorId ?? Guid.NewGuid();
        var provider = Provider.Register(owner, ProviderKind.Person, name).Value;
        var node = provider.AddNode(name,
            ServiceArea.Create(GeoPoint.Create(lat, -0.3763).Value, 50).Value);
        var offer = provider.PublishCapacity(
            node.Id, ResourceType.Blanket, Capacity.Create(quantity).Value,
            new Schedule(TimeWindow.Create(Now.AddHours(-1), Now.AddHours(12)).Value),
            Now, Now.AddHours(12));
        _providers.Store[provider.Id] = provider;
        return (provider, offer.Id, owner);
    }

    private IReadOnlyList<CommitmentProposed> Proposals() =>
        _events.Published.OfType<CommitmentProposed>().ToList();

    [Fact]
    public async Task ReporterWithCompatibleOffer_AskedExpressly_AndWaveRunsInParallel()
    {
        var caseId = SeedCase(blankets: 3);
        var reporter = SeedProvider("Monitor", 39.4700, quantity: 1, actorId: _monitorId);
        var near = SeedProvider("Near", 39.4700, quantity: 5);

        var result = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));

        Assert.True(result.IsSuccess);
        // Both in the same run: the express question and the wave for
        // the remainder. Help never waits for the reporter.
        Assert.Equal(2, result.Value.ProposedCommitmentIds.Count);
        var own = Assert.Single(Proposals(), p => p.ReporterOwnOffer);
        Assert.Equal(_monitorId, own.ProviderActorId);
        Assert.Equal(reporter.Provider.Id, own.ProviderId);
        Assert.Equal(1, own.ReservedQuantity);
        var wave = Assert.Single(Proposals(), p => !p.ReporterOwnOffer);
        Assert.Equal(near.Provider.Id, wave.ProviderId);
        Assert.Equal(2, wave.ReservedQuantity);
        // Asked, never auto-assigned: still Proposed until explicit yes.
        Assert.All(_commitments.Store.Values,
            c => Assert.Equal(CommitmentStatus.Proposed, c.Status));
        Assert.Contains("preguntó", result.Value.Coverage.Message);
    }

    [Fact]
    public async Task AskedOncePerIncident_NeverAgainAcrossWaves()
    {
        var caseId = SeedCase(blankets: 2);
        // The reporter even has a second compatible offer: still one ask.
        var reporter = SeedProvider("Monitor", 39.4700, quantity: 1, actorId: _monitorId);
        SeedProvider("MonitorOtraOferta", 39.4700, quantity: 1, actorId: _monitorId);
        var near = SeedProvider("Near", 39.4700, quantity: 1);
        var mid = SeedProvider("Mid", 39.6000, quantity: 2);

        var first = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));
        Assert.Equal(2, first.Value.ProposedCommitmentIds.Count);

        // Re-running while both are pending duplicates nothing.
        var again = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));
        Assert.Empty(again.Value.ProposedCommitmentIds);

        // Reporter declines; the wave provider declines too, so the
        // search expands to the next wave — without asking again.
        var ownId = Proposals().Single(p => p.ReporterOwnOffer).CommitmentId;
        var waveId = Proposals().Single(p => !p.ReporterOwnOffer).CommitmentId;
        await Decline(ownId, _monitorId);
        await Decline(waveId, near.ActorId);

        var expanded = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));

        var expandedId = Assert.Single(expanded.Value.ProposedCommitmentIds);
        Assert.Equal(mid.Provider.Id, _commitments.Store[expandedId].ProviderId);
        Assert.Single(Proposals(), p => p.ReporterOwnOffer);
        Assert.Equal(reporter.Provider.Id,
            Proposals().Single(p => p.ReporterOwnOffer).ProviderId);
    }

    [Fact]
    public async Task ReporterAccepts_CoversThatPart_WavesOnlyForTheRest()
    {
        var caseId = SeedCase(blankets: 3);
        SeedProvider("Monitor", 39.4700, quantity: 1, actorId: _monitorId);
        var near = SeedProvider("Near", 39.4700, quantity: 5);

        await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));
        var ownId = Proposals().Single(p => p.ReporterOwnOffer).CommitmentId;
        var waveId = Proposals().Single(p => !p.ReporterOwnOffer).CommitmentId;

        var accept = new AcceptCommitmentHandler(
            _cases, _commitments, _providers, new FakeUnitOfWork(), _events, _clock,
            new FakeCurrentActor(_monitorId, ActorRole.Provider, Scopes.CommitmentsRespond));
        Assert.True((await accept.HandleAsync(new AcceptCommitmentCommand(ownId))).IsSuccess);

        // The reporter's part is covered; no new proposal beyond the
        // wave already covering the remaining two.
        var after = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));
        Assert.Empty(after.Value.ProposedCommitmentIds);
        Assert.Equal(2, _commitments.Store[waveId].ReservedQuantity);
        Assert.Equal(near.Provider.Id, _commitments.Store[waveId].ProviderId);
    }

    [Fact]
    public async Task ReporterDeclines_SearchContinuesWithoutPenalty()
    {
        var caseId = SeedCase(blankets: 2);
        SeedProvider("Monitor", 39.4700, quantity: 2, actorId: _monitorId);
        var near = SeedProvider("Near", 39.4700, quantity: 2);

        var first = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));
        var ownId = Assert.Single(first.Value.ProposedCommitmentIds);
        Assert.Equal("reporter_asked", first.Value.Coverage.State);

        await Decline(ownId, _monitorId);

        // Full need back to the waves, first ceiling intact: declining
        // neither advances the wave nor penalises the reporter.
        var second = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));
        var waveId = Assert.Single(second.Value.ProposedCommitmentIds);
        Assert.Equal(near.Provider.Id, _commitments.Store[waveId].ProviderId);
        Assert.Equal(2, _commitments.Store[waveId].ReservedQuantity);
        Assert.Equal(30, second.Value.Coverage.WaveEtaThresholdMinutes);
        Assert.Single(Proposals(), p => p.ReporterOwnOffer);
    }

    [Fact]
    public async Task ReporterWithoutOffer_IsJustAnotherCaseForTheWaves()
    {
        var caseId = SeedCase(blankets: 1);
        SeedProvider("Near", 39.4700, quantity: 1);

        var result = await Coordinator().HandleAsync(new CoordinateCaseCommand(caseId));

        Assert.Single(result.Value.ProposedCommitmentIds);
        Assert.DoesNotContain(Proposals(), p => p.ReporterOwnOffer);
    }

    private async Task Decline(Guid commitmentId, Guid actorId)
    {
        var decline = new DeclineInvitationHandler(
            _cases, _commitments, _providers, new FakeUnitOfWork(), _events, _clock,
            new FakeCurrentActor(actorId, ActorRole.Provider, Scopes.CommitmentsRespond));
        Assert.True((await decline.HandleAsync(
            new DeclineInvitationCommand(commitmentId))).IsSuccess);
    }
}
