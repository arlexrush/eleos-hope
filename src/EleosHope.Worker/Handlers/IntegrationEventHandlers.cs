using EleosHope.Application.IntegrationEvents;
using EleosHope.Infrastructure.Persistence;
using EleosHope.Worker.Services;
using Microsoft.EntityFrameworkCore;

namespace EleosHope.Worker.Handlers;

/// <summary>
/// Idempotent consumers for the integration events published by the outbox
/// relay. Delivery is at-least-once, so every handler first claims the event
/// in the inbox (<c>processed_messages</c>, unique message id); a redelivery
/// finds the claim and does nothing. If the work fails, the claim is removed
/// and the exception propagates so Wolverine retries with cooldown and
/// finally dead-letters. For now the work is a structured log plus the
/// notification hook; no external sends yet.
/// </summary>
public static class IntegrationEventHandlers
{
    public static Task HandleAsync(
        CaseReported message, EleosHopeDbContext db, INotificationChannel notifications,
        ILogger<CaseReported> logger, CancellationToken cancellationToken) =>
        OnceAsync(db, message, logger, cancellationToken, () =>
            notifications.NotifyAsync("case-reported",
                $"Case {message.CaseId} reported in {message.PublicArea}, urgency {message.Urgency}, {message.PeopleCount} people.",
                cancellationToken));

    public static Task HandleAsync(
        CapacityPublished message, EleosHopeDbContext db, INotificationChannel notifications,
        ILogger<CapacityPublished> logger, CancellationToken cancellationToken) =>
        OnceAsync(db, message, logger, cancellationToken, () =>
            notifications.NotifyAsync("capacity-published",
                $"Provider {message.ProviderId} published {message.Available} x {message.Resource} until {message.ExpiresAt:u}.",
                cancellationToken));

    public static Task HandleAsync(
        CommitmentAccepted message, EleosHopeDbContext db, INotificationChannel notifications,
        ILogger<CommitmentAccepted> logger, CancellationToken cancellationToken) =>
        OnceAsync(db, message, logger, cancellationToken, () =>
            notifications.NotifyAsync("commitment-accepted",
                $"Commitment {message.CommitmentId} accepted by provider {message.ProviderId} for case {message.CaseId}.",
                cancellationToken));

    public static Task HandleAsync(
        CommitmentExpired message, EleosHopeDbContext db, INotificationChannel notifications,
        ILogger<CommitmentExpired> logger, CancellationToken cancellationToken) =>
        OnceAsync(db, message, logger, cancellationToken, () =>
            notifications.NotifyAsync("commitment-expired",
                $"Commitment {message.CommitmentId} expired unanswered; capacity released, case {message.CaseId} needs a new invitation.",
                cancellationToken));

    public static Task HandleAsync(
        OutcomeRecorded message, EleosHopeDbContext db, INotificationChannel notifications,
        ILogger<OutcomeRecorded> logger, CancellationToken cancellationToken) =>
        OnceAsync(db, message, logger, cancellationToken, () =>
            notifications.NotifyAsync("outcome-recorded",
                $"Case {message.CaseId} outcome: {message.Outcome}.",
                cancellationToken));

    private static async Task OnceAsync<TEvent>(
        EleosHopeDbContext db, TEvent message, ILogger logger,
        CancellationToken cancellationToken, Func<Task> work)
        where TEvent : IIntegrationEvent
    {
        var claim = new ProcessedMessage
        {
            MessageId = message.EventId,
            Type = typeof(TEvent).FullName!,
            ProcessedAt = DateTimeOffset.UtcNow
        };
        db.ProcessedMessages.Add(claim);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Unique message id already present: this is a redelivery.
            db.Entry(claim).State = EntityState.Detached;
            logger.LogInformation(
                "Duplicate {EventType} {EventId} ignored (inbox).", typeof(TEvent).Name, message.EventId);
            return;
        }

        try
        {
            logger.LogInformation(
                "Handling {EventType} {EventId} occurred {OccurredAt:u}.",
                typeof(TEvent).Name, message.EventId, message.OccurredAt);
            await work();
        }
        catch
        {
            // Release the claim so the Wolverine retry can do the work.
            db.ProcessedMessages.Remove(claim);
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
    }
}
