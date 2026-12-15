using EleosHope.Application.Abstractions;
using EleosHope.Domain.Identity.Enums;

namespace EleosHope.Application.Common;

/// <summary>
/// The coordinator itself acting, for trusted in-process background hosts
/// (the Worker: deadline watcher, event consumers). Handlers registered by
/// <c>AddApplication()</c> require an <see cref="ICurrentActor"/>, so a host
/// without access tokens registers this instead of failing DI validation at
/// startup. The Api must never register it: there the actor always comes
/// from the validated token and mandate. <see cref="SystemActorId"/> is a
/// fixed well-known id, not a real Actor row; ownership checks pass through
/// the Administrator role, never through matching this id.
/// </summary>
public sealed class SystemCurrentActor : ICurrentActor
{
    public static readonly Guid SystemActorId = new("00000000-0000-0000-0000-000000000001");

    public Guid ActorId => SystemActorId;
    public ActorRole Role => ActorRole.Administrator;
    public IReadOnlyCollection<string> Scopes { get; } =
    [
        Abstractions.Scopes.CasesReport,
        Abstractions.Scopes.CasesReadOwn,
        Abstractions.Scopes.CapacityPublish,
        Abstractions.Scopes.CommitmentsRespond,
        Abstractions.Scopes.CoordinationManage,
        Abstractions.Scopes.SituationReadAggregate
    ];
}
