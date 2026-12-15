namespace EleosHope.Domain.SharedKernel.Abstractions;

public interface IEntity<TId> where TId : notnull
{
    TId Id { get; }
}
