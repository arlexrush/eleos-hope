using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Audit.Aggregates;
using EleosHope.Domain.Audit.Enums;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Notifications.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Coordination;

/// <summary>
/// Channel defaults to the person's agent: today both confirmations
/// arrive as MCP tool calls from that agent, and the audit records
/// exactly that. A future Telegram/console entry point passes its own
/// channel instead of impersonating the agent.
/// </summary>
public sealed record ConfirmResourceDepartureCommand(
    Guid CommitmentId, ConfirmationChannel Channel = ConfirmationChannel.Agent);

public sealed record ConfirmResourceArrivalCommand(
    Guid CommitmentId, ConfirmationChannel Channel = ConfirmationChannel.Agent);

/// <summary>
/// Human state after a movement confirmation. AlreadyConfirmed is true
/// when the confirmation already existed (idempotent repeat): nothing
/// changed and no notification was generated again.
/// </summary>
public sealed record ResourceMovementResponse(
    Guid CommitmentId,
    Guid CaseId,
    CommitmentStatus Status,
    string HumanState,
    DateTimeOffset? DepartureConfirmedAt,
    DateTimeOffset? ArrivalConfirmedAt,
    bool AlreadyConfirmed);

/// <summary>
/// Departure/arrival confirmations per resource (Arlex, 2026-12-29):
/// «el proveedor le dice a su agente que confirma la salida del
/// recurso, y el monitor le dice a su agente que llegó el recurso,
/// ambos agentes confirman en el sistema, se generan las
/// notificaciones». Only the commitment's provider confirms departure;
/// only the reporting monitor confirms arrival. Each first
/// confirmation publishes one integration event (outbox, same
/// transaction) that the Worker turns into inbox + email/Telegram
/// notices; repeats are idempotent and notify nobody again. Every
/// real transition also appends one immutable audit entry (who, in
/// which capacity, previous/new status, server time, channel and the
/// notification generated) in the same transaction; repeats append
/// nothing, because the audit records transitions, not attempts.
/// </summary>
public sealed class ConfirmResourceDepartureHandler(
    ICareCaseRepository cases,
    ICommitmentRepository commitments,
    IProviderRepository providers,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    IConfirmationAuditLog audit,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<ResourceMovementResponse>> HandleAsync(
        ConfirmResourceDepartureCommand command, CancellationToken cancellationToken = default)
    {
        // Same gate as accept/decline: the invited provider (or admin).
        var loaded = await CommitmentResponder.LoadForResponderAsync(
            command.CommitmentId, commitments, providers, current, cancellationToken);
        if (loaded.IsFailure)
            return Result.Failure<ResourceMovementResponse>(loaded.Error);

        var commitment = loaded.Value;
        var previousStatus = commitment.Status;
        var now = clock.UtcNow;
        var confirmed = commitment.ConfirmDeparture(now);
        if (confirmed.IsFailure)
            return Result.Failure<ResourceMovementResponse>(confirmed.Error);

        if (confirmed.Value)
        {
            var careCase = await cases.GetByIdAsync(commitment.CaseId, cancellationToken);
            var provider = await providers.GetByIdAsync(commitment.ProviderId, cancellationToken);
            var eventId = Guid.NewGuid();
            var recipientActorId = careCase?.ReportedByActorId ?? Guid.Empty;
            await events.PublishAsync(new ResourceDepartureConfirmed(
                eventId, now, commitment.Id, commitment.CaseId, commitment.ProviderId,
                recipientActorId,
                careCase?.PublicLocation.Area ?? string.Empty,
                provider?.ActorId ?? Guid.Empty), cancellationToken);
            await audit.AppendAsync(ConfirmationAuditEntry.Record(
                ConfirmationKind.Departure, commitment.Id, commitment.CaseId,
                commitment.ProviderId, commitment.OfferId, current.ActorId,
                current.Role.Has(ActorRole.Administrator)
                    && provider?.ActorId != current.ActorId
                    ? ConfirmerRole.Administrator
                    : ConfirmerRole.Provider,
                previousStatus, commitment.Status, now, command.Channel,
                eventId, NotificationKind.ResourceDepartureConfirmed,
                recipientActorId), cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return Result.Success(new ResourceMovementResponse(
            commitment.Id, commitment.CaseId, commitment.Status,
            "salida_confirmada", commitment.DepartureConfirmedAt,
            commitment.ArrivalConfirmedAt, AlreadyConfirmed: !confirmed.Value));
    }
}

public sealed class ConfirmResourceArrivalHandler(
    ICareCaseRepository cases,
    ICommitmentRepository commitments,
    IProviderRepository providers,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    IConfirmationAuditLog audit,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<ResourceMovementResponse>> HandleAsync(
        ConfirmResourceArrivalCommand command, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CasesReadOwn,
            ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<ResourceMovementResponse>(authorized.Error);

        var commitment = await commitments.GetByIdAsync(command.CommitmentId, cancellationToken);
        if (commitment is null)
            return Result.Failure<ResourceMovementResponse>(
                ApplicationErrors.NotFound("Commitment"));
        var careCase = await cases.GetByIdAsync(commitment.CaseId, cancellationToken);
        if (careCase is null)
            return Result.Failure<ResourceMovementResponse>(
                ApplicationErrors.NotFound("Case"));
        if (careCase.ReportedByActorId != current.ActorId
            && !current.Role.Has(ActorRole.Administrator))
            return Result.Failure<ResourceMovementResponse>(
                ApplicationErrors.Forbidden(
                    "Only the reporting monitor can confirm this resource arrived."));

        var previousStatus = commitment.Status;
        var now = clock.UtcNow;
        var confirmed = commitment.ConfirmArrival(now);
        if (confirmed.IsFailure)
            return Result.Failure<ResourceMovementResponse>(confirmed.Error);

        if (confirmed.Value)
        {
            var provider = await providers.GetByIdAsync(commitment.ProviderId, cancellationToken);
            var eventId = Guid.NewGuid();
            var recipientActorId = provider?.ActorId ?? Guid.Empty;
            await events.PublishAsync(new ResourceArrivalConfirmed(
                eventId, now, commitment.Id, commitment.CaseId, commitment.ProviderId,
                careCase.ReportedByActorId,
                careCase.PublicLocation.Area,
                recipientActorId), cancellationToken);
            await audit.AppendAsync(ConfirmationAuditEntry.Record(
                ConfirmationKind.Arrival, commitment.Id, commitment.CaseId,
                commitment.ProviderId, commitment.OfferId, current.ActorId,
                careCase.ReportedByActorId == current.ActorId
                    ? ConfirmerRole.Monitor
                    : ConfirmerRole.Administrator,
                previousStatus, commitment.Status, now, command.Channel,
                eventId, NotificationKind.ResourceArrivalConfirmed,
                recipientActorId), cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return Result.Success(new ResourceMovementResponse(
            commitment.Id, commitment.CaseId, commitment.Status,
            "llegada_confirmada", commitment.DepartureConfirmedAt,
            commitment.ArrivalConfirmedAt, AlreadyConfirmed: !confirmed.Value));
    }
}
