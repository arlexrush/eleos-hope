namespace EleosHope.Infrastructure.Persistence;

/// <summary>
/// Consumer inbox row: one per integration event already handled by the
/// Worker. The unique <see cref="MessageId"/> makes redeliveries (at-least-once
/// from the outbox relay / RabbitMQ) harmless.
/// </summary>
public sealed class ProcessedMessage
{
    public Guid MessageId { get; set; }
    public string Type { get; set; } = null!;
    public DateTimeOffset ProcessedAt { get; set; }
}
