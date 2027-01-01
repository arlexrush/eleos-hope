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
///
/// One exception (Arlex, 2027-01-01, option 2): a contributor who
/// declared HouseholdMember may be verified by confirmation of the
/// first household reporter. While the question is pending they
/// stay external; on confirmation they become a reporter of the
/// household report with access, and this record keeps how that
/// verification was decided. On rejection — or with no answer —
/// they remain external.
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
    /// <summary>Household-member verification by confirmation of
    /// the first household reporter (Arlex, 2027-01-01).</summary>
    public FamilyMemberVerificationStatus VerificationStatus { get; private set; } =
        FamilyMemberVerificationStatus.NotRequested;
    public DateTimeOffset? VerificationRequestedAt { get; private set; }
    public DateTimeOffset? VerificationDecidedAt { get; private set; }
    /// <summary>The first household reporter who confirmed or
    /// rejected; null while undecided.</summary>
    public Guid? VerificationDecidedByActorId { get; private set; }

    internal void RequestVerification(DateTimeOffset now)
    {
        VerificationStatus = FamilyMemberVerificationStatus.Pending;
        VerificationRequestedAt = now;
    }

    /// <summary>Decides a pending verification exactly once.
    /// Returns false when it was not pending (already decided or
    /// never requested), changing nothing.</summary>
    internal bool DecideVerification(
        bool confirmed, Guid decidedByActorId, DateTimeOffset now)
    {
        if (VerificationStatus != FamilyMemberVerificationStatus.Pending)
            return false;
        VerificationStatus = confirmed
            ? FamilyMemberVerificationStatus.Confirmed
            : FamilyMemberVerificationStatus.Rejected;
        VerificationDecidedAt = now;
        VerificationDecidedByActorId = decidedByActorId;
        return true;
    }
}
