namespace EleosHope.Infrastructure.Persistence;

/// <summary>What a redelivery should do with an existing inbox claim.</summary>
public enum InboxClaimDecision
{
    /// <summary>Work already finished: true duplicate, ignore.</summary>
    Completed,

    /// <summary>Claimed recently and not completed: owner may be working, retry later.</summary>
    InProgress,

    /// <summary>Claimed long ago and never completed: owner crashed, take over.</summary>
    LeaseExpired
}

/// <summary>
/// Pure lease policy for the consumer inbox (<see cref="ProcessedMessage"/>),
/// kept separate from EF so it is unit-testable.
/// </summary>
public static class InboxLease
{
    public static InboxClaimDecision Decide(
        DateTimeOffset claimedAt, DateTimeOffset? completedAt, DateTimeOffset now, TimeSpan lease)
    {
        if (completedAt is not null)
            return InboxClaimDecision.Completed;
        return now - claimedAt >= lease
            ? InboxClaimDecision.LeaseExpired
            : InboxClaimDecision.InProgress;
    }

    /// <summary>
    /// PostgreSQL <c>timestamptz</c> stores microseconds; claim timestamps are
    /// compared for equality in conditional updates (takeover, completion,
    /// release), so truncate before storing or the stored value would differ
    /// from the in-memory one by sub-microsecond ticks and never match.
    /// </summary>
    public static DateTimeOffset TruncateToMicroseconds(DateTimeOffset value) =>
        new(value.Ticks - value.Ticks % 10, value.Offset);
}
