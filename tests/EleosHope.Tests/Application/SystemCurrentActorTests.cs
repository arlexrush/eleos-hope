using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Identity.Enums;
using Xunit;

namespace EleosHope.Tests.Application;

public class SystemCurrentActorTests
{
    [Fact]
    public void SystemActor_PassesAuthorizationGate_ForCoordination()
    {
        var actor = new SystemCurrentActor();

        Assert.NotEqual(Guid.Empty, actor.ActorId);
        Assert.Equal(ActorRole.Administrator, actor.Role);
        var authorized = Authorization.Require(
            actor, Scopes.CoordinationManage, ActorRole.EleosCoordinador);
        Assert.True(authorized.IsSuccess);
    }
}
