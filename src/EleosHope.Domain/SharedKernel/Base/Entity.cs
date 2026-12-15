using EleosHope.Domain.SharedKernel.Abstractions;

namespace EleosHope.Domain.SharedKernel.Base;

public abstract class Entity<TId> : IEntity<TId> where TId : notnull
{
    protected Entity(TId id) => Id = id;

    // For EF Core materialisation.
    protected Entity() => Id = default!;

    public TId Id { get; protected set; }

    public override bool Equals(object? obj) =>
        obj is Entity<TId> other && GetType() == other.GetType() && Id.Equals(other.Id);

    public override int GetHashCode() => HashCode.Combine(GetType(), Id);
}
