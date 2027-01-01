using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.Entities;

public sealed class CaseNeed : Entity<Guid>
{
    // For EF Core materialisation.
    private CaseNeed() { }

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

    /// <summary>Absorbs the same need reported again for the same
    /// household event (Slice 3): quantity becomes the larger of the
    /// two, both notes survive. Returns true when anything changed.</summary>
    internal bool Absorb(int quantity, string? note)
    {
        var changed = false;
        if (quantity > Quantity) { Quantity = quantity; changed = true; }
        if (!string.IsNullOrWhiteSpace(note)
            && !(Note?.Contains(note.Trim(), StringComparison.Ordinal) ?? false))
        {
            Note = string.IsNullOrWhiteSpace(Note) ? note.Trim() : $"{Note} | {note.Trim()}";
            changed = true;
        }
        return changed;
    }

    /// <summary>Restores quantity and note when an annulled
    /// contribution's sum is reverted (Arlex, 2027-01-01): back
    /// to what stood before it, or to what other standing
    /// contributions declared.</summary>
    internal void Restore(int quantity, string? note)
    {
        Quantity = quantity;
        Note = note;
    }
}
