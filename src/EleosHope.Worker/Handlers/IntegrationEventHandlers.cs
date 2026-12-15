using EleosHope.Application.Abstractions;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Infrastructure.Persistence;
using EleosHope.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EleosHope.Worker.Handlers;

/// <summary>
/// Thrown when a redelivery finds an inbox claim that is still within its
/// lease: the owner may be working (or crashed moments ago). Wolverine's
/// cooldown retries land after the lease expires, when the retry either sees
/// the claim completed or takes it over. Never ack-and-ignore here: if the
/// owner crashed, ignoring would suppress the work forever.
/// </summary>
public sealed class InboxClaimInProgressException(Guid eventId)
    : InvalidOperationException(
        $"Inbox claim for event {eventId} is still in progress; retry after the lease.");

/// <summary>
/// Idempotent consumers for the integration events published by the outbox
/// relay. Delivery is at-least-once, so every handler claims the event in the
/// inbox (<c>processed_messages</c>) under a lease before doing the work and
/// stamps completion afterwards (see <see cref="ProcessedMessage"/> for the
/// semantics). Only a completed claim suppresses a redelivery; a crashed
/// owner's expired lease is taken over, and only a genuine unique-violation
/// (PostgreSQL 23505) is treated as "claim already exists" — any other
/// database failure propagates so Wolverine retries. For now the work is a
/// structured log plus the notification hook; no external sends yet.
/// </summary>
public static class IntegrationEventHandlers
{
    public static Task HandleAsync(
        CaseReported message, EleosHopeDbContext db, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CaseReported> logger, CancellationToken cancellationToken) =>
        OnceAsync(db, message, clock, Lease(options), logger, cancellationToken, () =>
            notifications.NotifyAsync("case-reported",
                $"Case {message.CaseId} reported in {message.PublicArea}, urgency {message.Urgency}, {message.PeopleCount} people.",
                cancellationToken));

    public static Task HandleAsync(
        CapacityPublished message, EleosHopeDbContext db, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CapacityPublished> logger, CancellationToken cancellationToken) =>
        OnceAsync(db, message, clock, Lease(options), logger, cancellationToken, () =>
            notifications.NotifyAsync("capacity-published",
                $"Provider {message.ProviderId} published {message.Available} x {message.Resource} until {message.ExpiresAt:u}.",
                cancellationToken));

    public static Task HandleAsync(
        CommitmentAccepted message, EleosHopeDbContext db, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CommitmentAccepted> logger, CancellationToken cancellationToken) =>
        OnceAsync(db, message, clock, Lease(options), logger, cancellationToken, () =>
            notifications.NotifyAsync("commitment-accepted",
                $"Commitment {message.CommitmentId} accepted by provider {message.ProviderId} for case {message.CaseId}.",
                cancellationToken));

    public static Task HandleAsync(
        CommitmentExpired message, EleosHopeDbContext db, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CommitmentExpired> logger, CancellationToken cancellationToken) =>
        OnceAsync(db, message, clock, Lease(options), logger, cancellationToken, () =>
            notifications.NotifyAsync("commitment-expired",
                $"Commitment {message.CommitmentId} expired unanswered; capacity released, case {message.CaseId} needs a new invitation.",
                cancellationToken));

    public static Task HandleAsync(
        OutcomeRecorded message, EleosHopeDbContext db, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<OutcomeRecorded> logger, CancellationToken cancellationToken) =>
        OnceAsync(db, message, clock, Lease(options), logger, cancellationToken, () =>
            notifications.NotifyAsync("outcome-recorded",
                $"Case {message.CaseId} outcome: {message.Outcome}.",
                cancellationToken));

    private static TimeSpan Lease(IOptions<WorkerOptions> options) =>
        TimeSpan.FromSeconds(Math.Max(10, options.Value.InboxLeaseSeconds));

    private static async Task OnceAsync<TEvent>(
        EleosHopeDbContext db, TEvent message, IClock clock, TimeSpan lease, ILogger logger,
        CancellationToken cancellationToken, Func<Task> work)
        where TEvent : IIntegrationEvent
    {
        var claimedAt = await ClaimAsync(db, message, clock, lease, logger, cancellationToken);
        if (claimedAt is null)
            return; // Completed earlier: true duplicate.

        try
        {
            logger.LogInformation(
                "Handling {EventType} {EventId} occurred {OccurredAt:u}.",
                typeof(TEvent).Name, message.EventId, message.OccurredAt);
            await work();
        }
        catch
        {
            // Release only our own claim so the Wolverine retry can redo the
            // work immediately; if the release itself fails, the lease expiry
            // still recovers the event, so never mask the original failure.
            try
            {
                await db.ProcessedMessages
                    .Where(m => m.MessageId == message.EventId
                                && m.ClaimedAt == claimedAt.Value
                                && m.CompletedAt == null)
                    .ExecuteDeleteAsync(CancellationToken.None);
            }
            catch (Exception releaseFailure)
            {
                logger.LogWarning(releaseFailure,
                    "Could not release inbox claim for {EventId}; lease expiry will recover it.",
                    message.EventId);
            }
            throw;
        }

        // Stamp completion only if we still own the claim. 0 rows means the
        // lease expired mid-work and another delivery took over: the work may
        // run twice (at-least-once), which handlers must tolerate.
        var completed = await db.ProcessedMessages
            .Where(m => m.MessageId == message.EventId
                        && m.ClaimedAt == claimedAt.Value
                        && m.CompletedAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    m => m.CompletedAt, InboxLease.TruncateToMicroseconds(clock.UtcNow)),
                cancellationToken);
        if (completed == 0)
            logger.LogWarning(
                "Inbox lease for {EventType} {EventId} was taken over during handling; work may duplicate.",
                typeof(TEvent).Name, message.EventId);
    }

    /// <summary>
    /// Claims the event, returning our claim timestamp (the ownership token
    /// for completion/release), or null when the event was already completed.
    /// Throws <see cref="InboxClaimInProgressException"/> when another owner
    /// holds a fresh lease, so Wolverine retries instead of acking.
    /// </summary>
    private static async Task<DateTimeOffset?> ClaimAsync<TEvent>(
        EleosHopeDbContext db, TEvent message, IClock clock, TimeSpan lease, ILogger logger,
        CancellationToken cancellationToken)
        where TEvent : IIntegrationEvent
    {
        var now = InboxLease.TruncateToMicroseconds(clock.UtcNow);
        var claim = new ProcessedMessage
        {
            MessageId = message.EventId,
            Type = typeof(TEvent).FullName!,
            ClaimedAt = now
        };
        db.ProcessedMessages.Add(claim);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            db.Entry(claim).State = EntityState.Detached;
            return now;
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex))
        {
            // Genuine duplicate key: a claim row already exists. Any other
            // DbUpdateException propagates for Wolverine retry (see filter).
            db.Entry(claim).State = EntityState.Detached;
        }

        var existing = await db.ProcessedMessages
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.MessageId == message.EventId, cancellationToken);
        if (existing is null)
        {
            // Owner released the claim (work failed) between our insert and
            // this read; retry so a fresh claim can be inserted.
            throw new InboxClaimInProgressException(message.EventId);
        }

        switch (InboxLease.Decide(existing.ClaimedAt, existing.CompletedAt, now, lease))
        {
            case InboxClaimDecision.Completed:
                logger.LogInformation(
                    "Duplicate {EventType} {EventId} ignored (inbox, already completed).",
                    typeof(TEvent).Name, message.EventId);
                return null;
            case InboxClaimDecision.InProgress:
                throw new InboxClaimInProgressException(message.EventId);
            default: // LeaseExpired: owner crashed before completing; take over atomically.
                var taken = await db.ProcessedMessages
                    .Where(m => m.MessageId == message.EventId
                                && m.CompletedAt == null
                                && m.ClaimedAt == existing.ClaimedAt)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(m => m.ClaimedAt, now),
                        cancellationToken);
                if (taken == 0)
                    throw new InboxClaimInProgressException(message.EventId);
                logger.LogWarning(
                    "Took over expired inbox lease for {EventType} {EventId} (claimed {ClaimedAt:u}).",
                    typeof(TEvent).Name, message.EventId, existing.ClaimedAt);
                return now;
        }
    }
}
