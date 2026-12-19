using EleosHope.Application.Abstractions;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Common;

/// <summary>
/// Scope + attribute gate shared by slices. Monitor/Provider are
/// combinable volunteer attributes (every volunteer carries both), so a
/// check passes when the actor holds any of the listed attributes.
/// Eleos_Coordinador (the coordinating software itself) and Administrator
/// (the owner's bootstrap key) are separate privileged roles;
/// administrators pass attribute checks but still need the scope in
/// their mandate, and coordination stays closed to volunteers because
/// their mandate never carries coordination:manage. Resource ownership
/// is checked in each handler, where the aggregate is known.
/// </summary>
public static class Authorization
{
    public static Result Require(ICurrentActor current, string scope, params ActorRole[] roles)
    {
        if (current.ActorId == Guid.Empty)
            return Result.Failure(ApplicationErrors.Forbidden("No authenticated actor."));
        if (!current.HasScope(scope))
            return Result.Failure(ApplicationErrors.Forbidden($"Missing scope '{scope}'."));
        if (roles.Length > 0 && !current.Role.Has(ActorRole.Administrator)
            && !roles.Any(attribute => current.Role.Has(attribute)))
            return Result.Failure(ApplicationErrors.Forbidden($"Role '{current.Role}' cannot perform this operation."));
        return Result.Success();
    }

    public static bool IsEleosCoordinadorOrAdmin(ICurrentActor current) =>
        current.Role.IsEleosCoordinadorOrAdministrator();
}
