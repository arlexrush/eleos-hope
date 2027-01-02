using EleosHope.Domain.Alerts.Aggregates;
using EleosHope.Domain.Audit.Aggregates;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Providers.Aggregates;

namespace EleosHope.Application.Abstractions;

/// <summary>One need line of a zone pattern row: type and
/// quantity only, never the note.</summary>
public sealed record ZonePatternNeedRow(NeedType Type, int Quantity);

/// <summary>Projection for the zone pattern aggregate (Arlex,
/// 2027-01-02, Copilot PR #90): reported-at, people count,
/// event type, every reporter (first plus verified
/// co-reporters) and need lines. No exact point, no names,
/// no case id, no notes.</summary>
public sealed record ZonePatternReportRow(
    DateTimeOffset ReportedAt,
    int PeopleCount,
    IncidentEventType EventType,
    Guid ReportedByActorId,
    IReadOnlyList<Guid> CoReporterActorIds,
    IReadOnlyList<ZonePatternNeedRow> Needs);

/// <summary>One repository per aggregate root. Implementations live in Infrastructure.</summary>
public interface ICareCaseRepository
{
    Task<CareCase?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>All non-closed cases (situational room aggregate).</summary>
    Task<IReadOnlyList<CareCase>> ListActiveAsync(CancellationToken cancellationToken = default);
    /// <summary>Every case, closed included (Administrator dashboard history/impact).</summary>
    Task<IReadOnlyList<CareCase>> ListAllAsync(CancellationToken cancellationToken = default);
    /// <summary>Zone pattern aggregate rows (Arlex, 2027-01-02,
    /// Copilot PR #90): filtered in SQL by postal code AND
    /// neighbourhood name plus period, projecting only the
    /// fields the aggregate needs — never the whole history
    /// or the whole aggregate.</summary>
    Task<IReadOnlyList<ZonePatternReportRow>>
        ListZonePatternReportsAsync(
            string publicArea, string postalCode,
            DateTimeOffset since,
            CancellationToken cancellationToken = default);
    Task AddAsync(CareCase careCase, CancellationToken cancellationToken = default);
    /// <summary>Case holding this external family contribution
    /// (Arlex, 2027-01-01), contributions included; the handler
    /// checks the contributor and reveals only their outcome.</summary>
    Task<CareCase?> GetByExternalContributionIdAsync(
        Guid contributionId, CancellationToken cancellationToken = default);
    /// <summary>Household reports opened by this first reporter
    /// with a second-member verification still pending their
    /// confirmation (Arlex, 2027-01-01), contributions and
    /// reporters included.</summary>
    Task<IReadOnlyList<CareCase>> ListPendingFamilyVerificationsAsync(
        Guid firstReporterActorId, CancellationToken cancellationToken = default);
    /// <summary>
    /// Atomically claims a still-pending second-member verification
    /// decision (conditional update Pending -&gt; Confirmed/Rejected,
    /// Copilot PR #79). Returns true only for the caller that won
    /// the transition; a concurrent opposite answer loses and must
    /// not grant or keep access. Call inside
    /// <see cref="IUnitOfWork.ExecuteInTransactionAsync{T}"/> so the
    /// claim commits or rolls back together with the reporter,
    /// audit and outbox side effects that follow it.
    /// </summary>
    Task<bool> TryClaimFamilyMemberVerificationDecisionAsync(
        Guid contributionId, bool confirmed, Guid decidedByActorId,
        DateTimeOffset now, CancellationToken cancellationToken = default);
    /// <summary>
    /// Standing verification status read fresh from the store,
    /// bypassing any tracked copy: what the loser of a concurrent
    /// decision reports back (the decision that actually stands).
    /// Null when no such contribution exists.
    /// </summary>
    Task<FamilyMemberVerificationStatus?>
        GetFamilyMemberVerificationStatusAsync(
            Guid contributionId,
            CancellationToken cancellationToken = default);
    /// <summary>Household reports with a second-member
    /// verification still pending since at or before
    /// <paramref name="requestedBefore"/> — the half-hour answer
    /// window elapsed with no answer (Arlex, 2027-01-01) —
    /// whole aggregate included, contribution effects too, so
    /// the sweep can annul the report and revert its summed
    /// requirements.</summary>
    Task<IReadOnlyList<CareCase>>
        ListExpiredPendingFamilyVerificationsAsync(
            DateTimeOffset requestedBefore, int limit,
            CancellationToken cancellationToken = default);
    /// <summary>
    /// Atomically claims a still-pending verification for
    /// annulment (conditional update Pending -&gt; Annulled).
    /// Returns true only for the caller that won; a first
    /// reporter's answer racing the sweep loses or wins by the
    /// same claim, never both. Call inside
    /// <see cref="IUnitOfWork.ExecuteInTransactionAsync{T}"/> so
    /// the claim commits or rolls back together with the
    /// reverted requirements, audit and outbox.
    /// </summary>
    Task<bool> TryClaimFamilyMemberVerificationAnnulmentAsync(
        Guid contributionId, DateTimeOffset now,
        CancellationToken cancellationToken = default);
}

public interface IProviderRepository
{
    Task<Provider?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Provider?> GetByActorIdAsync(Guid actorId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Provider>> ListAsync(CancellationToken cancellationToken = default);
    Task AddAsync(Provider provider, CancellationToken cancellationToken = default);
}

public interface ICommitmentRepository
{
    Task<Commitment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task AddAsync(Commitment commitment, CancellationToken cancellationToken = default);
    /// <summary>All commitments mobilised for a case, legs included (logistics confirmation).</summary>
    Task<IReadOnlyList<Commitment>> ListByCaseIdAsync(Guid caseId, CancellationToken cancellationToken = default);
    /// <summary>Proposed + accepted commitments (situational room aggregate).</summary>
    Task<IReadOnlyList<Commitment>> ListActiveAsync(CancellationToken cancellationToken = default);
    /// <summary>Every commitment, any status (Administrator dashboard mobilisation).</summary>
    Task<IReadOnlyList<Commitment>> ListAllAsync(CancellationToken cancellationToken = default);
    /// <summary>Accepted commitments of one provider (route tracking / nearby alert).</summary>
    Task<IReadOnlyList<Commitment>> ListAcceptedByProviderIdAsync(
        Guid providerId, CancellationToken cancellationToken = default);
    /// <summary>Proposed commitments whose deadline passed before <paramref name="now"/> (deadline watcher).</summary>
    Task<IReadOnlyList<Commitment>> ListExpiredProposedAsync(
        DateTimeOffset now, int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically transitions a still-proposed, past-deadline commitment to
    /// Expired (conditional update). Returns true only for the caller that
    /// won the transition; concurrent watchers/accepts that lose get false
    /// and must not release capacity or publish events. Call inside
    /// <see cref="IUnitOfWork.ExecuteInTransactionAsync{T}"/> so the claim
    /// commits or rolls back with its side effects.
    /// </summary>
    Task<bool> TryExpireAsync(
        Commitment commitment, DateTimeOffset now, CancellationToken cancellationToken = default);
}

public interface IActorRepository
{
    Task<Actor?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Actor?> GetBySubjectIdAsync(string subjectId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Actor>> ListRecentActorsAsync(int take = 50, CancellationToken cancellationToken = default);
    /// <summary>Actors currently sharing an unexpired on-duty location. Coordinator-only data.</summary>
    Task<IReadOnlyList<Actor>> ListOnDutyAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
    /// <summary>Actor holding this Telegram link-code hash, if any.</summary>
    Task<Actor?> GetByTelegramLinkCodeHashAsync(string codeHash, CancellationToken cancellationToken = default);
    /// <summary>Actor who linked this Telegram chat, if any.</summary>
    Task<Actor?> GetByTelegramChatIdAsync(long chatId, CancellationToken cancellationToken = default);
    /// <summary>Actors by id, for zone lookup in aggregates.</summary>
    Task<IReadOnlyList<Actor>> ListByIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);
    Task AddAsync(Actor actor, CancellationToken cancellationToken = default);
}

/// <summary>
/// Append-only audit log of resource movement confirmations (Arlex,
/// 2026-12-29). Deliberately no update or delete operation exists on
/// this port: entries are written once, in the same transaction as
/// the state transition and its notification event, and only read
/// back for audit/follow-up.
/// </summary>
public interface IConfirmationAuditLog
{
    Task AppendAsync(ConfirmationAuditEntry entry, CancellationToken cancellationToken = default);
    /// <summary>Entries for one commitment, oldest first (departure before arrival).</summary>
    Task<IReadOnlyList<ConfirmationAuditEntry>> ListByCommitmentIdAsync(
        Guid commitmentId, CancellationToken cancellationToken = default);
    /// <summary>Entries for one case, oldest first (follow-up/audit view).</summary>
    Task<IReadOnlyList<ConfirmationAuditEntry>> ListByCaseIdAsync(
        Guid caseId, CancellationToken cancellationToken = default);
}

/// <summary>
/// One-time console embed passes (Arlex, 2026-12-31). The row is the
/// audit trail: issued for one actor under one mandate, short expiry,
/// redeemed at most once. Redemption is an atomic conditional update
/// so two frames racing with the same pass cannot both win.
/// </summary>
public interface IConsoleEmbedPassRepository
{
    Task AddAsync(ConsoleEmbedPass pass, CancellationToken cancellationToken = default);
    /// <summary>Atomically redeems the pass with this hash if it is
    /// unused and unexpired at <paramref name="now"/>. Returns the
    /// redeemed pass for the single winner; null for everyone else
    /// (unknown, expired or already used — indistinguishable).</summary>
    Task<ConsoleEmbedPass?> TryRedeemByHashAsync(
        string tokenHash, DateTimeOffset now, CancellationToken cancellationToken = default);
}

/// <summary>
/// Append-only audit of family-report unification decisions (ontology
/// Slice 3). Insert and read only, like the confirmation audit: the
/// decision, its evidence and what was absorbed are written once, in
/// the same transaction as the unification or the flag.
/// </summary>
public interface ICaseUnificationAuditLog
{
    Task AppendAsync(CaseUnificationAuditEntry entry, CancellationToken cancellationToken = default);
    /// <summary>Decisions touching one case (as standing or related
    /// case), oldest first.</summary>
    Task<IReadOnlyList<CaseUnificationAuditEntry>> ListByCaseIdAsync(
        Guid caseId, CancellationToken cancellationToken = default);
}

/// <summary>
/// External prediction alerts (ontology Slice 5): registered once
/// per source and reference, read by territory. No update path:
/// a corrected alert is a new reference from its source.
/// </summary>
public interface IExternalPredictionAlertRepository
{
    Task<ExternalPredictionAlert?> GetBySourceReferenceAsync(
        string sourceName, string externalReference,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ExternalPredictionAlert>> ListAsync(
        CancellationToken cancellationToken = default);
    Task AddAsync(
        ExternalPredictionAlert alert,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Append-only pattern-dialogue records (Arlex, 2027-01-02,
/// spec v4.12): the question the agent asked its monitor
/// about a zone pattern and the answer it received. Insert
/// and read only, like the audit logs; human review reads
/// the records whose pattern persisted after the dialogue.
/// </summary>
public interface IPatternDialogueLog
{
    Task AppendAsync(PatternDialogueRecord record, CancellationToken cancellationToken = default);
    /// <summary>Records awaiting human review (outcome other
    /// than Explained), newest first.</summary>
    Task<IReadOnlyList<PatternDialogueRecord>> ListPendingHumanReviewAsync(
        int limit, CancellationToken cancellationToken = default);
    /// <summary>Dialogues held with one monitor, oldest first.</summary>
    Task<IReadOnlyList<PatternDialogueRecord>> ListByMonitorAsync(
        Guid monitorActorId, CancellationToken cancellationToken = default);
}
