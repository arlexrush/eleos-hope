using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.Entities;

/// <summary>Resource already present when the case is reported (often the monitor).</summary>
public sealed class ResourceAtScene : Entity<Guid>
{
    // For EF Core materialisation.
    protected ResourceAtScene() { }

    internal ResourceAtScene(Guid id, Guid providerActorId, NeedType type, int quantity, string? note)
        : base(id)
    {
        ProviderActorId = providerActorId;
        Type = type;
        Quantity = quantity;
        Note = note;
    }

    public Guid ProviderActorId { get; private set; }
    public NeedType Type { get; private set; }
    public int Quantity { get; private set; }
    public string? Note { get; private set; }
}
