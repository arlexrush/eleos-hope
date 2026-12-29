namespace EleosHope.Domain.Notifications.Enums;

/// <summary>What an actor notification announces. Stored as string.</summary>
public enum NotificationKind
{
    CommitmentProposed,
    /// <summary>Express question to the reporting monitor about their own offer.</summary>
    ReporterOwnOfferProposed,
    CommitmentAccepted,
    CommitmentDeclined,
    /// <summary>Accepted resource entered the nearby radius of the case.</summary>
    ResourceNearby,
    /// <summary>Provider confirmed the resource's departure; monitor is notified.</summary>
    ResourceDepartureConfirmed,
    /// <summary>Monitor confirmed the resource's arrival; provider is notified.</summary>
    ResourceArrivalConfirmed
}
