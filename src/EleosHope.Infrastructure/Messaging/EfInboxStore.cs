using EleosHope.Application.Abstractions;
using EleosHope.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EleosHope.Infrastructure.Messaging;

/// <summary>
/// EF Core implementation of <see cref="IInboxStore"/> over
/// <c>eleos.processed_messages</c>. All EF/Npgsql details (unique-violation
/// detection, conditional updates, timestamp truncation) stay here.
/// </summary>
public sealed class EfInboxStore(EleosHopeDbContext db) : IInboxStore
{
    public async Task<InboxClaimResult> ClaimAsync(
        Guid eventId, string eventType, DateTimeOffset now, TimeSpan lease,
        CancellationToken cancellationToken = default)
    {
        now = InboxLease.TruncateToMicroseconds(now);
        var claim = new ProcessedMessage
        {
            MessageId = eventId,
            Type = eventType,
            ClaimedAt = now
        };
        db.ProcessedMessages.Add(claim);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            db.Entry(claim).State = EntityState.Detached;
            return new InboxClaimResult(InboxClaimOutcome.Claimed, now);
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex))
        {
            // Genuine duplicate key: a claim row already exists. Any other
            // DbUpdateException propagates for retry (see filter).
            db.Entry(claim).State = EntityState.Detached;
        }

        var existing = await db.ProcessedMessages
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.MessageId == eventId, cancellationToken);
        if (existing is null)
        {
            // Owner released the claim (work failed) between our insert and
            // this read; retry so a fresh claim can be inserted.
            return new InboxClaimResult(InboxClaimOutcome.InProgress);
        }

        switch (InboxLease.Decide(existing.ClaimedAt, existing.CompletedAt, now, lease))
        {
            case InboxClaimDecision.Completed:
                return new InboxClaimResult(InboxClaimOutcome.AlreadyCompleted);
            case InboxClaimDecision.InProgress:
                return new InboxClaimResult(InboxClaimOutcome.InProgress);
            default: // LeaseExpired: owner crashed; take over atomically.
                var taken = await db.ProcessedMessages
                    .Where(m => m.MessageId == eventId
                                && m.CompletedAt == null
                                && m.ClaimedAt == existing.ClaimedAt)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(m => m.ClaimedAt, now),
                        cancellationToken);
                return taken == 0
                    ? new InboxClaimResult(InboxClaimOutcome.InProgress)
                    : new InboxClaimResult(
                        InboxClaimOutcome.TakenOver, now, existing.ClaimedAt);
        }
    }

    public async Task<bool> CompleteAsync(
        Guid eventId, DateTimeOffset claimedAt, DateTimeOffset completedAt,
        CancellationToken cancellationToken = default)
    {
        // Stamp completion only if we still own the claim. 0 rows means the
        // lease expired mid-work and another delivery took over: the work
        // may run twice (at-least-once), which handlers must tolerate.
        var completed = await db.ProcessedMessages
            .Where(m => m.MessageId == eventId
                        && m.ClaimedAt == claimedAt
                        && m.CompletedAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    m => m.CompletedAt, InboxLease.TruncateToMicroseconds(completedAt)),
                cancellationToken);
        return completed > 0;
    }

    public async Task ReleaseAsync(
        Guid eventId, DateTimeOffset claimedAt,
        CancellationToken cancellationToken = default)
    {
        await db.ProcessedMessages
            .Where(m => m.MessageId == eventId
                        && m.ClaimedAt == claimedAt
                        && m.CompletedAt == null)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
