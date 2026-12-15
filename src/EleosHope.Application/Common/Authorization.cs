using EleosHope.Application.Abstractions;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Common;

/// <summary>
/// Scope + role gate shared by slices. Resource ownership is checked in each
/// handler, where the aggregate is known. Administrators pass role checks but
/// still need the scope in their mandate.
/// </summary>
public static class Authorization
{
    public static Result Require(ICurrentActor current, string scope, params ActorRole[] roles)
    {
        if (current.ActorId == Guid.Empty)
            return Result.Failure(ApplicationErrors.Forbidden("No authenticated actor."));
        if (!current.HasScope(scope))
            return Result.Failure(ApplicationErrors.Forbidden($"Missing scope '{scope}'."));
        if (roles.Length > 0 && current.Role != ActorRole.Administrator && !roles.Contains(current.Role))
            return Result.Failure(ApplicationErrors.Forbidden($"Role '{current.Role}' cannot perform this operation."));
        return Result.Success();
    }

    public static bool IsCoordinatorOrAdmin(ICurrentActor current) =>
        current.Role is ActorRole.Coordinator or ActorRole.Administrator;
}
