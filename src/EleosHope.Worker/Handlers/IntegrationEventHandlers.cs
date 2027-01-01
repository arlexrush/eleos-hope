using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Coordination;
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
        CoordinateCaseHandler coordinator,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CaseReported> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, async () =>
        {
            logger.LogInformation(
                "Case {CaseId} reported in {PublicArea}, urgency {Urgency}, {PeopleCount} people.",
                message.CaseId, message.PublicArea, message.Urgency, message.PeopleCount);
            // Coverage waves (Arlex, 2026-12-21): Eleos_Coordinador
            // proposes the nearest wave at once; full coverage expands
            // automatically as waves resolve.
            var result = await coordinator.HandleAsync(
                new CoordinateCaseCommand(message.CaseId), cancellationToken);
            // A failed coordination must not complete the inbox claim:
            // throwing releases it and Wolverine retries, instead of
            // losing the only trigger that proposes to providers.
            if (result.IsFailure)
                throw new InvalidOperationException(
                    $"Coverage coordination failed for case {message.CaseId}: {result.Error.Message}");
            else
                logger.LogInformation(
                    "Coverage for case {CaseId}: {State}, {Proposed} proposal(s) in this wave.",
                    message.CaseId, result.Value.Coverage.State,
                    result.Value.ProposedCommitmentIds.Count);
        });

    public static Task HandleAsync(
        CapacityPublished message, IInboxStore inbox, INotificationChannel notifications,
        CoordinateCaseHandler coordinator,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CapacityPublished> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, async () =>
        {
            logger.LogInformation(
                "Provider {ProviderId} published {Available} x {Resource} until {ExpiresAt:u}.",
                message.ProviderId, message.Available, message.Resource, message.ExpiresAt);
            // Full coverage over time: cases that found nobody viable
            // are retried when new capacity appears. Needs with a
            // pending wave are skipped inside the coordinator.
            var result = await coordinator.HandleActiveCasesAsync(cancellationToken);
            if (result.IsFailure)
                throw new InvalidOperationException(
                    $"Coverage retry failed: {result.Error.Message}");
            else if (result.Value > 0)
                logger.LogInformation(
                    "Coverage retry proposed {Proposed} commitment(s) for waiting cases.",
                    result.Value);
        });

    /// <summary>Proposal notice for the provider actor, with commitment id and legs.</summary>
    public static Task HandleAsync(
        CommitmentProposed message, IInboxStore inbox, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CommitmentProposed> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
            notifications.NotifyAsync(ActorNotification.Create(
                message.ProviderActorId,
                message.ReporterOwnOffer
                    ? NotificationKind.ReporterOwnOfferProposed
                    : NotificationKind.CommitmentProposed,
                message.EventId,
                message.CaseId, message.CommitmentId, message.PublicArea,
                message.ReporterOwnOffer
                    ? "Has publicado un recurso compatible con la incidencia " +
                      $"que reportaste en {message.PublicArea}. " +
                      "¿Quieres aportar tu recurso a la incidencia que reportaste? " +
                      $"{message.ReservedQuantity} unidad(es) quedarían reservadas. " +
                      "Eleos sigue buscando ayuda en paralelo, así que la " +
                      "incidencia no espera tu respuesta. " +
                      $"Acepta o rechaza antes de {message.ExpiresAt:u}; " +
                      "nunca sin tu sí, y decir que no no te penaliza."
                    : $"Eleos te propone un compromiso en {message.PublicArea}: " +
                      $"{message.ReservedQuantity} unidad(es)" +
                      (string.IsNullOrWhiteSpace(message.Resource)
                          ? ""
                          : $" de {message.Resource}") +
                      $" reservadas. Acepta o rechaza antes de {message.ExpiresAt:u}.",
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
        CoordinateCaseHandler coordinator,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CommitmentAccepted> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, async () =>
        {
            if (message.ReportedByActorId != Guid.Empty)
                await notifications.NotifyAsync(ActorNotification.Create(
                    message.ReportedByActorId, NotificationKind.CommitmentAccepted, message.EventId,
                    message.CaseId, message.CommitmentId, message.PublicArea,
                    message.ProviderActorId == message.ReportedByActorId
                        ? "Confirmaste aportar tu recurso a la incidencia que " +
                          $"reportaste en {message.PublicArea}. Esa parte de la " +
                          "necesidad queda cubierta por ti; Eleos sigue " +
                          "coordinando solo lo que falte."
                        : $"Buenas noticias: un proveedor aceptó el compromiso para tu " +
                          $"reporte en {message.PublicArea}. La ayuda está confirmada; " +
                          "consulta el estado del caso para ver quién trae qué y para cuándo.",
                    null, null, clock.UtcNow, null),
                    cancellationToken);
            // Partial acceptance: the uncovered remainder enters the
            // next wave now instead of waiting for a deadline.
            await CoordinateAsync(coordinator, message.CaseId, logger, cancellationToken);
        });

    /// <summary>Decline notice for the monitor; coordination mobilises another provider.</summary>
    public static Task HandleAsync(
        CommitmentDeclined message, IInboxStore inbox, INotificationChannel notifications,
        CoordinateCaseHandler coordinator,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CommitmentDeclined> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, async () =>
        {
            if (message.ReportedByActorId != Guid.Empty)
                await notifications.NotifyAsync(ActorNotification.Create(
                    message.ReportedByActorId, NotificationKind.CommitmentDeclined, message.EventId,
                    message.CaseId, message.CommitmentId, message.PublicArea,
                    message.ProviderActorId == message.ReportedByActorId
                        ? "No usarás tu recurso en la incidencia que reportaste " +
                          $"en {message.PublicArea}. No pasa nada y no te " +
                          "penaliza: Eleos sigue buscando otro proveedor."
                        : $"El proveedor invitado no pudo aceptar el compromiso para tu " +
                          $"reporte en {message.PublicArea}. La coordinación buscará otro proveedor.",
                    null, null, clock.UtcNow, null),
                    cancellationToken);
            // Next wave enters automatically (Arlex, 2026-12-21).
            await CoordinateAsync(coordinator, message.CaseId, logger, cancellationToken);
        });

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

    /// <summary>Departure notice for the reporting monitor (Arlex, 2026-12-29).</summary>
    public static Task HandleAsync(
        ResourceDepartureConfirmed message, IInboxStore inbox, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<ResourceDepartureConfirmed> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
            message.ReportedByActorId == Guid.Empty
                ? Task.CompletedTask
                : notifications.NotifyAsync(ActorNotification.Create(
                    message.ReportedByActorId, NotificationKind.ResourceDepartureConfirmed,
                    message.EventId, message.CaseId, message.CommitmentId, message.PublicArea,
                    message.ProviderActorId == message.ReportedByActorId
                        ? $"Confirmaste la salida de tu recurso hacia la incidencia que reportaste en {message.PublicArea}. Cuando llegue, confirma la llegada."
                        : $"Salida confirmada: el recurso para tu reporte en {message.PublicArea} ya salió y viene en camino. Cuando llegue, confirma la llegada con tu agente.",
                    null, null, clock.UtcNow, null),
                    cancellationToken));

    /// <summary>Arrival notice for the provider (Arlex, 2026-12-29).</summary>
    public static Task HandleAsync(
        ResourceArrivalConfirmed message, IInboxStore inbox, INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<ResourceArrivalConfirmed> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
            message.ProviderActorId == Guid.Empty
                ? Task.CompletedTask
                : notifications.NotifyAsync(ActorNotification.Create(
                    message.ProviderActorId, NotificationKind.ResourceArrivalConfirmed,
                    message.EventId, message.CaseId, message.CommitmentId, message.PublicArea,
                    message.ProviderActorId == message.ReportedByActorId
                        ? $"Confirmaste la llegada de tu recurso a la incidencia que reportaste en {message.PublicArea}. La incidencia seguirá visible un día más en tu consola."
                        : $"Llegada confirmada: el monitor confirmó que tu recurso llegó a la incidencia en {message.PublicArea}. Gracias por ayudar.",
                    null, null, clock.UtcNow, null),
                    cancellationToken));

    /// <summary>Question for the first household reporter: is the
    /// pending second member of your house? (Arlex, 2027-01-01).</summary>
    public static Task HandleAsync(
        FamilyMemberVerificationRequested message, IInboxStore inbox,
        INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<FamilyMemberVerificationRequested> logger,
        CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
            notifications.NotifyAsync(ActorNotification.Create(
                message.FirstReporterActorId,
                NotificationKind.FamilyMemberVerificationRequested,
                message.EventId, message.CaseId, null, message.PublicArea,
                $"¿{message.PendingDisplayName} es de tu casa? Reportó la " +
                $"misma incidencia de tu hogar en {message.PublicArea} y sus " +
                "requerimientos ya se sumaron al reporte sin acceso. " +
                "Pregúntale a tu persona y transmite solo su respuesta " +
                "explícita: confirm_family_member si es de tu casa " +
                "(quedará verificado con acceso al reporte del hogar) o " +
                "reject_family_member si no lo es (seguirá externo, sin " +
                $"ver nada de la familia). Si no respondes en media hora, " +
                "su reporte se anulará por completo, incluidos los " +
                $"requerimientos sumados. contributionId: {message.ContributionId}. " +
                "También puedes verlo con list_pending_family_verifications. " +
                "Nunca decidas por tu persona.",
                null, null, clock.UtcNow, null),
                cancellationToken));

    /// <summary>Decision notice for the second member: only the
    /// outcome for their own report (Arlex, 2027-01-01).</summary>
    public static Task HandleAsync(
        FamilyMemberVerificationDecided message, IInboxStore inbox,
        INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<FamilyMemberVerificationDecided> logger,
        CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
            notifications.NotifyAsync(ActorNotification.Create(
                message.PendingActorId,
                NotificationKind.FamilyMemberVerificationDecided,
                message.EventId,
                // The case id travels only once verified as a
                // member with access; rejected stays redacted.
                message.Confirmed ? message.CaseId : null,
                null, message.PublicArea,
                message.Confirmed
                    ? "El primer miembro de tu hogar confirmó que eres de " +
                      "su casa: ya eres miembro verificado del reporte " +
                      $"familiar en {message.PublicArea}, con acceso para " +
                      $"seguirlo con get_case_status (caseId: {message.CaseId})."
                    : "No se confirmó tu vínculo con el hogar: tus " +
                      "requerimientos siguen sumados al reporte y Eleos " +
                      "solo te informará del resultado de tu propio " +
                      "reporte, sin detalles de la familia.",
                null, null, clock.UtcNow, null),
                cancellationToken));

    /// <summary>Annulment notice for the second member: no
    /// answer within half an hour annulled their report
    /// entirely; only their own outcome, no family details and
    /// no case id (Arlex, 2027-01-01).</summary>
    public static Task HandleAsync(
        FamilyMemberVerificationAnnulled message, IInboxStore inbox,
        INotificationChannel notifications,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<FamilyMemberVerificationAnnulled> logger,
        CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, () =>
            notifications.NotifyAsync(ActorNotification.Create(
                message.PendingActorId,
                NotificationKind.FamilyMemberVerificationAnnulled,
                message.EventId, null, null, message.PublicArea,
                "El primer miembro del hogar no respondió en " +
                "media hora si eres de su casa, así que tu " +
                "reporte quedó anulado por completo, incluidos " +
                "los requerimientos que se habían sumado al " +
                "reporte familiar. Nunca tuviste acceso a ese " +
                "reporte. Si la necesidad sigue, repórtala otra " +
                "vez y Eleos preguntará de nuevo. " +
                $"contributionId: {message.ContributionId}.",
                null, null, clock.UtcNow, null),
                cancellationToken));

    public static Task HandleAsync(
        CommitmentExpired message, IInboxStore inbox, INotificationChannel notifications,
        CoordinateCaseHandler coordinator,
        IClock clock, IOptions<WorkerOptions> options,
        ILogger<CommitmentExpired> logger, CancellationToken cancellationToken) =>
        OnceAsync(inbox, message, clock, Lease(options), logger, cancellationToken, async () =>
        {
            logger.LogInformation(
                "Commitment {CommitmentId} expired unanswered; capacity released, case {CaseId} enters the next coverage wave.",
                message.CommitmentId, message.CaseId);
            // Response window elapsed with no answer: expand the wave.
            await CoordinateAsync(coordinator, message.CaseId, logger, cancellationToken);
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

    private static async Task CoordinateAsync(
        CoordinateCaseHandler coordinator, Guid caseId, ILogger logger,
        CancellationToken cancellationToken)
    {
        var result = await coordinator.HandleAsync(
            new CoordinateCaseCommand(caseId), cancellationToken);
        if (result.IsFailure)
            throw new InvalidOperationException(
                $"Coverage coordination failed for case {caseId}: {result.Error.Message}");
        else
            logger.LogInformation(
                "Coverage for case {CaseId}: {State}, {Proposed} proposal(s) in this wave.",
                caseId, result.Value.Coverage.State, result.Value.ProposedCommitmentIds.Count);
    }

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
