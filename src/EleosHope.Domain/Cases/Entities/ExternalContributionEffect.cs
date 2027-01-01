using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.Entities;

/// <summary>
/// One requirement an external contribution summed into the
/// family's report, recorded as it landed (Arlex, 2027-01-01):
/// which need it touched or created, what was declared, and what
/// stood before. Without this record an annulment could not undo
/// the sum — needs merge by larger quantity and joined notes, so
/// the previous state is unrecoverable after the fact. When the
/// first household reporter does not answer the verification
/// question within half an hour, the second report is annulled
/// entirely and these effects are what gets reverted: a need the
/// contribution created goes away (unless another contribution
/// also declared it), a need it raised returns to what stood
/// before or to what other standing contributions declared, its
/// note segment is removed, and a resource at scene it declared
/// is withdrawn.
/// </summary>
public sealed class ExternalContributionEffect : Entity<Guid>
{
    // For EF Core materialisation.
    private ExternalContributionEffect() { }

    internal ExternalContributionEffect(
        Guid id, Guid? needId, NeedType type, int declaredQuantity,
        string? declaredNote, bool createdNeed, int? previousQuantity,
        bool noteAdded, Guid? resourceAtSceneId)
        : base(id)
    {
        NeedId = needId;
        Type = type;
        DeclaredQuantity = declaredQuantity;
        DeclaredNote = declaredNote;
        CreatedNeed = createdNeed;
        PreviousQuantity = previousQuantity;
        NoteAdded = noteAdded;
        ResourceAtSceneId = resourceAtSceneId;
    }

    /// <summary>The case need this effect touched; null for a
    /// resource-at-scene effect.</summary>
    public Guid? NeedId { get; private set; }
    public NeedType Type { get; private set; }
    public int DeclaredQuantity { get; private set; }
    public string? DeclaredNote { get; private set; }
    /// <summary>True when the contribution created the need: it
    /// did not stand in the family report before.</summary>
    public bool CreatedNeed { get; private set; }
    /// <summary>Quantity that stood before this effect; null when
    /// the contribution created the need.</summary>
    public int? PreviousQuantity { get; private set; }
    /// <summary>True when the declared note was actually joined
    /// into the need's note (it was not already there), so an
    /// annulment removes exactly that segment and never a note
    /// the family already had.</summary>
    public bool NoteAdded { get; private set; }
    /// <summary>The resource at scene this effect declared; null
    /// for a need effect.</summary>
    public Guid? ResourceAtSceneId { get; private set; }
}
