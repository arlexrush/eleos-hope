namespace EleosHope.Infrastructure.Persistence;

/// <summary>
/// Consumer inbox row: one per integration event claimed by the Worker.
/// Delivery is at-least-once, so the unique <see cref="MessageId"/> plus a
/// lease make redeliveries harmless without ever suppressing work:
///
/// - First delivery inserts the claim (<see cref="ClaimedAt"/> set,
///   <see cref="CompletedAt"/> null), does the work, then stamps
///   <see cref="CompletedAt"/>.
/// - A redelivery that finds <see cref="CompletedAt"/> set is a true
///   duplicate and is ignored.
/// - A redelivery that finds a fresh claim (lease not expired) is retried
///   later: the owner may still be working.
/// - A redelivery that finds an expired lease (owner crashed after claiming,
///   before completing) atomically takes the claim over and does the work.
///
/// Trade-off: if the owner was merely slow past the lease, the work can run
/// twice (at-least-once), so handlers must stay idempotent; work is never
/// lost to a crash between claim and completion.
/// </summary>
public sealed class ProcessedMessage
{
    public Guid MessageId { get; set; }
    public string Type { get; set; } = null!;
    public DateTimeOffset ClaimedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}
