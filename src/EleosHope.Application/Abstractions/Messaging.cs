namespace EleosHope.Application.Abstractions;

/// <summary>Outcome of trying to claim an integration event in the inbox.</summary>
public enum InboxClaimOutcome
{
    /// <summary>We own the claim; do the work, then complete or release it.</summary>
    Claimed,

    /// <summary>An expired lease was atomically taken over; do the work.</summary>
    TakenOver,

    /// <summary>Already completed earlier: true duplicate, ignore.</summary>
    AlreadyCompleted,

    /// <summary>Another owner holds a fresh lease; retry later, never ack.</summary>
    InProgress
}

/// <param name="ClaimedAt">Ownership token when Claimed/TakenOver.</param>
/// <param name="PreviousClaimedAt">Prior owner's claim when TakenOver.</param>
public sealed record InboxClaimResult(
    InboxClaimOutcome Outcome,
    DateTimeOffset? ClaimedAt = null,
    DateTimeOffset? PreviousClaimedAt = null);

/// <summary>
/// Consumer inbox port: idempotent consumption under a claim lease.
/// Delivery is at-least-once, so only a completed claim suppresses a
/// redelivery; a fresh claim makes the redelivery retry later, and an
/// expired lease (owner crashed) is taken over atomically so work is
/// never suppressed forever. Implementations live in Infrastructure;
/// handlers depend only on this port, never on EF or the database.
/// </summary>
public interface IInboxStore
{
    Task<InboxClaimResult> ClaimAsync(
        Guid eventId, string eventType, DateTimeOffset now, TimeSpan lease,
        CancellationToken cancellationToken = default);

    /// <returns>False when the lease was taken over during handling.</returns>
    Task<bool> CompleteAsync(
        Guid eventId, DateTimeOffset claimedAt, DateTimeOffset completedAt,
        CancellationToken cancellationToken = default);

    /// <summary>Releases only our own claim so a retry can redo the work.</summary>
    Task ReleaseAsync(
        Guid eventId, DateTimeOffset claimedAt,
        CancellationToken cancellationToken = default);
}

/// <summary>One pending outbox row, as data; no persistence types leak out.</summary>
public sealed record OutboxEnvelope(Guid Id, string Type, string Payload, int Attempts);

/// <summary>What the relay decided to do with a taken outbox row.</summary>
public enum OutboxDecisionKind
{
    /// <summary>Published to the broker; mark processed.</summary>
    Published,

    /// <summary>Poison row; park as processed with the error recorded.</summary>
    Parked
}

public sealed record OutboxDecision(OutboxDecisionKind Kind, string? Error = null)
{
    public static OutboxDecision Published() => new(OutboxDecisionKind.Published);
    public static OutboxDecision Parked(string error) => new(OutboxDecisionKind.Parked, error);
}

/// <summary>
/// Transactional outbox port for the relay. Taking a row, publishing and
/// marking it processed happen inside one database transaction
/// (multi-worker safe); if the publish callback throws, the transaction
/// rolls back, the failure is recorded (attempts/error, parking past
/// <c>maxAttempts</c>) and the exception propagates for backoff.
/// Implementations live in Infrastructure; the relay only orchestrates.
/// </summary>
public interface IOutboxStore
{
    /// <returns>True if a row was taken (published or parked).</returns>
    Task<bool> ProcessNextAsync(
        Func<OutboxEnvelope, Task<OutboxDecision>> publish,
        int maxAttempts,
        CancellationToken cancellationToken = default);
}
