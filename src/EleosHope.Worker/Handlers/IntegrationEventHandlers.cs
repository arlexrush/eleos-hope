using EleosHope.Application.Abstractions;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Worker.Services;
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
/// relay. Handlers are thin: message + Application ports only
/// (<see cref="IInboxStore"/>, <see cref="IClock"/>) plus the notification
/// hook. No EF, no DbContext, no database details — those live behind the
/// port in Infrastructure. Delivery is at-least-once; only a completed
/// inbox claim suppresses a redelivery (see <see cref="IInboxStore"/>).
/// For now the work is a structured log plus the notification hook; no
/// external sends yet.
/// </summary>
public static class IntegrationEventHandler
{
    public static Task HandleAsync(
        CaseReported message, IInboxStore inbox, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CaseReported> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
            notifications.NotifyAsync("case-reported",
                $"Case {message.CaseId} reported in {message.PublicArea}, urgency {message.Urgency}, {message.PeopleCount} people.",
                cancellationToken));

    public static Task HandleAsync(
        CapacityPublished message, IInboxStore inbox, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CapacityPublished> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
            notifications.NotifyAsync("capacity-published",
                $"Provider {message.ProviderId} published {message.Available} x {message.Resource} until {message.ExpiresAt:u}.",
                cancellationToken));

    public static Task HandleAsync(
        CommitmentAccepted message, IInboxStore inbox, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CommitmentAccepted> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
            notifications.NotifyAsync("commitment-accepted",
                $"Commitment {message.CommitmentId} accepted by provider {message.ProviderId} for case {message.CaseId}.",
                cancellationToken));

    public static Task HandleAsync(
        CommitmentExpired message, IInboxStore inbox, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CommitmentExpired> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
            notifications.NotifyAsync("commitment-expired",
                $"Commitment {message.CommitmentId} expired unanswered; capacity released, case {message.CaseId} needs a new invitation.",
                cancellationToken));

    public static Task HandleAsync(
        OutcomeRecorded message, IInboxStore inbox, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<OutcomeRecorded> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
            notifications.NotifyAsync("outcome-recorded",
                $"Case {message.CaseId} outcome: {message.Outcome}.",
                cancellationToken));

    private static TimeSpan Lease(IOptions<WorkerOptions> options) =>
        TimeSpan.FromSeconds(Math.Max(10, options.Value.InboxLeaseSeconds));

    private static async Task OnceAsync<TEvent>(
        IInboxStore inbox, TEvent message, IClock clock, TimeSpan lease, ILogger logger,
        CancellationToken cancellationToken, Func<Task> work)
        where TEvent : IIntegrationEvent
    {
        var claim = await inbox.ClaimAsync(
            message.EventId, typeof(TEvent).FullName!, clock.UtcNow, lease, cancellationToken);
        switch (claim.Outcome)
        {
            case InboxClaimOutcome.AlreadyCompleted:
                logger.LogInformation(
                    "Duplicate {EventType} {EventId} ignored (inbox, already completed).",
                    typeof(TEvent).Name, message.EventId);
                return;
            case InboxClaimOutcome.InProgress:
                throw new InboxClaimInProgressException(message.EventId);
            case InboxClaimOutcome.TakenOver:
                logger.LogWarning(
                    "Took over expired inbox lease for {EventType} {EventId} (claimed {ClaimedAt:u}).",
                    typeof(TEvent).Name, message.EventId, claim.PreviousClaimedAt);
                break;
        }
        var claimedAt = claim.ClaimedAt!.Value;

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
                await inbox.ReleaseAsync(message.EventId, claimedAt, CancellationToken.None);
            }
            catch (Exception releaseFailure)
            {
                logger.LogWarning(releaseFailure,
                    "Could not release inbox claim for {EventId}; lease expiry will recover it.",
                    message.EventId);
            }
            throw;
        }

        if (!await inbox.CompleteAsync(message.EventId, claimedAt, clock.UtcNow, cancellationToken))
            logger.LogWarning(
                "Inbox lease for {EventType} {EventId} was taken over during handling; work may duplicate.",
                typeof(TEvent).Name, message.EventId);
    }
}
