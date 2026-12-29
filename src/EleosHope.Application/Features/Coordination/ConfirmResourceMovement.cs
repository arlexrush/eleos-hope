using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Coordination;

public sealed record ConfirmResourceDepartureCommand(Guid CommitmentId);

public sealed record ConfirmResourceArrivalCommand(Guid CommitmentId);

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
/// notices; repeats are idempotent and notify nobody again.
/// </summary>
public sealed class ConfirmResourceDepartureHandler(
    ICareCaseRepository cases,
    ICommitmentRepository commitments,
    IProviderRepository providers,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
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
        var now = clock.UtcNow;
        var confirmed = commitment.ConfirmDeparture(now);
        if (confirmed.IsFailure)
            return Result.Failure<ResourceMovementResponse>(confirmed.Error);

        if (confirmed.Value)
        {
            var careCase = await cases.GetByIdAsync(commitment.CaseId, cancellationToken);
            var provider = await providers.GetByIdAsync(commitment.ProviderId, cancellationToken);
            await events.PublishAsync(new ResourceDepartureConfirmed(
                Guid.NewGuid(), now, commitment.Id, commitment.CaseId, commitment.ProviderId,
                careCase?.ReportedByActorId ?? Guid.Empty,
                careCase?.PublicLocation.Area ?? string.Empty,
                provider?.ActorId ?? Guid.Empty), cancellationToken);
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

        var now = clock.UtcNow;
        var confirmed = commitment.ConfirmArrival(now);
        if (confirmed.IsFailure)
            return Result.Failure<ResourceMovementResponse>(confirmed.Error);

        if (confirmed.Value)
        {
            var provider = await providers.GetByIdAsync(commitment.ProviderId, cancellationToken);
            await events.PublishAsync(new ResourceArrivalConfirmed(
                Guid.NewGuid(), now, commitment.Id, commitment.CaseId, commitment.ProviderId,
                careCase.ReportedByActorId,
                careCase.PublicLocation.Area,
                provider?.ActorId ?? Guid.Empty), cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return Result.Success(new ResourceMovementResponse(
            commitment.Id, commitment.CaseId, commitment.Status,
            "llegada_confirmada", commitment.DepartureConfirmedAt,
            commitment.ArrivalConfirmedAt, AlreadyConfirmed: !confirmed.Value));
    }
}
