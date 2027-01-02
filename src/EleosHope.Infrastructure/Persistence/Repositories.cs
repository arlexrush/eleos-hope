using EleosHope.Application.Abstractions;
using EleosHope.Domain.Alerts.Aggregates;
using EleosHope.Domain.Audit.Aggregates;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Notifications.Aggregates;
using EleosHope.Domain.Notifications.Enums;
using EleosHope.Domain.Providers.Aggregates;
using Microsoft.EntityFrameworkCore;

namespace EleosHope.Infrastructure.Persistence;

/// <summary>EF Core repositories: one per aggregate root, always loading the whole aggregate.</summary>
public sealed class CareCaseRepository(EleosHopeDbContext db) : ICareCaseRepository
{
    public Task<CareCase?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.CareCases
            .Include(c => c.Observations)
            .Include(c => c.Needs)
            .Include(c => c.ResourcesAtScene)
            .Include(c => c.Variables)
            .Include(c => c.Reporters)
            .Include(c => c.ExternalContributions)
            .ThenInclude(x => x.Effects)
            .Include(c => c.HouseholdDeclarations)
            .AsSplitQuery()
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<CareCase>> ListActiveAsync(
        CancellationToken cancellationToken = default) =>
        await db.CareCases
            .Include(c => c.Needs)
            .Include(c => c.ResourcesAtScene)
            .Include(c => c.Variables)
            .Include(c => c.Reporters)
            .Include(c => c.ExternalContributions)
            .ThenInclude(x => x.Effects)
            .Include(c => c.HouseholdDeclarations)
            .AsSplitQuery()
            .Where(c => c.Status != CaseStatus.Closed)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CareCase>> ListAllAsync(
        CancellationToken cancellationToken = default) =>
        await db.CareCases
            .Include(c => c.Needs)
            .Include(c => c.ResourcesAtScene)
            .Include(c => c.Variables)
            .Include(c => c.Reporters)
            .Include(c => c.ExternalContributions)
            .ThenInclude(x => x.Effects)
            .Include(c => c.HouseholdDeclarations)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ZonePatternReportRow>>
        ListZonePatternReportsAsync(
            string publicArea, string postalCode,
            DateTimeOffset since,
            CancellationToken cancellationToken = default)
    {
        // Filtered in SQL by postal code AND neighbourhood name
        // plus period (Arlex, 2027-01-02, Copilot PR #90): the
        // pair identifies the zone with no room for doubt, and
        // only the aggregate fields are projected — the whole
        // history and the whole aggregate never load.
        var area = publicArea.Trim().ToLowerInvariant();
        var rows = await db.CareCases
            .AsNoTracking()
            .Where(c => c.ReportedAt >= since
                && c.Territory.PostalCode == postalCode
                && c.PublicLocation.Area.ToLower() == area)
            .Select(c => new
            {
                c.ReportedAt,
                c.PeopleCount,
                c.EventType,
                c.ReportedByActorId,
                CoReporters = c.Reporters
                    .Select(r => r.ActorId).ToList(),
                Needs = c.Needs
                    .Select(n => new { n.Type, n.Quantity })
                    .ToList(),
            })
            .ToListAsync(cancellationToken);
        return rows.Select(r => new ZonePatternReportRow(
            r.ReportedAt, r.PeopleCount, r.EventType,
            r.ReportedByActorId, r.CoReporters,
            r.Needs.Select(n =>
                new ZonePatternNeedRow(n.Type, n.Quantity))
                .ToList())).ToList();
    }

    public async Task AddAsync(CareCase careCase, CancellationToken cancellationToken = default) =>
        await db.CareCases.AddAsync(careCase, cancellationToken);

    public Task<CareCase?> GetByExternalContributionIdAsync(
        Guid contributionId, CancellationToken cancellationToken = default) =>
        db.CareCases
            .Include(c => c.ExternalContributions)
            .ThenInclude(x => x.Effects)
            .Include(c => c.HouseholdDeclarations)
            .Include(c => c.Reporters)
            .AsSplitQuery()
            .FirstOrDefaultAsync(
                c => c.ExternalContributions.Any(x => x.Id == contributionId),
                cancellationToken);

    public async Task<IReadOnlyList<CareCase>> ListPendingFamilyVerificationsAsync(
        Guid firstReporterActorId, CancellationToken cancellationToken = default) =>
        await db.CareCases
            .Include(c => c.ExternalContributions)
            .ThenInclude(x => x.Effects)
            .Include(c => c.HouseholdDeclarations)
            .Include(c => c.Reporters)
            .AsSplitQuery()
            .Where(c => c.ReportedByActorId == firstReporterActorId
                && c.ExternalContributions.Any(x => x.VerificationStatus
                    == FamilyMemberVerificationStatus.Pending))
            .ToListAsync(cancellationToken);

    public async Task<bool> TryClaimFamilyMemberVerificationDecisionAsync(
        Guid contributionId, bool confirmed, Guid decidedByActorId,
        DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        // Atomic claim (Copilot PR #79): the UPDATE only matches
        // while the verification is still Pending. A concurrent
        // opposite answer blocks on the row lock, then
        // re-evaluates the predicate against the committed row and
        // matches 0 rows, so exactly one decision wins — a
        // rejection that wins can never leave behind the reporter
        // access a racing confirmation would have granted, because
        // the loser never reaches the side effects.
        var rows = await db.Set<ExternalFamilyContribution>()
            .Where(c => c.Id == contributionId
                        && c.VerificationStatus
                            == FamilyMemberVerificationStatus.Pending)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(c => c.VerificationStatus, confirmed
                        ? FamilyMemberVerificationStatus.Confirmed
                        : FamilyMemberVerificationStatus.Rejected)
                    .SetProperty(c => c.VerificationDecidedAt, now)
                    .SetProperty(c => c.VerificationDecidedByActorId,
                        decidedByActorId),
                cancellationToken);
        return rows == 1;
    }

    public async Task<FamilyMemberVerificationStatus?>
        GetFamilyMemberVerificationStatusAsync(
            Guid contributionId,
            CancellationToken cancellationToken = default) =>
        await db.Set<ExternalFamilyContribution>()
            .AsNoTracking()
            .Where(c => c.Id == contributionId)
            .Select(c => (FamilyMemberVerificationStatus?)
                c.VerificationStatus)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<CareCase>>
        ListExpiredPendingFamilyVerificationsAsync(
            DateTimeOffset requestedBefore, int limit,
            CancellationToken cancellationToken = default) =>
        await db.CareCases
            .Include(c => c.Needs)
            .Include(c => c.ResourcesAtScene)
            .Include(c => c.Reporters)
            .Include(c => c.ExternalContributions)
            .ThenInclude(x => x.Effects)
            .Include(c => c.HouseholdDeclarations)
            .AsSplitQuery()
            .Where(c => c.ExternalContributions.Any(x =>
                x.VerificationStatus
                    == FamilyMemberVerificationStatus.Pending
                && x.VerificationRequestedAt != null
                && x.VerificationRequestedAt <= requestedBefore))
            .Take(limit)
            .ToListAsync(cancellationToken);

    public async Task<bool>
        TryClaimFamilyMemberVerificationAnnulmentAsync(
            Guid contributionId, DateTimeOffset now,
            CancellationToken cancellationToken = default)
    {
        // Atomic claim, same single-winner rule as the decision
        // claim (Copilot PR #79): the UPDATE only matches while
        // the verification is still Pending, so an answer racing
        // the annulment sweep wins or loses exactly once — a
        // confirmed member is never annulled afterwards, and an
        // annulled report never grants access afterwards.
        var rows = await db.Set<ExternalFamilyContribution>()
            .Where(c => c.Id == contributionId
                        && c.VerificationStatus
                            == FamilyMemberVerificationStatus.Pending)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(c => c.VerificationStatus,
                        FamilyMemberVerificationStatus.Annulled)
                    .SetProperty(c => c.VerificationDecidedAt, now)
                    .SetProperty(c => c.VerificationDecidedByActorId,
                        (Guid?)null),
                cancellationToken);
        return rows == 1;
    }
}

public sealed class ProviderRepository(EleosHopeDbContext db) : IProviderRepository
{
    private IQueryable<Provider> WithAggregate() =>
        db.Providers
            .Include(p => p.Nodes)
            .Include(p => p.CapacityOffers)
            .Include(p => p.TransportOffers)
            .AsSplitQuery();

    public Task<Provider?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        WithAggregate().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<Provider?> GetByActorIdAsync(Guid actorId, CancellationToken cancellationToken = default) =>
        WithAggregate().FirstOrDefaultAsync(p => p.ActorId == actorId, cancellationToken);

    public async Task<IReadOnlyList<Provider>> ListAsync(CancellationToken cancellationToken = default) =>
        await WithAggregate().ToListAsync(cancellationToken);

    public async Task AddAsync(Provider provider, CancellationToken cancellationToken = default) =>
        await db.Providers.AddAsync(provider, cancellationToken);
}

public sealed class CommitmentRepository(EleosHopeDbContext db) : ICommitmentRepository
{
    public Task<Commitment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Commitments
            .Include(c => c.Legs)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task AddAsync(Commitment commitment, CancellationToken cancellationToken = default) =>
        await db.Commitments.AddAsync(commitment, cancellationToken);

    public async Task<IReadOnlyList<Commitment>> ListByCaseIdAsync(
        Guid caseId, CancellationToken cancellationToken = default) =>
        await db.Commitments
            .Include(c => c.Legs)
            .Where(c => c.CaseId == caseId)
            .OrderBy(c => c.ExpiresAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Commitment>> ListActiveAsync(
        CancellationToken cancellationToken = default) =>
        await db.Commitments
            .Where(c => c.Status == CommitmentStatus.Proposed
                        || c.Status == CommitmentStatus.Accepted
                        || c.Status == CommitmentStatus.DepartureConfirmed)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Commitment>> ListAllAsync(
        CancellationToken cancellationToken = default) =>
        await db.Commitments.Include(c => c.Legs).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Commitment>> ListAcceptedByProviderIdAsync(
        Guid providerId, CancellationToken cancellationToken = default) =>
        await db.Commitments
            .Include(c => c.Legs)
            .Where(c => c.ProviderId == providerId && (c.Status == CommitmentStatus.Accepted || c.Status == CommitmentStatus.DepartureConfirmed))
            .OrderBy(c => c.ExpiresAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Commitment>> ListExpiredProposedAsync(
        DateTimeOffset now, int limit, CancellationToken cancellationToken = default) =>
        await db.Commitments
            .Include(c => c.Legs)
            .Where(c => c.Status == CommitmentStatus.Proposed && c.ExpiresAt < now)
            .OrderBy(c => c.ExpiresAt)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public async Task<bool> TryExpireAsync(
        Commitment commitment, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        // Atomic claim: the UPDATE only matches while the row is still
        // Proposed and past deadline. A concurrent watcher blocks on the row
        // lock, then re-evaluates the predicate against the committed row and
        // matches 0 rows, so exactly one caller wins the transition (and the
        // capacity release + event that follow in the same transaction).
        var rows = await db.Commitments
            .Where(c => c.Id == commitment.Id
                        && c.Status == CommitmentStatus.Proposed
                        && c.ExpiresAt < now)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(c => c.Status, CommitmentStatus.Expired),
                cancellationToken);
        if (rows != 1)
            return false;
        // ExecuteUpdate bypassed the change tracker; detach so a later
        // SaveChanges in this scope does not write the stale in-memory state
        // (or trip the xmin concurrency token) over the claimed row.
        db.Entry(commitment).State = EntityState.Detached;
        return true;
    }
}

public sealed class ActorRepository(EleosHopeDbContext db) : IActorRepository
{
    public Task<Actor?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Actors
            .Include(a => a.Mandates)
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task<Actor?> GetBySubjectIdAsync(string subjectId, CancellationToken cancellationToken = default) =>
        db.Actors
            .Include(a => a.Mandates)
            .FirstOrDefaultAsync(a => a.SubjectId == subjectId, cancellationToken);

    public async Task<IReadOnlyList<Actor>> ListRecentActorsAsync(
        int take = 50, CancellationToken cancellationToken = default) =>
        await db.Actors
            .Include(a => a.Mandates)
            .OrderByDescending(a => a.RequestedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Actor>> ListOnDutyAsync(
        DateTimeOffset now, CancellationToken cancellationToken = default) =>
        await db.Actors
            .Where(a => a.DutyLatitude != null && a.DutyLongitude != null
                && a.DutyLocationExpiresAt > now)
            .OrderByDescending(a => a.DutyLocationUpdatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Actor>> ListByIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default) =>
        ids.Count == 0
            ? []
            : await db.Actors.Where(a => ids.Contains(a.Id)).ToListAsync(cancellationToken);

    public Task<Actor?> GetByTelegramLinkCodeHashAsync(
        string codeHash, CancellationToken cancellationToken = default) =>
        db.Actors
            .Include(a => a.Mandates)
            .FirstOrDefaultAsync(a => a.TelegramLinkCodeHash == codeHash, cancellationToken);

    public Task<Actor?> GetByTelegramChatIdAsync(
        long chatId, CancellationToken cancellationToken = default) =>
        db.Actors
            .Include(a => a.Mandates)
            .FirstOrDefaultAsync(a => a.TelegramChatId == chatId, cancellationToken);

    public async Task AddAsync(Actor actor, CancellationToken cancellationToken = default) =>
        await db.Actors.AddAsync(actor, cancellationToken);
}

/// <summary>
/// EF notification inbox: one notice per source event (unique index),
/// newest first for the recipient actor only.
/// </summary>
public sealed class EfNotificationInbox(EleosHopeDbContext db) : INotificationInbox
{
    public async Task<bool> AddAsync(
        ActorNotification notification, CancellationToken cancellationToken = default)
    {
        // One notice per source event, and one per (commitment, kind):
        // a recovery re-emission carries a fresh event id, so the
        // commitment check is what keeps it from duplicating the notice
        // if the original delivery lands after all.
        var exists = await db.ActorNotifications
            .AnyAsync(n => n.SourceEventId == notification.SourceEventId
                || (notification.CommitmentId != null
                    && n.CommitmentId == notification.CommitmentId
                    && n.Kind == notification.Kind), cancellationToken);
        if (exists)
            return false;
        await db.ActorNotifications.AddAsync(notification, cancellationToken);
        return true;
    }

    public Task<bool> ExistsForCommitmentAsync(
        Guid commitmentId, IReadOnlyCollection<NotificationKind> kinds,
        CancellationToken cancellationToken = default) =>
        db.ActorNotifications.AnyAsync(
            n => n.CommitmentId == commitmentId && kinds.Contains(n.Kind),
            cancellationToken);

    public async Task<IReadOnlyList<ActorNotification>> ListForActorAsync(
        Guid recipientActorId, bool includeRead, int limit,
        CancellationToken cancellationToken = default) =>
        await db.ActorNotifications
            .Where(n => n.RecipientActorId == recipientActorId
                        && (includeRead || n.ReadAt == null))
            .OrderByDescending(n => n.CreatedAt)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public async Task<int> MarkReadAsync(
        Guid recipientActorId, IReadOnlyCollection<Guid> notificationIds,
        DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var notices = await db.ActorNotifications
            .Where(n => n.RecipientActorId == recipientActorId
                        && notificationIds.Contains(n.Id)
                        && n.ReadAt == null)
            .ToListAsync(cancellationToken);
        foreach (var notice in notices)
            notice.MarkRead(now);
        return notices.Count;
    }
}

/// <summary>
/// Append-only confirmation audit log: insert and read, nothing else.
/// There is intentionally no update/delete path; the DbContext guard
/// and the migration's database trigger reject both.
/// </summary>
public sealed class EfConfirmationAuditLog(EleosHopeDbContext db) : IConfirmationAuditLog
{
    public async Task AppendAsync(
        ConfirmationAuditEntry entry, CancellationToken cancellationToken = default) =>
        await db.ConfirmationAuditEntries.AddAsync(entry, cancellationToken);

    public async Task<IReadOnlyList<ConfirmationAuditEntry>> ListByCommitmentIdAsync(
        Guid commitmentId, CancellationToken cancellationToken = default) =>
        await db.ConfirmationAuditEntries
            .Where(e => e.CommitmentId == commitmentId)
            .OrderBy(e => e.OccurredAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ConfirmationAuditEntry>> ListByCaseIdAsync(
        Guid caseId, CancellationToken cancellationToken = default) =>
        await db.ConfirmationAuditEntries
            .Where(e => e.CaseId == caseId)
            .OrderBy(e => e.OccurredAt)
            .ToListAsync(cancellationToken);
}

/// <summary>
/// One-time console embed passes. Redemption is a conditional
/// update (unused and unexpired), so exactly one frame wins even if
/// the same pass is presented twice at once; the row stays as the
/// audit trail of issuance and redemption.
/// </summary>
public sealed class ConsoleEmbedPassRepository(EleosHopeDbContext db)
    : IConsoleEmbedPassRepository
{
    public async Task AddAsync(
        ConsoleEmbedPass pass, CancellationToken cancellationToken = default) =>
        await db.ConsoleEmbedPasses.AddAsync(pass, cancellationToken);

    public async Task<ConsoleEmbedPass?> TryRedeemByHashAsync(
        string tokenHash, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var won = await db.ConsoleEmbedPasses
            .Where(p => p.TokenHash == tokenHash
                        && p.RedeemedAt == null
                        && p.ExpiresAt > now)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(p => p.RedeemedAt, now),
                cancellationToken);
        if (won != 1)
            return null;
        return await db.ConsoleEmbedPasses
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.TokenHash == tokenHash, cancellationToken);
    }
}

/// <summary>
/// Append-only family-unification audit: insert and read, nothing
/// else, like the confirmation audit.
/// </summary>
public sealed class EfCaseUnificationAuditLog(EleosHopeDbContext db)
    : ICaseUnificationAuditLog
{
    public async Task AppendAsync(
        CaseUnificationAuditEntry entry, CancellationToken cancellationToken = default) =>
        await db.CaseUnificationAuditEntries.AddAsync(entry, cancellationToken);

    public async Task<IReadOnlyList<CaseUnificationAuditEntry>> ListByCaseIdAsync(
        Guid caseId, CancellationToken cancellationToken = default) =>
        await db.CaseUnificationAuditEntries
            .Where(e => e.CaseId == caseId || e.RelatedCaseId == caseId)
            .OrderBy(e => e.OccurredAt)
            .ToListAsync(cancellationToken);
}

/// <summary>
/// External prediction alerts (ontology Slice 5): one row per
/// source and reference; reads sectorise by territory in the
/// handler, where the asked territory is known.
/// </summary>
public sealed class ExternalPredictionAlertRepository(EleosHopeDbContext db)
    : IExternalPredictionAlertRepository
{
    public Task<ExternalPredictionAlert?> GetBySourceReferenceAsync(
        string sourceName, string externalReference,
        CancellationToken cancellationToken = default) =>
        db.ExternalPredictionAlerts.FirstOrDefaultAsync(
            a => a.SourceName == sourceName
                && a.ExternalReference == externalReference,
            cancellationToken);

    public async Task<IReadOnlyList<ExternalPredictionAlert>> ListAsync(
        CancellationToken cancellationToken = default) =>
        await db.ExternalPredictionAlerts
            .OrderByDescending(a => a.IssuedAt)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(
        ExternalPredictionAlert alert,
        CancellationToken cancellationToken = default) =>
        await db.ExternalPredictionAlerts.AddAsync(alert, cancellationToken);
}

/// <summary>
/// Append-only pattern-dialogue records (Arlex, 2027-01-02,
/// spec v4.12). No update/delete path; the DbContext guard
/// refuses both, like the audit logs.
/// </summary>
public sealed class EfPatternDialogueLog(EleosHopeDbContext db)
    : IPatternDialogueLog
{
    public async Task AppendAsync(
        PatternDialogueRecord record, CancellationToken cancellationToken = default) =>
        await db.PatternDialogueRecords.AddAsync(record, cancellationToken);

    public async Task<IReadOnlyList<PatternDialogueRecord>>
        ListPendingHumanReviewAsync(
            int limit, CancellationToken cancellationToken = default) =>
        await db.PatternDialogueRecords
            .Where(r => r.Outcome != PatternDialogueOutcome.Explained)
            .OrderByDescending(r => r.RecordedAt)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PatternDialogueRecord>>
        ListByMonitorAsync(
            Guid monitorActorId, CancellationToken cancellationToken = default) =>
        await db.PatternDialogueRecords
            .Where(r => r.MonitorActorId == monitorActorId)
            .OrderBy(r => r.RecordedAt)
            .ToListAsync(cancellationToken);
}
