namespace EleosHope.Domain.Audit.Enums;

/// <summary>
/// What the server decided when a new family report related to an
/// active one (ontology Slice 3). Stored as string.
/// </summary>
public enum CaseUnificationDecision
{
    /// <summary>Same household event: needs and variables were unified
    /// into the existing report; no second case was created.</summary>
    Unified,

    /// <summary>Relation was doubtful: nothing was merged, the new
    /// report stands on its own and is flagged as a possible
    /// duplicate of the related case for human follow-up.</summary>
    FlaggedPossibleDuplicate,

    /// <summary>An external monitor's requirements were summed into
    /// the family's standing report (Arlex, 2027-01-01): no second
    /// case, and no access granted to the contributor — they learn
    /// only the outcome of their own report.</summary>
    ExternalContributionAdded,

    /// <summary>A declared second household member's requirements
    /// were summed with no access and the first household reporter
    /// was asked whether that person is of their house (Arlex,
    /// 2027-01-01, option 2).</summary>
    FamilyMemberVerificationRequested,

    /// <summary>The first household reporter confirmed the second
    /// member, who became a verified reporter of the household
    /// report with access.</summary>
    FamilyMemberVerified,

    /// <summary>The first household reporter said the pending
    /// contributor is not of their house; they stay external.</summary>
    FamilyMemberVerificationRejected,

    /// <summary>The first household reporter did not answer
    /// within half an hour: the second report was annulled
    /// entirely, summed requirements reverted (Arlex,
    /// 2027-01-01).</summary>
    FamilyMemberVerificationAnnulled
}
