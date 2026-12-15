namespace EleosHope.Infrastructure.Persistence;

/// <summary>
/// Transactional outbox row: written in the same SaveChanges as the aggregate
/// change, dispatched later by the Worker (Wolverine/RabbitMQ). The payload is
/// the serialized integration event and never carries an exact location.
/// </summary>
public sealed class OutboxMessage
{
    public Guid Id { get; set; }
    /// <summary>Assembly-qualified integration event type name.</summary>
    public string Type { get; set; } = null!;
    /// <summary>JSON payload (jsonb column).</summary>
    public string Payload { get; set; } = null!;
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public int Attempts { get; set; }
    public string? Error { get; set; }
}
