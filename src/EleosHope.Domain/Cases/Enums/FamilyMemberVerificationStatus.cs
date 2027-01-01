namespace EleosHope.Domain.Cases.Enums;

/// <summary>
/// Verification of a second household member by confirmation of the
/// first (Arlex, 2027-01-01, option 2): when someone who declared
/// HouseholdMember reports the same event the family already
/// reported, their requirements are summed at once with no access,
/// and the first household reporter is asked through their agent
/// whether that person is of their house. Only their explicit
/// confirmation verifies the second member, who then unifies with
/// access as a reporter of the household report. Rejection — or no
/// answer — leaves the contributor external: requirements summed,
/// nothing of the family visible, only the outcome of their own
/// report. Declaration alone still verifies nobody. Stored as
/// string.
/// </summary>
public enum FamilyMemberVerificationStatus
{
    /// <summary>No question was asked: the contributor did not
    /// declare HouseholdMember, the standing report was not opened
    /// by a declared household member, a question for this person
    /// is already pending, or one was already rejected.</summary>
    NotRequested,
    /// <summary>Waiting for the first household reporter's answer.
    /// No access while pending.</summary>
    Pending,
    /// <summary>The first household reporter confirmed: the second
    /// member is a verified reporter of the household report.</summary>
    Confirmed,
    /// <summary>The first household reporter said this person is
    /// not of their house: external forever for this report.</summary>
    Rejected
}
