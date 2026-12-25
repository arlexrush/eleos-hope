namespace EleosHope.Domain.Notifications.Enums;

/// <summary>What an actor notification announces. Stored as string.</summary>
public enum NotificationKind
{
    CommitmentProposed,
    CommitmentAccepted,
    CommitmentDeclined,
    /// <summary>Accepted resource entered the nearby radius of the case.</summary>
    ResourceNearby
}
