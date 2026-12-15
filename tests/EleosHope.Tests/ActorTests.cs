using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using Xunit;

namespace EleosHope.Tests;

public class ActorTests
{
    [Fact]
    public void NewMandateForSameAgent_RevokesPrevious()
    {
        var actor = Actor.Register("subject-1", "Monitora", ActorRole.Monitor).Value;
        var now = DateTimeOffset.UtcNow;
        var first = actor.GrantMandate("Muse", ["cases:report"], now).Value;
        var second = actor.GrantMandate("Muse", ["cases:report", "cases:read-own"], now.AddDays(1)).Value;
        Assert.False(first.IsActive);
        Assert.True(second.IsActive);
        Assert.True(second.Allows("cases:read-own"));
    }

    [Fact]
    public void RevokedMandate_AllowsNothing()
    {
        var actor = Actor.Register("subject-2", "Proveedor", ActorRole.Provider).Value;
        var now = DateTimeOffset.UtcNow;
        var mandate = actor.GrantMandate("Muse", ["capacity:publish"], now).Value;
        actor.RevokeMandate(mandate.Id, now.AddHours(1));
        Assert.False(mandate.Allows("capacity:publish"));
    }
}
