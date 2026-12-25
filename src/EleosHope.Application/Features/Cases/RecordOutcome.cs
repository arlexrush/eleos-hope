using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Cases;

public sealed record RecordOutcomeCommand(Guid CaseId, string? Outcome, string? ClosureReason = null);

public sealed record RecordOutcomeResponse(Guid CaseId, CaseStatus Status);

public sealed class RecordOutcomeHandler(
    ICareCaseRepository cases,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<RecordOutcomeResponse>> HandleAsync(
        RecordOutcomeCommand command, CancellationToken cancellationToken = default)
    {
        var authorized = current.HasScope(Scopes.CoordinationManage)
            ? Authorization.Require(current, Scopes.CoordinationManage,
                ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador)
            : Authorization.Require(current, Scopes.CasesReport,
                ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<RecordOutcomeResponse>(authorized.Error);

        var careCase = await cases.GetByIdAsync(command.CaseId, cancellationToken);
        if (careCase is null)
            return Result.Failure<RecordOutcomeResponse>(ApplicationErrors.NotFound("Case"));
        if (careCase.ReportedByActorId != current.ActorId && !Authorization.IsEleosCoordinadorOrAdmin(current))
            return Result.Failure<RecordOutcomeResponse>(
                ApplicationErrors.Forbidden("Only the reporting monitor or a coordinator can close this case."));

        var closed = careCase.Close(command.Outcome, command.ClosureReason);
        if (closed.IsFailure)
            return Result.Failure<RecordOutcomeResponse>(closed.Error);

        // Outbox: publish before saving so the event row shares the transaction.
        if (careCase.Outcome is not null)
            await events.PublishAsync(new OutcomeRecorded(
                Guid.NewGuid(), clock.UtcNow, careCase.Id, careCase.Outcome), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success(new RecordOutcomeResponse(careCase.Id, careCase.Status));
    }
}
