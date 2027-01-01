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
/// verification was decided. On rejection they remain external.
/// With no answer within half an hour the report is annulled
/// entirely (Arlex, 2027-01-01): the requirements it summed are
/// reverted from the effects recorded here as they landed.
/// </summary>
public sealed class ExternalFamilyContribution : Entity<Guid>
{
    private readonly List<ExternalContributionEffect> _effects = [];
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
    /// rejected; null while undecided, and null when the report
    /// was annulled for lack of an answer — nobody decided.</summary>
    public Guid? VerificationDecidedByActorId { get; private set; }
    /// <summary>Requirements this contribution summed, as they
    /// landed, so an annulment can revert exactly them.</summary>
    public IReadOnlyCollection<ExternalContributionEffect> Effects =>
        _effects.AsReadOnly();
    /// <summary>Urgency that stood before this contribution first
    /// raised it; null when it never raised the urgency.</summary>
    public UrgencyLevel? UrgencyBeforeContribution { get; private set; }
    public string? UrgencyReasonBeforeContribution { get; private set; }
    /// <summary>Highest urgency level this contribution
    /// declared, recorded even when it did not raise the
    /// standing level (Copilot PR #83), so annulment
    /// recomputes urgency from surviving declarations.</summary>
    public UrgencyLevel? ContributedUrgencyLevel { get; private set; }

    internal void RecordEffects(
        IEnumerable<ExternalContributionEffect> effects) =>
        _effects.AddRange(effects);

    internal void RecordDeclaredUrgency(
        UrgencyLevel previousLevel, string? previousReason,
        UrgencyLevel contributedLevel)
    {
        // Keep the earliest standing urgency: repeat reports of
        // the same contribution annul back to what stood before
        // the first of them, not to an intermediate raise.
        if (UrgencyBeforeContribution is null)
        {
            UrgencyBeforeContribution = previousLevel;
            UrgencyReasonBeforeContribution = previousReason;
        }
        if (ContributedUrgencyLevel is null
            || contributedLevel > ContributedUrgencyLevel)
            ContributedUrgencyLevel = contributedLevel;
    }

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

    /// <summary>Annuls a still-pending verification whose answer
    /// never came within half an hour (Arlex, 2027-01-01).
    /// Returns false when it was not pending, changing nothing.
    /// The aggregate reverts the summed requirements.</summary>
    internal bool AnnulVerification(DateTimeOffset now)
    {
        if (VerificationStatus != FamilyMemberVerificationStatus.Pending)
            return false;
        VerificationStatus = FamilyMemberVerificationStatus.Annulled;
        VerificationDecidedAt = now;
        VerificationDecidedByActorId = null;
        return true;
    }
}
