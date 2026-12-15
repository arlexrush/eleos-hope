using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Coordination.Events;
using Xunit;

namespace EleosHope.Tests;

public class CommitmentTests
{
    [Fact]
    public void Accept_AfterExpiry_FailsAndExpires()
    {
        var now = DateTimeOffset.UtcNow;
        var commitment = Commitment.Propose(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, now.AddMinutes(30));
        var result = commitment.Accept(now.AddMinutes(31));
        Assert.True(result.IsFailure);
        Assert.Equal(CommitmentStatus.Expired, commitment.Status);
        Assert.Contains(commitment.DomainEvents, e => e is CommitmentExpired);
    }

    [Fact]
    public void Accept_BeforeExpiry_Succeeds()
    {
        var now = DateTimeOffset.UtcNow;
        var commitment = Commitment.Propose(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, now.AddMinutes(30));
        Assert.True(commitment.Accept(now.AddMinutes(5)).IsSuccess);
        Assert.Equal(CommitmentStatus.Accepted, commitment.Status);
    }

    [Fact]
    public void CompleteAllLegs_CompletesCommitment()
    {
        var now = DateTimeOffset.UtcNow;
        var commitment = Commitment.Propose(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, now.AddHours(2));
        commitment.Accept(now);
        commitment.AddLeg(Guid.NewGuid(), "Llevar mantas", now.AddHours(1));
        var legId = commitment.Legs.First().Id;
        Assert.True(commitment.CompleteLeg(legId).IsSuccess);
        Assert.Equal(CommitmentStatus.Completed, commitment.Status);
    }
}
