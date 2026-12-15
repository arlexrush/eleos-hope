using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.Entities;

/// <summary>Resource already present when the case is reported (often the monitor).</summary>
public sealed class ResourceAtScene : Entity<Guid>
{
    internal ResourceAtScene(Guid id, Guid providerActorId, NeedType type, int quantity, string? note)
        : base(id)
    {
        ProviderActorId = providerActorId;
        Type = type;
        Quantity = quantity;
        Note = note;
    }

    public Guid ProviderActorId { get; }
    public NeedType Type { get; }
    public int Quantity { get; }
    public string? Note { get; }
}
