using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Domain.Providers.Entities;

public sealed class CapacityOffer : Entity<Guid>
{
    // For EF Core materialisation.
    private CapacityOffer() { }

    internal CapacityOffer(
        Guid id, Guid? nodeId, ResourceType resource, Capacity capacity,
        Schedule schedule, DateTimeOffset lastConfirmedAt, DateTimeOffset expiresAt,
        string? title = null, string? description = null, string? imageKey = null) : base(id)
    {
        NodeId = nodeId;
        Resource = resource;
        Capacity = capacity;
        Schedule = schedule;
        LastConfirmedAt = lastConfirmedAt;
        ExpiresAt = expiresAt;
        Title = title;
        Description = description;
        ImageKey = imageKey;
    }

    public Guid? NodeId { get; private set; }
    public ResourceType Resource { get; private set; }
    public Capacity Capacity { get; private set; } = null!;
    public Schedule Schedule { get; private set; } = null!;
    public DateTimeOffset LastConfirmedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    /// <summary>Catalogue card (ficha) filled with the agent's help
    /// (Arlex, 2026-12-31): human title/description and the image of
    /// the resource in SeaweedFS. Never people, never exact location.</summary>
    public string? Title { get; private set; }
    public string? Description { get; private set; }
    public string? ImageKey { get; private set; }

    public void SetImageKey(string imageKey) => ImageKey = imageKey;

    public bool IsFresh(DateTimeOffset now) => now <= ExpiresAt;

    /// <summary>Invariant: never reserve more than what is available.</summary>
    internal Result Reserve(int quantity)
    {
        if (quantity < 1)
            return Result.Failure(new Error("capacity.quantity", "Quantity must be at least 1."));
        if (quantity > Capacity.Available)
            return Result.Failure(new Error("capacity.insufficient", "Not enough available capacity."));
        Capacity = Capacity.Create(Capacity.Total, Capacity.Reserved + quantity).Value;
        return Result.Success();
    }

    internal Result Release(int quantity)
    {
        if (quantity < 1 || quantity > Capacity.Reserved)
            return Result.Failure(new Error("capacity.release", "Cannot release more than reserved."));
        Capacity = Capacity.Create(Capacity.Total, Capacity.Reserved - quantity).Value;
        return Result.Success();
    }

    internal void Confirm(DateTimeOffset now) => LastConfirmedAt = now;
}
