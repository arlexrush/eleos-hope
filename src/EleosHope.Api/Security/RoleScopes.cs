using EleosHope.Application.Abstractions;
using EleosHope.Domain.Identity.Enums;

namespace EleosHope.Api.Security;

/// <summary>
/// Scopes a mandate gets by role at registration. The token can never carry
/// more than the actor's active mandate allows (enforced at authorize time).
/// </summary>
public static class RoleScopes
{
    public static IReadOnlyList<string> For(ActorRole role) => role switch
    {
        ActorRole.Coordinator or ActorRole.Administrator =>
        [
            Scopes.CasesReport, Scopes.CasesReadOwn, Scopes.CapacityPublish,
            Scopes.CommitmentsRespond, Scopes.CoordinationManage, Scopes.SituationReadAggregate
        ],
        _ =>
        [
            Scopes.CasesReport, Scopes.CasesReadOwn, Scopes.CapacityPublish,
            Scopes.CommitmentsRespond, Scopes.SituationReadAggregate
        ]
    };

    public static IReadOnlyList<string> All =>
    [
        Scopes.CasesReport, Scopes.CasesReadOwn, Scopes.CapacityPublish,
        Scopes.CommitmentsRespond, Scopes.CoordinationManage, Scopes.SituationReadAggregate
    ];
}
