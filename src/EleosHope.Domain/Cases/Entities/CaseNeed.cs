using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.Entities;

public sealed class CaseNeed : Entity<Guid>
{
    // For EF Core materialisation.
    protected CaseNeed() { }

    internal CaseNeed(Guid id, NeedType type, int quantity, string? note) : base(id)
    {
        Type = type;
        Quantity = quantity;
        Note = note;
    }

    public NeedType Type { get; private set; }
    public int Quantity { get; private set; }
    public string? Note { get; private set; }
    public bool IsCovered { get; private set; }

    internal void MarkCovered() => IsCovered = true;
}
