using EleosHope.Application.Abstractions;
using EleosHope.Domain.Identity.Enums;

namespace EleosHope.Api.Security;

/// <summary>
/// Scopes a mandate gets by role at registration. Every volunteer carries
/// both attributes (monitor and provider), so the volunteer mandate is the
/// union: report cases, read own cases, publish capacity/transport,
/// respond to commitments and read the aggregate situation — never
/// coordination:manage, which belongs to Eleos_Coordinador, the
/// coordinating software itself (and the bootstrap Administrator)
/// (and the bootstrap Administrator). The token can never carry more
/// than the actor's active mandate allows (enforced at authorize time).
/// </summary>
public static class RoleScopes
{
    public static IReadOnlyList<string> For(ActorRole role) => role.Normalize() switch
    {
        ActorRole.EleosCoordinador or ActorRole.Administrator =>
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
