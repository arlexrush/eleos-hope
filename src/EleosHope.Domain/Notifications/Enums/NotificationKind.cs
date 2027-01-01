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
    ResourceArrivalConfirmed,
    /// <summary>Question to the first household reporter: is the
    /// pending second member of your house? (Arlex, 2027-01-01).</summary>
    FamilyMemberVerificationRequested,
    /// <summary>The first household reporter decided; the second
    /// member is told the outcome for their own report.</summary>
    FamilyMemberVerificationDecided,
    /// <summary>No answer within half an hour: the second
    /// member's report was annulled entirely and they are told
    /// so, with no family details (Arlex, 2027-01-01).</summary>
    FamilyMemberVerificationAnnulled
}
