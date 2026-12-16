namespace EleosHope.Domain.Identity.Enums;

/// <summary>
/// Approval state of an actor. Invitation/bootstrap actors start Approved;
/// public-QR applicants start Pending with no operative mandate until a
/// coordinator approves them.
/// </summary>
public enum ActorApprovalStatus
{
    Pending,
    Approved,
    Rejected
}
