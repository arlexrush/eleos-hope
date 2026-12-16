namespace EleosHope.Domain.Identity.Enums;

/// <summary>
/// Standing of an actor. Volunteering needs no prior approval (Arlex,
/// 2026-12-16): every registration starts Approved with an active mandate.
/// A coordinator can Suspend afterwards on abuse and Reactivate later.
/// Pending/Rejected are legacy values from the short-lived approval flow;
/// no new actor gets them, and Reactivate also rescues those rows.
/// Stored as string, so adding Suspended needs no migration.
/// </summary>
public enum ActorApprovalStatus
{
    Pending,
    Approved,
    Rejected,
    Suspended
}
