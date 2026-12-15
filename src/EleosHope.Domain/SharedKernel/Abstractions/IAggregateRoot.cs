namespace EleosHope.Domain.SharedKernel.Abstractions;

public interface IAggregateRoot<TId> : IEntity<TId> where TId : notnull
{
    IReadOnlyCollection<IDomainEvent> DomainEvents { get; }
    void ClearDomainEvents();
}
