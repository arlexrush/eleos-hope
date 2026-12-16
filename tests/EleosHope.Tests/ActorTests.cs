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
    public void Applicant_StartsPendingWithoutMandate()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Actor.RegisterApplicant(
            "subject-3", "Solicitante", ActorRole.Monitor, "Iglesia local", "Benimàmet", now).Value;
        Assert.Equal(ActorApprovalStatus.Pending, actor.ApprovalStatus);
        Assert.False(actor.IsApproved);
        Assert.Empty(actor.Mandates);
        // Invariant: no operative mandate before approval.
        var mandate = actor.GrantMandate("personal-agent", ["cases:report"], now);
        Assert.True(mandate.IsFailure);
        Assert.Equal("actor.not_approved", mandate.Error.Code);
    }

    [Theory]
    [InlineData(ActorRole.Coordinator)]
    [InlineData(ActorRole.Administrator)]
    public void Applicant_CannotRequestPrivilegedRole(ActorRole role)
    {
        var result = Actor.RegisterApplicant(
            "subject-4", "Solicitante", role, null, null, DateTimeOffset.UtcNow);
        Assert.True(result.IsFailure);
        Assert.Equal("actor.role", result.Error.Code);
    }

    [Fact]
    public void Approve_PendingApplicant_AllowsMandate()
    {
        var now = DateTimeOffset.UtcNow;
        var coordinatorId = Guid.NewGuid();
        var actor = Actor.RegisterApplicant(
            "subject-5", "Proveedora", ActorRole.Provider, null, "Mislata", now).Value;
        Assert.True(actor.Approve(coordinatorId, now.AddHours(1)).IsSuccess);
        Assert.True(actor.IsApproved);
        Assert.Equal(coordinatorId, actor.DecidedByActorId);
        var mandate = actor.GrantMandate("personal-agent", ["capacity:publish"], now.AddHours(1));
        Assert.True(mandate.IsSuccess);
        // Second decision is rejected.
        Assert.True(actor.Approve(coordinatorId, now.AddHours(2)).IsFailure);
        Assert.True(actor.Reject(coordinatorId, now.AddHours(2)).IsFailure);
    }

    [Fact]
    public void Reject_PendingApplicant_NeverActivates()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Actor.RegisterApplicant(
            "subject-6", "Solicitante", ActorRole.Monitor, null, null, now).Value;
        Assert.True(actor.Reject(Guid.NewGuid(), now.AddHours(1)).IsSuccess);
        Assert.Equal(ActorApprovalStatus.Rejected, actor.ApprovalStatus);
        Assert.True(actor.GrantMandate("personal-agent", ["cases:report"], now).IsFailure);
        Assert.True(actor.Approve(Guid.NewGuid(), now.AddHours(2)).IsFailure);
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
