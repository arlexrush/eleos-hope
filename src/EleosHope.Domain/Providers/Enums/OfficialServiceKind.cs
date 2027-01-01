namespace EleosHope.Domain.Providers.Enums;

/// <summary>
/// Kind of official service an institutional actor declares
/// (ontology Slice 4, Arlex 2027-01-01): the emergency, health,
/// fire, civil-protection and social services of each locality are
/// members of the network by their geographic competence, receiving
/// the incident inside Eleos — Eleos hands out no phone numbers and
/// calls nobody outside the network. The kind also bounds which
/// emergency event types the actor may receive: social services do
/// not receive a person injured, and a fire service does not receive
/// an urgent social need.
/// </summary>
public enum OfficialServiceKind
{
    Emergency,
    FireAndRescue,
    Health,
    SocialServices,
    CivilProtection,
    PublicSafety,
    OtherOfficial
}

/// <summary>
/// Verification of an institutional profile. Declaring "we are the
/// fire service of Valencia" is a claim, not a fact: the profile
/// stays <see cref="PendingVerification"/> — receiving nothing of
/// the emergency layer — until Eleos_Coordinador/Administrator
/// verifies it. Nobody self-assigns official competence, exactly as
/// nobody self-assigns Eleos_Coordinador.
/// </summary>
public enum InstitutionalVerificationStatus
{
    None,
    PendingVerification,
    Verified,
    Rejected
}
