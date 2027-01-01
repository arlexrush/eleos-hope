using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.Entities;

/// <summary>
/// One need or urgency level declared by the household itself —
/// the first reporter or a verified member whose report unified
/// (Copilot PR #83). Annulment recomputes the standing report
/// from this household baseline plus the surviving external
/// contributions, never by restoring an intermediate snapshot:
/// snapshots include other contributions' raises, so restoring
/// them in the wrong order resurrects annulled quantities, and
/// a household need declared after a pending contribution
/// created it has no snapshot at all and would be deleted.
/// </summary>
public sealed class HouseholdDeclaration : Entity<Guid>
{
    // For EF Core materialisation.
    private HouseholdDeclaration() { }

    internal HouseholdDeclaration(
        Guid id, Guid actorId, DateTimeOffset declaredAt,
        NeedType? type, int quantity, string? note,
        UrgencyLevel? urgencyLevel, string? urgencyReason)
        : base(id)
    {
        ActorId = actorId;
        DeclaredAt = declaredAt;
        Type = type;
        Quantity = quantity;
        Note = note;
        UrgencyLevel = urgencyLevel;
        UrgencyReason = urgencyReason;
    }

    public Guid ActorId { get; private set; }
    public DateTimeOffset DeclaredAt { get; private set; }
    /// <summary>Need declared; null on an urgency-only row.</summary>
    public NeedType? Type { get; private set; }
    public int Quantity { get; private set; }
    public string? Note { get; private set; }
    /// <summary>Urgency declared by the household, recorded even
    /// when it did not raise the standing level, so annulment
    /// recomputes from declarations, not snapshots.</summary>
    public UrgencyLevel? UrgencyLevel { get; private set; }
    public string? UrgencyReason { get; private set; }
}
