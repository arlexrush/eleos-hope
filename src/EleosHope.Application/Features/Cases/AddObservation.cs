using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Cases;

public sealed record AddObservationCommand(Guid CaseId, string Description, DateTimeOffset? ObservedAt = null);

public sealed class AddObservationHandler(
    ICareCaseRepository cases,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result> HandleAsync(
        AddObservationCommand command, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CasesReport,
            ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return authorized;

        var careCase = await cases.GetByIdAsync(command.CaseId, cancellationToken);
        if (careCase is null)
            return Result.Failure(ApplicationErrors.NotFound("Case"));
        if (careCase.ReportedByActorId != current.ActorId && !Authorization.IsEleosCoordinadorOrAdmin(current))
            return Result.Failure(ApplicationErrors.Forbidden("Only the reporting monitor or a coordinator can add observations."));

        var added = careCase.AddObservation(
            current.ActorId, command.ObservedAt ?? clock.UtcNow, command.Description);
        if (added.IsFailure)
            return added;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
