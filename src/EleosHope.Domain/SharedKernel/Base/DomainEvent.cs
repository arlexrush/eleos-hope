using EleosHope.Domain.SharedKernel.Abstractions;

namespace EleosHope.Domain.SharedKernel.Base;

public abstract record DomainEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;
}
