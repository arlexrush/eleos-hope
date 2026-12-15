using EleosHope.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace EleosHope.Tests.Infrastructure;

public class InboxLeaseTests
{
    private static readonly DateTimeOffset ClaimedAt = new(2026, 12, 15, 20, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(120);

    [Fact]
    public void Decide_CompletedClaim_IsDuplicate_EvenAfterLease()
    {
        var decision = InboxLease.Decide(
            ClaimedAt, ClaimedAt.AddSeconds(5), ClaimedAt.AddHours(1), Lease);
        Assert.Equal(InboxClaimDecision.Completed, decision);
    }

    [Fact]
    public void Decide_FreshClaim_IsInProgress()
    {
        var decision = InboxLease.Decide(
            ClaimedAt, null, ClaimedAt.AddSeconds(119), Lease);
        Assert.Equal(InboxClaimDecision.InProgress, decision);
    }

    [Fact]
    public void Decide_ClaimAtLeaseBoundary_IsTakeover()
    {
        var decision = InboxLease.Decide(
            ClaimedAt, null, ClaimedAt.AddSeconds(120), Lease);
        Assert.Equal(InboxClaimDecision.LeaseExpired, decision);
    }

    [Fact]
    public void TruncateToMicroseconds_DropsSubMicrosecondTicks()
    {
        var value = ClaimedAt.AddTicks(1234567);
        var truncated = InboxLease.TruncateToMicroseconds(value);
        Assert.Equal(0, truncated.Ticks % 10);
        Assert.Equal(ClaimedAt.AddTicks(1234560), truncated);
    }

    [Fact]
    public void IsUniqueViolation_OnlyForPostgres23505()
    {
        var unique = new DbUpdateException("insert failed",
            new PostgresException("duplicate key", "ERROR", "ERROR", "23505"));
        var foreignKey = new DbUpdateException("insert failed",
            new PostgresException("fk violation", "ERROR", "ERROR", "23503"));
        var other = new DbUpdateException("insert failed",
            new InvalidOperationException("connection reset"));

        Assert.True(PostgresErrors.IsUniqueViolation(unique));
        Assert.False(PostgresErrors.IsUniqueViolation(foreignKey));
        Assert.False(PostgresErrors.IsUniqueViolation(other));
    }
}
