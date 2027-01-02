using EleosHope.Application.Abstractions;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Alerts.Aggregates;
using EleosHope.Domain.Audit.Aggregates;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Notifications.Aggregates;
using EleosHope.Domain.Notifications.Enums;
using EleosHope.Domain.Providers.Aggregates;

namespace EleosHope.Tests.Application;

internal sealed class FakeCareCaseRepository : ICareCaseRepository
{
    public Dictionary<Guid, CareCase> Store { get; } = [];
    public Task<CareCase?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.GetValueOrDefault(id));
    public Task<IReadOnlyList<CareCase>> ListActiveAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CareCase>>(
            Store.Values.Where(c => c.Status != CaseStatus.Closed).ToList());
    public Task<IReadOnlyList<CareCase>> ListAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CareCase>>(Store.Values.ToList());
    public Task<IReadOnlyList<ZonePatternReportRow>>
        ListZonePatternReportsAsync(
            string publicArea, string postalCode,
            DateTimeOffset since,
            CancellationToken cancellationToken = default) =>
        // Mirrors the SQL filter: postal code AND neighbourhood
        // name plus period, aggregate fields only.
        Task.FromResult<IReadOnlyList<ZonePatternReportRow>>(
            Store.Values
                .Where(c => c.ReportedAt >= since
                    && string.Equals(c.Territory.PostalCode,
                        postalCode, StringComparison.Ordinal)
                    && string.Equals(c.PublicLocation.Area,
                        publicArea.Trim(),
                        StringComparison.OrdinalIgnoreCase))
                .Select(c => new ZonePatternReportRow(
                    c.ReportedAt, c.PeopleCount, c.EventType,
                    c.ReportedByActorId,
                    c.Reporters.Select(r => r.ActorId).ToList(),
                    c.Needs.Select(n =>
                        new ZonePatternNeedRow(n.Type, n.Quantity))
                        .ToList()))
                .ToList());
    public Task AddAsync(CareCase careCase, CancellationToken cancellationToken = default)
    {
        Store[careCase.Id] = careCase;
        return Task.CompletedTask;
    }
    public Task<CareCase?> GetByExternalContributionIdAsync(
        Guid contributionId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.Values.FirstOrDefault(
            c => c.Contribution(contributionId) is not null));
    public Task<IReadOnlyList<CareCase>> ListPendingFamilyVerificationsAsync(
        Guid firstReporterActorId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CareCase>>(Store.Values
            .Where(c => c.ReportedByActorId == firstReporterActorId
                && c.PendingFamilyVerifications.Count > 0)
            .ToList());
    private readonly HashSet<Guid> _claimedVerifications = [];
    public Task<bool> TryClaimFamilyMemberVerificationDecisionAsync(
        Guid contributionId, bool confirmed, Guid decidedByActorId,
        DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        // Mirrors the atomic conditional update: only a still-
        // pending verification can be claimed, and only once.
        // The domain decision that follows applies the state.
        var contribution = Store.Values
            .Select(c => c.Contribution(contributionId))
            .FirstOrDefault(c => c is not null);
        if (contribution is null
            || contribution.VerificationStatus
                != FamilyMemberVerificationStatus.Pending
            || !_claimedVerifications.Add(contributionId))
            return Task.FromResult(false);
        return Task.FromResult(true);
    }
    public Task<FamilyMemberVerificationStatus?>
        GetFamilyMemberVerificationStatusAsync(
            Guid contributionId,
            CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.Values
            .Select(c => c.Contribution(contributionId))
            .FirstOrDefault(c => c is not null)?.VerificationStatus);
    public Task<IReadOnlyList<CareCase>>
        ListExpiredPendingFamilyVerificationsAsync(
            DateTimeOffset requestedBefore, int limit,
            CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CareCase>>(Store.Values
            .Where(c => c.PendingFamilyVerifications.Any(x =>
                x.VerificationRequestedAt is { } requestedAt
                && requestedAt <= requestedBefore))
            .Take(limit)
            .ToList());
    public Task<bool> TryClaimFamilyMemberVerificationAnnulmentAsync(
        Guid contributionId, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        // Mirrors the atomic conditional update: only a
        // still-pending verification can be claimed for
        // annulment, and only once across decision and
        // annulment claims. The domain annulment that follows
        // applies the state.
        var contribution = Store.Values
            .Select(c => c.Contribution(contributionId))
            .FirstOrDefault(c => c is not null);
        if (contribution is null
            || contribution.VerificationStatus
                != FamilyMemberVerificationStatus.Pending
            || !_claimedVerifications.Add(contributionId))
            return Task.FromResult(false);
        return Task.FromResult(true);
    }
}

internal sealed class FakeProviderRepository : IProviderRepository
{
    public Dictionary<Guid, Provider> Store { get; } = [];
    public Task<Provider?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.GetValueOrDefault(id));
    public Task<Provider?> GetByActorIdAsync(Guid actorId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.Values.FirstOrDefault(p => p.ActorId == actorId));
    public Task<IReadOnlyList<Provider>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Provider>>(Store.Values.ToList());
    public Task AddAsync(Provider provider, CancellationToken cancellationToken = default)
    {
        Store[provider.Id] = provider;
        return Task.CompletedTask;
    }
}

internal sealed class FakeCommitmentRepository : ICommitmentRepository
{
    public Dictionary<Guid, Commitment> Store { get; } = [];
    /// <summary>When set, ListExpiredProposedAsync returns this snapshot (simulates two watchers listing the same row before either claims it).</summary>
    public IReadOnlyList<Commitment>? ListSnapshot { get; set; }
    public Task<Commitment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.GetValueOrDefault(id));
    public Task AddAsync(Commitment commitment, CancellationToken cancellationToken = default)
    {
        Store[commitment.Id] = commitment;
        return Task.CompletedTask;
    }
    public Task<IReadOnlyList<Commitment>> ListByCaseIdAsync(
        Guid caseId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Commitment>>(
            Store.Values.Where(c => c.CaseId == caseId).ToList());
    public Task<IReadOnlyList<Commitment>> ListActiveAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Commitment>>(Store.Values
            .Where(c => c.Status is CommitmentStatus.Proposed or CommitmentStatus.Accepted
                or CommitmentStatus.DepartureConfirmed).ToList());
    public Task<IReadOnlyList<Commitment>> ListAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Commitment>>(Store.Values.ToList());
    public Task<IReadOnlyList<Commitment>> ListAcceptedByProviderIdAsync(
        Guid providerId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Commitment>>(
            Store.Values.Where(c => c.ProviderId == providerId
                && c.Status is CommitmentStatus.Accepted or CommitmentStatus.DepartureConfirmed).ToList());
    public Task<IReadOnlyList<Commitment>> ListExpiredProposedAsync(
        DateTimeOffset now, int limit, CancellationToken cancellationToken = default) =>
        Task.FromResult(ListSnapshot ?? (IReadOnlyList<Commitment>)Store.Values
            .Where(c => c.Status == CommitmentStatus.Proposed && c.ExpiresAt < now)
            .OrderBy(c => c.ExpiresAt).Take(limit).ToList());
    public Task<bool> TryExpireAsync(
        Commitment commitment, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        // Mirrors the atomic conditional update: only a still-proposed,
        // past-deadline commitment transitions, and only once.
        if (!Store.TryGetValue(commitment.Id, out var stored)
            || stored.Status != CommitmentStatus.Proposed
            || stored.ExpiresAt >= now)
            return Task.FromResult(false);
        return Task.FromResult(stored.Expire(now).IsSuccess);
    }
}

internal sealed class FakeActorRepository : IActorRepository
{
    public Dictionary<Guid, Actor> Store { get; } = [];
    public Task<Actor?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.GetValueOrDefault(id));
    public Task<Actor?> GetBySubjectIdAsync(string subjectId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.Values.FirstOrDefault(a => a.SubjectId == subjectId));
    public Task<IReadOnlyList<Actor>> ListRecentActorsAsync(
        int take = 50, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Actor>>(Store.Values
            .OrderByDescending(a => a.RequestedAt).Take(take).ToList());
    public Task<IReadOnlyList<Actor>> ListOnDutyAsync(
        DateTimeOffset now, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Actor>>(Store.Values
            .Where(a => a.IsOnDutyAt(now)).ToList());
    public Task<IReadOnlyList<Actor>> ListByIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Actor>>(
            Store.Values.Where(a => ids.Contains(a.Id)).ToList());
    public Task<Actor?> GetByTelegramLinkCodeHashAsync(
        string codeHash, CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.Values.FirstOrDefault(
            a => a.TelegramLinkCodeHash == codeHash));
    public Task<Actor?> GetByTelegramChatIdAsync(
        long chatId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.Values.FirstOrDefault(a => a.TelegramChatId == chatId));
    public Task AddAsync(Actor actor, CancellationToken cancellationToken = default)
    {
        Store[actor.Id] = actor;
        return Task.CompletedTask;
    }
}

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Saves { get; private set; }
    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saves++;
        return Task.CompletedTask;
    }
    public Task<T> ExecuteInTransactionAsync<T>(
        Func<Task<T>> work, CancellationToken cancellationToken = default) => work();
}

internal sealed class FakeClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = now;
}

internal sealed class FakeEventPublisher : IEventPublisher
{
    public List<IIntegrationEvent> Published { get; } = [];
    public Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        Published.Add(integrationEvent);
        return Task.CompletedTask;
    }
}

internal sealed class FakeCurrentActor(Guid actorId, ActorRole role, params string[] scopes) : ICurrentActor
{
    public Guid ActorId { get; } = actorId;
    public ActorRole Role { get; } = role;
    public IReadOnlyCollection<string> Scopes { get; } = scopes;
}

internal sealed class FakeNotificationInbox : INotificationInbox
{
    public List<ActorNotification> Store { get; } = [];
    public Task<bool> AddAsync(ActorNotification notification, CancellationToken cancellationToken = default)
    {
        if (Store.Any(n => n.SourceEventId == notification.SourceEventId
                || (notification.CommitmentId != null
                    && n.CommitmentId == notification.CommitmentId
                    && n.Kind == notification.Kind)))
            return Task.FromResult(false);
        Store.Add(notification);
        return Task.FromResult(true);
    }
    public Task<bool> ExistsForCommitmentAsync(
        Guid commitmentId, IReadOnlyCollection<NotificationKind> kinds,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.Any(
            n => n.CommitmentId == commitmentId && kinds.Contains(n.Kind)));
    public Task<IReadOnlyList<ActorNotification>> ListForActorAsync(
        Guid recipientActorId, bool includeRead, int limit,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ActorNotification>>(Store
            .Where(n => n.RecipientActorId == recipientActorId && (includeRead || !n.IsRead))
            .OrderByDescending(n => n.CreatedAt).Take(limit).ToList());
    public Task<int> MarkReadAsync(
        Guid recipientActorId, IReadOnlyCollection<Guid> notificationIds,
        DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var changed = 0;
        foreach (var notice in Store.Where(n =>
                     n.RecipientActorId == recipientActorId
                     && notificationIds.Contains(n.Id) && !n.IsRead))
        {
            notice.MarkRead(now);
            changed++;
        }
        return Task.FromResult(changed);
    }
}

/// <summary>
/// Append-only audit fake: mirrors the unique (CommitmentId, Kind)
/// index by refusing a second entry for the same confirmation.
/// </summary>
internal sealed class FakeConfirmationAuditLog : IConfirmationAuditLog
{
    public List<ConfirmationAuditEntry> Store { get; } = [];
    public Task AppendAsync(ConfirmationAuditEntry entry, CancellationToken cancellationToken = default)
    {
        if (Store.Any(e => e.CommitmentId == entry.CommitmentId && e.Kind == entry.Kind))
            throw new InvalidOperationException("Duplicate confirmation audit entry.");
        Store.Add(entry);
        return Task.CompletedTask;
    }
    public Task<IReadOnlyList<ConfirmationAuditEntry>> ListByCommitmentIdAsync(
        Guid commitmentId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ConfirmationAuditEntry>>(
            Store.Where(e => e.CommitmentId == commitmentId)
                .OrderBy(e => e.OccurredAt).ToList());
    public Task<IReadOnlyList<ConfirmationAuditEntry>> ListByCaseIdAsync(
        Guid caseId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ConfirmationAuditEntry>>(
            Store.Where(e => e.CaseId == caseId)
                .OrderBy(e => e.OccurredAt).ToList());
}

internal sealed class FakeAccountEmailLookup : IAccountEmailLookup
{
    public Dictionary<string, string> Store { get; } = [];
    public Task<string?> GetEmailBySubjectIdAsync(
        string subjectId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.GetValueOrDefault(subjectId));
}

internal sealed class FakeConsoleEmbedPassRepository : IConsoleEmbedPassRepository
{
    public List<ConsoleEmbedPass> Store { get; } = [];
    public Task AddAsync(ConsoleEmbedPass pass, CancellationToken cancellationToken = default)
    {
        Store.Add(pass);
        return Task.CompletedTask;
    }
    public Task<ConsoleEmbedPass?> TryRedeemByHashAsync(
        string tokenHash, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var pass = Store.FirstOrDefault(p => p.TokenHash == tokenHash);
        return Task.FromResult(pass is not null && pass.TryRedeem(now) ? pass : null);
    }
}

internal sealed class FakeCaseUnificationAuditLog : ICaseUnificationAuditLog
{
    public List<CaseUnificationAuditEntry> Store { get; } = [];
    public Task AppendAsync(CaseUnificationAuditEntry entry, CancellationToken cancellationToken = default)
    {
        Store.Add(entry);
        return Task.CompletedTask;
    }
    public Task<IReadOnlyList<CaseUnificationAuditEntry>> ListByCaseIdAsync(
        Guid caseId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CaseUnificationAuditEntry>>(
            Store.Where(e => e.CaseId == caseId || e.RelatedCaseId == caseId)
                .OrderBy(e => e.OccurredAt).ToList());
}

internal sealed class FakePatternDialogueLog : IPatternDialogueLog
{
    public List<PatternDialogueRecord> Store { get; } = [];
    public Task AppendAsync(PatternDialogueRecord record, CancellationToken cancellationToken = default)
    {
        Store.Add(record);
        return Task.CompletedTask;
    }
    public Task<IReadOnlyList<PatternDialogueRecord>> ListPendingHumanReviewAsync(
        int limit, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PatternDialogueRecord>>(
            Store.Where(r => r.NeedsHumanReview)
                .OrderByDescending(r => r.RecordedAt).Take(limit).ToList());
    public Task<IReadOnlyList<PatternDialogueRecord>> ListByMonitorAsync(
        Guid monitorActorId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PatternDialogueRecord>>(
            Store.Where(r => r.MonitorActorId == monitorActorId)
                .OrderBy(r => r.RecordedAt).ToList());
}

internal sealed class FakeExternalPredictionAlertRepository
    : IExternalPredictionAlertRepository
{
    public List<ExternalPredictionAlert> Store { get; } = [];
    public Task<ExternalPredictionAlert?> GetBySourceReferenceAsync(
        string sourceName, string externalReference,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.FirstOrDefault(a =>
            a.SourceName == sourceName
            && a.ExternalReference == externalReference));
    public Task<IReadOnlyList<ExternalPredictionAlert>> ListAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ExternalPredictionAlert>>(
            Store.OrderByDescending(a => a.IssuedAt).ToList());
    public Task AddAsync(
        ExternalPredictionAlert alert,
        CancellationToken cancellationToken = default)
    {
        // Mirrors the unique (SourceName, ExternalReference) index.
        if (Store.Any(a => a.SourceName == alert.SourceName
                && a.ExternalReference == alert.ExternalReference))
            throw new InvalidOperationException("Duplicate external alert.");
        Store.Add(alert);
        return Task.CompletedTask;
    }
}
