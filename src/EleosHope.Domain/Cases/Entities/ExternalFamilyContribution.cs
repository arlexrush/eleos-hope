using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.Entities;

/// <summary>
/// Requirements an external monitor added to a family's already
/// open report (Arlex, 2027-01-01). The monitor declared their link
/// with the family — relative, neighbour, external, or a member
/// Eleos has not verified as bound to the household — and the
/// server summed their requirements into the family's report
/// instead of creating a duplicate incident. A contribution is
/// deliberately NOT a reporter: it grants no access to the case,
/// its exact point or its household variables. The contributor
/// holds only this contribution's id and may ask Eleos for the
/// outcome of their own report, nothing about the family.
/// </summary>
public sealed class ExternalFamilyContribution : Entity<Guid>
{
    // For EF Core materialisation.
    private ExternalFamilyContribution() { }

    internal ExternalFamilyContribution(
        Guid id, Guid actorId, FamilyLink link, DateTimeOffset reportedAt)
        : base(id)
    {
        ActorId = actorId;
        Link = link;
        ReportedAt = reportedAt;
    }

    public Guid ActorId { get; private set; }
    /// <summary>Link the monitor declared; a statement, never proof.</summary>
    public FamilyLink Link { get; private set; }
    public DateTimeOffset ReportedAt { get; private set; }
}
