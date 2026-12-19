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
    public void Volunteer_StartsActiveImmediately()
    {
        // Volunteering waits for no approval (Arlex, 2026-12-16).
        var now = DateTimeOffset.UtcNow;
        var actor = Actor.RegisterVolunteer(
            "subject-3", "Voluntaria", "Iglesia local", "Benimàmet", now).Value;
        // Double attribute by default: monitor and provider at once.
        Assert.Equal(ActorRole.Volunteer, actor.Role);
        Assert.True(actor.Role.Has(ActorRole.Monitor));
        Assert.True(actor.Role.Has(ActorRole.Provider));
        Assert.Equal(ActorApprovalStatus.Approved, actor.ApprovalStatus);
        Assert.True(actor.IsApproved);
        var mandate = actor.GrantMandate("personal-agent", ["cases:report"], now);
        Assert.True(mandate.IsSuccess);
        Assert.True(mandate.Value.Allows("cases:report"));
    }

    [Fact]
    public void Volunteer_NeverGetsPrivilegedRolesByDefault()
    {
        var actor = Actor.RegisterVolunteer(
            "subject-4", "Voluntario", null, null, DateTimeOffset.UtcNow).Value;
        Assert.False(actor.Role.Has(ActorRole.EleosCoordinador));
        Assert.False(actor.Role.Has(ActorRole.Administrator));
    }

    [Theory]
    [InlineData(ActorRole.Monitor)]
    [InlineData(ActorRole.Provider)]
    public void LegacySingleAttribute_NormalizesToVolunteer(ActorRole legacy)
    {
        var actor = Actor.Register("subject-legacy", "Legacy", legacy).Value;
        Assert.Equal(ActorRole.Volunteer, actor.Role);
    }

    [Fact]
    public void Suspend_RevokesMandates_AndReactivateRestores()
    {
        var now = DateTimeOffset.UtcNow;
        var coordinatorId = Guid.NewGuid();
        var actor = Actor.RegisterVolunteer(
            "subject-5", "Proveedora", null, "Mislata", now).Value;
        var mandate = actor.GrantMandate("personal-agent", ["capacity:publish"], now).Value;

        Assert.True(actor.Suspend(coordinatorId, now.AddHours(1)).IsSuccess);
        Assert.Equal(ActorApprovalStatus.Suspended, actor.ApprovalStatus);
        Assert.False(actor.IsApproved);
        Assert.False(mandate.IsActive);
        Assert.False(mandate.Allows("capacity:publish"));
        // No new mandate while suspended; double suspension rejected.
        Assert.True(actor.GrantMandate("personal-agent", ["capacity:publish"], now).IsFailure);
        Assert.True(actor.Suspend(coordinatorId, now.AddHours(2)).IsFailure);

        Assert.True(actor.Reactivate(coordinatorId, now.AddHours(3)).IsSuccess);
        Assert.True(actor.IsApproved);
        Assert.Equal(coordinatorId, actor.DecidedByActorId);
        var fresh = actor.GrantMandate("personal-agent", ["capacity:publish"], now.AddHours(3));
        Assert.True(fresh.IsSuccess);
        Assert.True(fresh.Value.Allows("capacity:publish"));
        // Already active: reactivating again is rejected.
        Assert.True(actor.Reactivate(coordinatorId, now.AddHours(4)).IsFailure);
    }

    [Fact]
    public void InvitationActor_StartsApproved()
    {
        var actor = Actor.Register("subject-7", "Monitora", ActorRole.Monitor).Value;
        Assert.True(actor.IsApproved);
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
