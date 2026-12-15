using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.Entities;

public sealed class CaseNeed : Entity<Guid>
{
    internal CaseNeed(Guid id, NeedType type, int quantity, string? note) : base(id)
    {
        Type = type;
        Quantity = quantity;
        Note = note;
    }

    public NeedType Type { get; }
    public int Quantity { get; }
    public string? Note { get; }
    public bool IsCovered { get; private set; }

    internal void MarkCovered() => IsCovered = true;
}
