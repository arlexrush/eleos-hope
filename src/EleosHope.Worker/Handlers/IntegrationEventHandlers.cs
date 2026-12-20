using EleosHope.Application.Abstractions;
using EleosHope.Application.IntegrationEvents;
using System.Text.Json;
using EleosHope.Domain.Notifications.Aggregates;
using EleosHope.Domain.Notifications.Enums;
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
/// Commitment events become notices in the recipient actor's inbox
/// (provider for proposals, monitor for confirmations/declines) through
/// <see cref="INotificationChannel"/>; the rest is a structured log.
/// </summary>
public static class IntegrationEventHandler
{
    public static Task HandleAsync(
        CaseReported message, IInboxStore inbox, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CaseReported> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
        {
            logger.LogInformation(
                "Case {CaseId} reported in {PublicArea}, urgency {Urgency}, {PeopleCount} people.",
                message.CaseId, message.PublicArea, message.Urgency, message.PeopleCount);
            return Task.CompletedTask;
        });

    public static Task HandleAsync(
        CapacityPublished message, IInboxStore inbox, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CapacityPublished> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
        {
            logger.LogInformation(
                "Provider {ProviderId} published {Available} x {Resource} until {ExpiresAt:u}.",
                message.ProviderId, message.Available, message.Resource, message.ExpiresAt);
            return Task.CompletedTask;
        });

    /// <summary>Proposal notice for the provider actor, with commitment id and legs.</summary>
    public static Task HandleAsync(
        CommitmentProposed message, IInboxStore inbox, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CommitmentProposed> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
            notifications.NotifyAsync(ActorNotification.Create(
                message.ProviderActorId, NotificationKind.CommitmentProposed, message.EventId,
                message.CaseId, message.CommitmentId, message.PublicArea,
                $"Eleos te propone un compromiso en {message.PublicArea}: " +
                $"{message.ReservedQuantity} unidad(es) reservadas. " +
                $"Acepta o rechaza antes de {message.ExpiresAt:u}.",
                JsonSerializer.Serialize(message.Legs.Select(l => new
                {
                    ownerActorId = l.OwnerActorId,
                    description = l.Description,
                    dueAt = l.DueAt
                })),
                message.ReservedQuantity, clock.UtcNow, message.ExpiresAt),
                cancellationToken));

    /// <summary>Confirmation notice for the monitor who reported the case.</summary>
    public static Task HandleAsync(
        CommitmentAccepted message, IInboxStore inbox, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CommitmentAccepted> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
            message.ReportedByActorId == Guid.Empty
                ? Task.CompletedTask
                : notifications.NotifyAsync(ActorNotification.Create(
                    message.ReportedByActorId, NotificationKind.CommitmentAccepted, message.EventId,
                    message.CaseId, message.CommitmentId, message.PublicArea,
                    $"Buenas noticias: un proveedor aceptó el compromiso para tu " +
                    $"reporte en {message.PublicArea}. La ayuda está confirmada; " +
                    "consulta el estado del caso para ver quién trae qué y para cuándo.",
                    null, null, clock.UtcNow, null),
                    cancellationToken));

    /// <summary>Decline notice for the monitor; coordination mobilises another provider.</summary>
    public static Task HandleAsync(
        CommitmentDeclined message, IInboxStore inbox, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CommitmentDeclined> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
            message.ReportedByActorId == Guid.Empty
                ? Task.CompletedTask
                : notifications.NotifyAsync(ActorNotification.Create(
                    message.ReportedByActorId, NotificationKind.CommitmentDeclined, message.EventId,
                    message.CaseId, message.CommitmentId, message.PublicArea,
                    $"El proveedor invitado no pudo aceptar el compromiso para tu " +
                    $"reporte en {message.PublicArea}. La coordinación buscará otro proveedor.",
                    null, null, clock.UtcNow, null),
                    cancellationToken));

    /// <summary>Nearby alert for the monitor waiting at the scene, once per commitment.</summary>
    public static Task HandleAsync(
        ResourceNearby message, IInboxStore inbox, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<ResourceNearby> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
            message.ReportedByActorId == Guid.Empty
                ? Task.CompletedTask
                : notifications.NotifyAsync(ActorNotification.Create(
                    message.ReportedByActorId, NotificationKind.ResourceNearby, message.EventId,
                    message.CaseId, message.CommitmentId, message.PublicArea,
                    $"Ayuda en camino: un recurso comprometido para tu reporte en " +
                    $"{message.PublicArea} está cerca. Llega en unos {message.EtaMinutes} min " +
                    "(estimación).",
                    null, null, clock.UtcNow, null),
                    cancellationToken));

    public static Task HandleAsync(
        CommitmentExpired message, IInboxStore inbox, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CommitmentExpired> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
        {
            logger.LogInformation(
                "Commitment {CommitmentId} expired unanswered; capacity released, case {CaseId} needs a new invitation.",
                message.CommitmentId, message.CaseId);
            return Task.CompletedTask;
        });

    public static Task HandleAsync(
        OutcomeRecorded message, IInboxStore inbox, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<OutcomeRecorded> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
        {
            logger.LogInformation(
                "Case {CaseId} outcome: {Outcome}.", message.CaseId, message.Outcome);
            return Task.CompletedTask;
        });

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
