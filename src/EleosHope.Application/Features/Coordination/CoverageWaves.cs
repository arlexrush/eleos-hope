using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Entities;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Microsoft.Extensions.Options;

namespace EleosHope.Application.Features.Coordination;

/// <summary>
/// Geographic coverage by ETA waves (Arlex, 2026-12-21): a sensible limit
/// so help arrives as fast as possible, with full coverage — no incident
/// is left without a chance to reach a provider; when nobody is near,
/// the nearest viable provider is sought, however far. Values come from
/// the environment file (Coverage__* in compose, COVERAGE_* in .env);
/// defaults are the agreed starting point, tuned later from real use.
/// </summary>
public sealed class CoverageOptions
{
    /// <summary>
    /// Wave ceilings in estimated minutes of arrival, nearest first.
    /// Beyond the last ceiling there is no cap: the nearest viable
    /// providers are proposed until the need is covered.
    /// </summary>
    public string WaveEtaThresholdsMinutesCsv { get; set; } = "30,45,60,90,120";

    /// <summary>
    /// How long a proposed provider has to answer before the commitment
    /// expires and the next wave enters automatically.
    /// </summary>
    public int ResponseWindowMinutes { get; set; } = 15;

    public IReadOnlyList<int> WaveThresholds()
    {
        var parsed = (WaveEtaThresholdsMinutesCsv ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => int.TryParse(part, out var minutes) ? minutes : 0)
            .Where(minutes => minutes > 0)
            .Distinct()
            .OrderBy(minutes => minutes)
            .ToList();
        return parsed.Count > 0 ? parsed : [30, 45, 60, 90, 120];
    }

    public int ResponseWindow() => Math.Clamp(ResponseWindowMinutes, 1, 24 * 60);
}

/// <summary>Need type to the capacity resource that covers it.</summary>
public static class NeedResourceMap
{
    public static ResourceType ResourceFor(NeedType need) => need switch
    {
        NeedType.Hygiene => ResourceType.HygieneKit,
        NeedType.Shelter => ResourceType.ShelterPlace,
        _ => Enum.Parse<ResourceType>(need.ToString())
    };
}

/// <summary>
/// Human coverage state for the monitor at the scene. State is one of
/// covered | reporter_asked | searching_near | expanding_search |
/// waiting_wave | nearest_provider | no_providers. Message is ready to relay in
/// Spanish; ETA figures are estimates, never promises, and unknown
/// positions stay unknown.
/// </summary>
public sealed record CoverageState(
    string State,
    string Message,
    int? WaveEtaThresholdMinutes,
    int? NearestEtaMinutes,
    int ProposedCount,
    int RemainingQuantity);

public sealed record NeedCoverageState(
    NeedType Need,
    ResourceType Resource,
    int RemainingQuantity,
    CoverageState Coverage);

public sealed record CoordinateCaseCommand(Guid CaseId);

public sealed record CoordinateCaseResponse(
    Guid CaseId,
    IReadOnlyList<Guid> ProposedCommitmentIds,
    CoverageState Coverage,
    IReadOnlyList<NeedCoverageState> Needs);

/// <summary>One viable offer for a need, ordered by estimated arrival.</summary>
internal sealed record CoverageCandidate(
    Provider Provider,
    CapacityOffer Offer,
    double? DistanceKm,
    int? EtaMinutes);

/// <summary>Per-need assessment shared by coordination and case status.</summary>
internal sealed record NeedAssessment(
    NeedType Need,
    ResourceType Resource,
    int RemainingQuantity,
    int PendingQuantity,
    int? ThresholdMinutes,
    IReadOnlyList<CoverageCandidate> Candidates,
    // The reporting monitor's own compatible offer, asked expressly
    // and in parallel with the waves (Arlex, 2026-12-26). Candidates
    // never contains it, so it can never be proposed twice.
    CoverageCandidate? ReporterCandidate = null,
    int ReporterPendingQuantity = 0,
    // Real pending proposals on record, so read models count what was
    // actually proposed, never the wave that would be proposed.
    int PendingCount = 0,
    int ReporterPendingCount = 0,
    // Candidates are offers whose earlier proposal expired unanswered,
    // offered again only because no untried viable offer remains.
    bool CandidatesAreExpiredRetries = false,
    // A viable offer exists but its provider explicitly declined this
    // need, so the honest state can say why nobody is being asked.
    bool HasDeclinedViableOffers = false,
    // Wanted quantity already met by accepted commitments or resources
    // at the scene, without counting pending proposals: only then is
    // the need "covered". A pending proposal that would cover it is
    // waiting_wave, never covered (nobody has accepted yet).
    bool CoveredByAcceptedOrScene = false,
    // A viable offer exists nearby but its provider does not attend
    // this incident's layers or territory (ontology Slice 4): the
    // honest state says so instead of claiming nobody exists, and
    // Eleos never notifies who does not correspond.
    bool HasLayerOrTerritoryIneligibleOffers = false);

/// <summary>
/// Pure wave arithmetic: ordering, wave selection and threshold
/// progression. Kept separate from the handler so the rules Arlex agreed
/// are testable without repositories.
/// </summary>
internal static class CoveragePlanner
{
    /// <summary>Nearest estimated arrival first; unknown position last, never invented.</summary>
    public static IReadOnlyList<CoverageCandidate> Order(IEnumerable<CoverageCandidate> candidates) =>
        candidates
            .OrderBy(c => c.EtaMinutes ?? int.MaxValue)
            .ThenBy(c => c.DistanceKm ?? double.MaxValue)
            .ThenByDescending(c => c.Offer.LastConfirmedAt)
            .ToList();

    /// <summary>
    /// The wave ceiling for the next run: each resolved attempt
    /// (declined, expired, or accepted covering only part) advances one
    /// wave, so a near refusal expands to the next ceiling instead of
    /// retrying the same radius. Once every ceiling has been used the
    /// cap disappears (null): full coverage with no ceiling. Selection
    /// is always nearest-first and only enough to cover, so advancing
    /// the ceiling never notifies farther than the need requires.
    /// </summary>
    public static int? NextThreshold(IReadOnlyList<int> thresholds, int resolvedAttempts) =>
        resolvedAttempts < thresholds.Count ? thresholds[resolvedAttempts] : null;

    /// <summary>
    /// Selects one wave: the nearest candidates inside the ceiling, only
    /// enough to cover the remaining quantity — never everybody at once.
    /// If nobody is inside the ceiling, full coverage jumps straight to
    /// the nearest viable candidates beyond it, however far, again only
    /// enough to cover. If the inside-ceiling quantity is partial, only
    /// that wave is proposed; the next wave enters when it resolves
    /// (accept, decline or expiry), so far providers are not notified
    /// while near help may still answer.
    /// </summary>
    public static IReadOnlyList<CoverageCandidate> SelectWave(
        IReadOnlyList<CoverageCandidate> orderedCandidates, int remainingQuantity, int? thresholdMinutes)
    {
        if (remainingQuantity < 1 || orderedCandidates.Count == 0)
            return [];

        var inside = thresholdMinutes is { } ceiling
            ? orderedCandidates.Where(c => c.EtaMinutes is { } eta && eta <= ceiling).ToList()
            : orderedCandidates.ToList();
        var pool = inside.Count > 0 ? inside : orderedCandidates;

        var selected = new List<CoverageCandidate>();
        var covered = 0;
        foreach (var candidate in pool)
        {
            if (covered >= remainingQuantity)
                break;
            selected.Add(candidate);
            covered += candidate.Offer.Capacity.Available;
        }
        return selected;
    }
}

/// <summary>
/// Eleos_Coordinador mobilises a case's remaining needs in ETA waves
/// (Arlex, 2026-12-21). Triggered by the Worker when a case is reported,
/// when a commitment is accepted (partial coverage), declined or expired
/// (next wave), and when new capacity is published for waiting cases.
/// Each run proposes at most one wave per need; a need with a pending
/// proposal waits for that wave to resolve, which also makes redelivery
/// idempotent: a pending offer is never proposed twice for the same
/// case, and an explicitly declined offer is never retried. An offer
/// whose proposal expired unanswered may be proposed again in a later
/// wave with a fresh response window, but only once no untried viable
/// offer remains — the search always expands to new providers first,
/// so nobody silent is re-asked while others have not been asked, and
/// the response window itself is the cadence between re-asks (real
/// failure 2026-12-30: the only viable offer expired unanswered and
/// the case was stranded in no_providers forever).
/// </summary>
public sealed class CoordinateCaseHandler(
    ICareCaseRepository cases,
    IProviderRepository providers,
    IActorRepository actors,
    ICommitmentRepository commitments,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    IClock clock,
    ICurrentActor current,
    IOptions<CoverageOptions> options)
{
    public async Task<Result<CoordinateCaseResponse>> HandleAsync(
        CoordinateCaseCommand command, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CoordinationManage,
            ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<CoordinateCaseResponse>(authorized.Error);

        var careCase = await cases.GetByIdAsync(command.CaseId, cancellationToken);
        if (careCase is null)
            return Result.Failure<CoordinateCaseResponse>(ApplicationErrors.NotFound("Case"));

        var now = clock.UtcNow;
        var allProviders = await providers.ListAsync(cancellationToken);
        var dutyByActor = (await actors.ListOnDutyAsync(now, cancellationToken))
            .ToDictionary(a => a.Id);
        var caseCommitments = await commitments.ListByCaseIdAsync(command.CaseId, cancellationToken);

        var proposedIds = new List<Guid>();
        var needStates = new List<NeedCoverageState>();

        if (careCase.Status != CaseStatus.Closed)
        {
            foreach (var assessment in CoverageAssessment.Assess(
                         careCase, caseCommitments, allProviders, dutyByActor, now, options.Value))
            {
                var state = await CoordinateNeedAsync(
                    careCase, assessment, proposedIds, now, cancellationToken);
                needStates.Add(new NeedCoverageState(
                    assessment.Need, assessment.Resource, assessment.RemainingQuantity, state));
            }
        }

        if (proposedIds.Count > 0)
            await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success(new CoordinateCaseResponse(
            careCase.Id, proposedIds,
            CoverageAssessment.Overall(needStates.Select(n => n.Coverage).ToList()),
            needStates));
    }

    /// <summary>
    /// Coordinates every active case (new capacity published): a case
    /// that found no provider keeps its chance when an offer appears.
    /// </summary>
    public async Task<Result<int>> HandleActiveCasesAsync(
        CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CoordinationManage,
            ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<int>(authorized.Error);

        var proposed = 0;
        foreach (var careCase in await cases.ListActiveAsync(cancellationToken))
        {
            var result = await HandleAsync(new CoordinateCaseCommand(careCase.Id), cancellationToken);
            if (result.IsSuccess)
                proposed += result.Value.ProposedCommitmentIds.Count;
        }
        return Result.Success(proposed);
    }

    private async Task<CoverageState> CoordinateNeedAsync(
        CareCase careCase,
        NeedAssessment assessment,
        List<Guid> proposedIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (assessment.RemainingQuantity < 1)
            return assessment.CoveredByAcceptedOrScene
                ? CoverageAssessment.Covered()
                : assessment.ReporterPendingQuantity > 0
                    ? CoverageAssessment.ReporterAsked(assessment)
                    : assessment.PendingQuantity > 0
                        ? CoverageAssessment.WaitingWave(assessment)
                        : CoverageAssessment.Covered();

        var remaining = assessment.RemainingQuantity;
        var proposedHere = new List<CoverageCandidate>();
        var reporterAsked = false;

        // The reporting monitor is a provider by default (Arlex,
        // 2026-12-26): if they published a compatible offer, Eleos
        // asks expressly whether they want to use it in the incident
        // they reported. The question runs in parallel with the
        // waves below for the rest of the need — help never waits
        // for the reporter, and their explicit yes is required,
        // never an auto-assignment.
        if (assessment.ReporterCandidate is { } reporter)
        {
            var quantity = Math.Min(reporter.Offer.Capacity.Available, remaining);
            if (await ProposeAsync(careCase, reporter, quantity, reporterOwnOffer: true,
                    proposedIds, now, cancellationToken))
            {
                reporterAsked = true;
                proposedHere.Add(reporter);
                remaining -= quantity;
            }
        }

        if (remaining < 1)
            return CoverageAssessment.ReporterAsked(assessment, proposedHere.Count);
        if (assessment.PendingQuantity > 0)
            return reporterAsked
                ? CoverageAssessment.ReporterAsked(assessment, proposedHere.Count)
                : CoverageAssessment.WaitingWave(assessment);
        if (assessment.Candidates.Count == 0)
            return reporterAsked
                ? CoverageAssessment.ReporterAsked(assessment, proposedHere.Count)
                : CoverageAssessment.NoProviders(assessment);

        var wave = CoveragePlanner.SelectWave(
            assessment.Candidates, remaining, assessment.ThresholdMinutes);
        var waveProposed = new List<CoverageCandidate>();

        foreach (var candidate in wave)
        {
            if (remaining < 1)
                break;
            var quantity = Math.Min(candidate.Offer.Capacity.Available, remaining);
            if (!await ProposeAsync(careCase, candidate, quantity, reporterOwnOffer: false,
                    proposedIds, now, cancellationToken))
                continue; // Raced with another reservation; next candidate/wave covers it.
            waveProposed.Add(candidate);
            remaining -= quantity;
        }

        if (waveProposed.Count == 0)
            return reporterAsked
                ? CoverageAssessment.ReporterAsked(assessment, proposedHere.Count)
                : CoverageAssessment.NoProviders(assessment);
        var state = CoverageAssessment.Proposed(assessment, waveProposed, options.Value);
        return reporterAsked
            ? state with
            {
                ProposedCount = state.ProposedCount + proposedHere.Count,
                Message = state.Message +
                    " Además, Eleos te preguntó si quieres aportar tu recurso " +
                    "a la incidencia que reportaste; tu respuesta no bloquea " +
                    "esta búsqueda."
            }
            : state;
    }

    private async Task<bool> ProposeAsync(
        CareCase careCase,
        CoverageCandidate candidate,
        int quantity,
        bool reporterOwnOffer,
        List<Guid> proposedIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var expiresAt = Min(now.AddMinutes(options.Value.ResponseWindow()), candidate.Offer.ExpiresAt);
        if (expiresAt <= now || quantity < 1)
            return false;
        if (candidate.Provider.ReserveCapacity(candidate.Offer.Id, quantity).IsFailure)
            return false;

        var commitment = Commitment.Propose(
            careCase.Id, candidate.Provider.Id, candidate.Offer.Id, quantity, expiresAt);
        var dueAt = expiresAt.AddMinutes(candidate.EtaMinutes ?? 60);
        var leg = commitment.AddLeg(
            candidate.Provider.ActorId,
            reporterOwnOffer
                ? $"Aportar {quantity} × {candidate.Offer.Resource} de tu oferta " +
                  $"publicada a la incidencia que reportaste en {careCase.PublicLocation.Area}, " +
                  "solo si aceptas expresamente."
                : $"Llevar {quantity} × {candidate.Offer.Resource} a {careCase.PublicLocation.Area} " +
                  "(llegada estimada, no prometida).",
            dueAt);
        if (leg.IsFailure)
        {
            candidate.Provider.ReleaseCapacity(candidate.Offer.Id, quantity);
            return false;
        }

        await commitments.AddAsync(commitment, cancellationToken);
        // Outbox: the Worker notifies the provider (inbox, email,
        // Telegram) with public area only, as for manual reserves.
        // ReporterOwnOffer distinguishes the express question to the
        // reporting monitor from an ordinary wave proposal.
        await events.PublishAsync(new CommitmentProposed(
            Guid.NewGuid(), now, commitment.Id, commitment.CaseId,
            commitment.ProviderId, candidate.Provider.ActorId,
            careCase.PublicLocation.Area, commitment.ReservedQuantity,
            commitment.ExpiresAt,
            commitment.Legs.Select(l => new CommitmentLegEvent(
                l.OwnerActorId, l.Description, l.DueAt)).ToList(),
            reporterOwnOffer,
            candidate.Offer.Resource.ToString()),
            cancellationToken);
        proposedIds.Add(commitment.Id);
        return true;
    }

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a <= b ? a : b;
}

/// <summary>
/// Shared read model: what each remaining need still lacks, which offers
/// are viable and in which wave, and the human state to relay. Used by
/// the coordinator (to propose) and by get_case_status (to tell the
/// monitor), so both always agree.
/// </summary>
internal static class CoverageAssessment
{
    public static IReadOnlyList<NeedAssessment> Assess(
        CareCase careCase,
        IReadOnlyList<Commitment> caseCommitments,
        IReadOnlyList<Provider> allProviders,
        IReadOnlyDictionary<Guid, Actor> dutyByActor,
        DateTimeOffset now,
        CoverageOptions options)
    {
        var offerById = allProviders
            .SelectMany(p => p.CapacityOffers.Select(o => (Provider: p, Offer: o)))
            .ToDictionary(x => x.Offer.Id);
        // An offer is blocked while any commitment for it is pending,
        // covering or explicitly declined. Expiry alone does not block:
        // silence is not a no, so the offer may be asked again in a
        // later wave (see CandidatesAreExpiredRetries). A declined
        // offer stays blocked even if an earlier attempt expired.
        var blockedOfferIds = caseCommitments
            .Where(c => c.Status != CommitmentStatus.Expired)
            .Select(c => c.OfferId).ToHashSet();
        var expiredOfferIds = caseCommitments
            .Where(c => c.Status == CommitmentStatus.Expired)
            .Select(c => c.OfferId).ToHashSet();
        var declinedOfferIds = caseCommitments
            .Where(c => c.Status == CommitmentStatus.Declined)
            .Select(c => c.OfferId).ToHashSet();

        var assessments = new List<NeedAssessment>();
        foreach (var group in careCase.Needs.GroupBy(n => n.Type))
        {
            var need = group.Key;
            var resource = NeedResourceMap.ResourceFor(need);
            var wanted = group.Sum(n => n.Quantity);
            var atScene = careCase.ResourcesAtScene
                .Where(r => r.Type == need).Sum(r => r.Quantity);
            var mine = caseCommitments
                .Where(c => offerById.TryGetValue(c.OfferId, out var x) && x.Offer.Resource == resource)
                .ToList();
            var accepted = mine.Where(c => c.IsCovering)
                .Sum(c => c.ReservedQuantity);
            // The reporter's own proposal is not a wave: it neither
            // blocks the waves nor advances their ceiling when it
            // resolves, so declining it never penalises the reporter
            // or the search (Arlex, 2026-12-26).
            bool IsReporter(Commitment c) =>
                offerById.TryGetValue(c.OfferId, out var x)
                && x.Provider.ActorId == careCase.ReportedByActorId;
            var pendingCommitments = mine
                .Where(c => c.Status == CommitmentStatus.Proposed && !IsReporter(c)).ToList();
            var pending = pendingCommitments.Sum(c => c.ReservedQuantity);
            var reporterPendingCommitments = mine
                .Where(c => c.Status == CommitmentStatus.Proposed && IsReporter(c)).ToList();
            var reporterPending = reporterPendingCommitments.Sum(c => c.ReservedQuantity);
            var remaining = Math.Max(0, wanted - atScene - accepted - pending - reporterPending);

            var resolvedAttempts = mine.Count(c => !IsReporter(c) &&
                (c.Status is CommitmentStatus.Declined or CommitmentStatus.Expired
                    || c.IsCovering));
            var threshold = CoveragePlanner.NextThreshold(options.WaveThresholds(), resolvedAttempts);

            // One live proposal per provider and resource (real
            // failure 2026-12-31): a provider who republished the
            // same resource holds several offers, and proposing a
            // second one while the first proposal is still pending
            // shows the person two proposals for the same case.
            var providersWithPending = mine
                .Where(c => c.Status == CommitmentStatus.Proposed)
                .Select(c => c.ProviderId).ToHashSet();

            var candidates = new List<CoverageCandidate>();
            var expiredRetryCandidates = new List<CoverageCandidate>();
            var reporterCandidates = new List<CoverageCandidate>();
            var hasDeclinedViableOffers = false;
            var hasLayerOrTerritoryIneligibleOffers = false;
            var incidentAttendingLayers = careCase.AttendingLayers();
            if (remaining > 0)
            {
                foreach (var provider in allProviders)
                foreach (var offer in provider.CapacityOffers)
                {
                    if (offer.Resource != resource
                        || offer.Capacity.Available < 1
                        || !offer.IsFresh(now)
                        || !offer.Schedule.IsAvailableAt(now)
                        || providersWithPending.Contains(provider.Id))
                        continue;
                    var distance = DistanceOf(provider, offer, careCase.ExactLocation, dutyByActor);
                    // The provider's declared service area is its own
                    // limit: outside it the offer is not viable, however
                    // far the wave expands. Full coverage searches among
                    // viable offers; it never overrides that consent.
                    var node = NodeOf(provider, offer);
                    if (node is not null && distance is { } km && km > node.Area.RadiusKm)
                        continue;
                    // Coordination by layers (ontology Slice 4,
                    // Arlex 2026-12-31): the layers decide who
                    // receives an incident, not mere closeness. An
                    // emergency incident is reported to actors of
                    // its layer and zone — verified official
                    // services of the territory, including local
                    // social services — never to every nearby
                    // volunteer. An official actor whose offer is
                    // not located and whose territory the incident
                    // does not name has no established zone, so it
                    // is not asked on a guess either.
                    var matchedLayers = provider.EffectiveAttendingLayers
                        .Intersect(incidentAttendingLayers).ToList();
                    var officialOnlyMatch = matchedLayers.Count > 0
                        && matchedLayers.All(layer => layer is
                            IncidentLayer.Emergency or IncidentLayer.Catastrophe);
                    if (!provider.CanAttend(careCase.EventType,
                            incidentAttendingLayers, careCase.Territory)
                        || (officialOnlyMatch && node is null
                            && !provider.Territory.IsEmpty
                            && careCase.Territory.IsEmpty))
                    {
                        if (provider.ActorId != careCase.ReportedByActorId)
                            hasLayerOrTerritoryIneligibleOffers = true;
                        continue;
                    }
                    if (blockedOfferIds.Contains(offer.Id))
                    {
                        // Viable but explicitly declined: remembered so
                        // the state can say why nobody is being asked.
                        // The reporter's own decline is never held
                        // against them in the message.
                        if (declinedOfferIds.Contains(offer.Id)
                            && provider.ActorId != careCase.ReportedByActorId)
                            hasDeclinedViableOffers = true;
                        continue;
                    }
                    var candidate = new CoverageCandidate(
                        provider, offer, distance, RouteEta.EtaMinutes(distance));
                    // Asked once per incident and need, never per wave
                    // (Arlex, 2026-12-26): any earlier own proposal for
                    // this need — accepted, declined or expired — means
                    // Eleos does not ask again, even for another offer.
                    // The expired-retry below is for wave providers
                    // only; it never resurrects the reporter's question.
                    if (provider.ActorId == careCase.ReportedByActorId)
                    {
                        if (!mine.Any(IsReporter))
                            reporterCandidates.Add(candidate);
                    }
                    else if (expiredOfferIds.Contains(offer.Id))
                        expiredRetryCandidates.Add(candidate);
                    else
                        candidates.Add(candidate);
                }
            }

            // Untried viable offers always enter before re-asking a
            // provider who stayed silent; expired offers are the last
            // resort that keeps full coverage honest instead of
            // stranding the case in no_providers (2026-12-30).
            var candidatesAreExpiredRetries = candidates.Count == 0
                && expiredRetryCandidates.Count > 0;
            assessments.Add(new NeedAssessment(
                need, resource, remaining, pending, threshold,
                CoveragePlanner.Order(
                    candidatesAreExpiredRetries ? expiredRetryCandidates : candidates),
                CoveragePlanner.Order(reporterCandidates).FirstOrDefault(), reporterPending,
                pendingCommitments.Count, reporterPendingCommitments.Count,
                candidatesAreExpiredRetries, hasDeclinedViableOffers,
                wanted <= atScene + accepted,
                hasLayerOrTerritoryIneligibleOffers));
        }
        return assessments;
    }

    /// <summary>Human state for a need, derived without proposing anything.</summary>
    public static CoverageState StateOf(NeedAssessment assessment, CoverageOptions options)
    {
        if (assessment.RemainingQuantity < 1)
            return assessment.CoveredByAcceptedOrScene
                ? Covered()
                : assessment.ReporterPendingQuantity > 0
                    ? ReporterAsked(assessment)
                    : assessment.PendingQuantity > 0
                        ? WaitingWave(assessment)
                        : Covered();
        if (assessment.PendingQuantity > 0)
            return WaitingWave(assessment);
        if (assessment.Candidates.Count == 0)
            return NoProviders(assessment);
        var wave = CoveragePlanner.SelectWave(
            assessment.Candidates, assessment.RemainingQuantity, assessment.ThresholdMinutes);
        // Anti-simulation (real failure 2026-12-30): viable candidates
        // are not a proposal. Until a commitment exists on record,
        // nothing was proposed and nobody was notified, however near
        // the nearest offer is; the count and the message say so.
        return Proposed(assessment, wave, options, notified: false);
    }

    public static CoverageState Overall(IReadOnlyList<CoverageState> states)
    {
        if (states.Count == 0 || states.All(s => s.State == "covered"))
            return Covered();
        // The most urgent truth first: a need with nobody to call beats
        // a need already waiting on a wave.
        foreach (var state in new[] { "no_providers", "expanding_search", "nearest_provider", "searching_near", "waiting_wave", "reporter_asked" })
        {
            var match = states.FirstOrDefault(s => s.State == state);
            if (match is not null)
                return match with
                {
                    ProposedCount = states.Sum(s => s.ProposedCount),
                    RemainingQuantity = states.Sum(s => s.RemainingQuantity)
                };
        }
        return states[0];
    }

    public static CoverageState Covered() => new(
        "covered", "La necesidad está cubierta por la ayuda en camino o en el sitio.",
        null, null, 0, 0);

    public static CoverageState ReporterAsked(
        NeedAssessment assessment, int? proposedCount = null) => new(
        "reporter_asked",
        "Eleos te preguntó si quieres aportar tu recurso publicado a la " +
        "incidencia que reportaste. La búsqueda de ayuda sigue en " +
        "paralelo: la incidencia no espera tu respuesta, y decir que " +
        "no no te penaliza.",
        assessment.ThresholdMinutes, null,
        proposedCount ?? assessment.ReporterPendingCount, assessment.RemainingQuantity);

    public static CoverageState WaitingWave(NeedAssessment assessment) => new(
        "waiting_wave",
        "Eleos ya avisó a los proveedores de esta oleada y espera su respuesta; " +
        "si nadie acepta, ampliará la búsqueda automáticamente.",
        assessment.ThresholdMinutes, null, assessment.PendingCount,
        assessment.RemainingQuantity);

    public static CoverageState NoProviders(NeedAssessment assessment) => new(
        "no_providers",
        assessment.HasDeclinedViableOffers
            ? "Los proveedores viables para esta necesidad ya la rechazaron, " +
              "así que Eleos no vuelve a preguntarles; seguirá buscando en " +
              "cuanto aparezca una oferta nueva."
            : assessment.HasLayerOrTerritoryIneligibleOffers
                ? "Hay ofertas cercanas, pero no de la capa o el territorio " +
                  "que atiende esta incidencia; Eleos no avisa a quien no " +
                  "corresponde y seguirá buscando en la capa y la zona " +
                  "correctas en cuanto aparezca una oferta."
                : "Todavía no hay ningún proveedor viable para esta necesidad en la red; " +
                  "Eleos seguirá buscando en cuanto aparezca una oferta.",
        assessment.ThresholdMinutes, null, 0, assessment.RemainingQuantity);

    public static CoverageState Proposed(
        NeedAssessment assessment, IReadOnlyList<CoverageCandidate> wave, CoverageOptions options,
        bool notified = true)
    {
        // notified=false is the read model before coordination ran:
        // the wave is who would be asked, not who was asked.
        var proposedCount = notified ? wave.Count : 0;
        var nearestEta = wave.Select(c => c.EtaMinutes).Where(eta => eta is not null).Min();
        if (assessment.CandidatesAreExpiredRetries)
            return new CoverageState(
                "expanding_search",
                notified
                    ? "La propuesta anterior expiró sin respuesta; Eleos volvió " +
                      "a avisar al proveedor viable, con una ventana nueva " +
                      "para responder."
                    : "La propuesta anterior expiró sin respuesta; hay un " +
                      "proveedor viable al que Eleos volverá a avisar en la " +
                      "siguiente oleada, con una ventana nueva para responder.",
                assessment.ThresholdMinutes, nearestEta, proposedCount,
                assessment.RemainingQuantity);
        var firstCeiling = options.WaveThresholds()[0];
        var jumpedFar = assessment.ThresholdMinutes is { } ceiling
            && wave.All(c => c.EtaMinutes is null || c.EtaMinutes > ceiling);
        if (jumpedFar)
            return new CoverageState(
                "nearest_provider",
                nearestEta is { } eta
                    ? notified
                        ? $"No hay proveedores cerca; Eleos avisó al viable más cercano, " +
                          $"a unos {eta} min estimados."
                        : $"No hay proveedores cerca; el viable más cercano está a unos " +
                          $"{eta} min estimados y la propuesta está pendiente de envío."
                    : notified
                        ? "No hay proveedores cerca; Eleos avisó al viable más cercano, " +
                          "sin posición conocida para estimar la llegada."
                        : "No hay proveedores cerca; hay un proveedor viable sin posición " +
                          "conocida y la propuesta está pendiente de envío.",
                assessment.ThresholdMinutes, nearestEta, proposedCount, assessment.RemainingQuantity);
        if (assessment.ThresholdMinutes is null || assessment.ThresholdMinutes > firstCeiling)
            return new CoverageState(
                "expanding_search",
                nearestEta is { } eta
                    ? notified
                        ? $"Eleos amplió la búsqueda y avisó a proveedores a unos {eta} min estimados."
                        : $"Eleos amplió la búsqueda: hay proveedores viables a unos {eta} min " +
                          "estimados y la propuesta está pendiente de envío."
                    : notified
                        ? "Eleos amplió la búsqueda y avisó a los siguientes proveedores viables."
                        : "Eleos amplió la búsqueda: hay proveedores viables y la propuesta " +
                          "está pendiente de envío.",
                assessment.ThresholdMinutes, nearestEta, proposedCount, assessment.RemainingQuantity);
        return new CoverageState(
            "searching_near",
            nearestEta is { } nearEta
                ? notified
                    ? $"Eleos está buscando cerca: avisó a proveedores a unos {nearEta} min estimados."
                    : $"Eleos está buscando cerca: hay proveedores viables a unos {nearEta} min " +
                      "estimados y la propuesta está pendiente de envío."
                : notified
                    ? "Eleos está buscando cerca entre los proveedores viables."
                    : "Eleos está buscando cerca: hay proveedores viables y la propuesta " +
                      "está pendiente de envío.",
            assessment.ThresholdMinutes, nearestEta, proposedCount, assessment.RemainingQuantity);
    }

    private static ProviderNode? NodeOf(Provider provider, CapacityOffer offer) =>
        offer.NodeId is { } nodeId
            ? provider.Nodes.FirstOrDefault(n => n.Id == nodeId)
            : null;

    private static double? DistanceOf(
        Provider provider, CapacityOffer offer, GeoPoint casePoint,
        IReadOnlyDictionary<Guid, Actor> dutyByActor)
    {
        if (NodeOf(provider, offer) is { } node)
            return GeoDistance.KilometresBetween(node.Area.Center, casePoint);
        // Located offers are the rule since 2026-12-20; a legacy offer
        // without node falls back to the provider's consented on-duty
        // position, exactly as find_resources does.
        return dutyByActor.TryGetValue(provider.ActorId, out var actor)
            && actor.DutyLatitude is { } lat && actor.DutyLongitude is { } lon
            ? GeoDistance.KilometresBetween(GeoPoint.Create(lat, lon).Value, casePoint)
            : null;
    }
}
