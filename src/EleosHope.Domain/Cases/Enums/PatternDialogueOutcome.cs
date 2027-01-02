namespace EleosHope.Domain.Cases.Enums;

/// <summary>
/// How a pattern-validation dialogue with the monitor ended
/// (Arlex, 2027-01-02, spec v4.12). An anti-pattern only ever
/// justifies asking; it never denies today's help. Only an
/// unexplained or unanswered pattern goes to human review.
/// </summary>
public enum PatternDialogueOutcome
{
    /// <summary>The monitor explained the repetition (same
    /// family, a soup kitchen, a street with many people...).
    /// No review, no consequence.</summary>
    Explained,

    /// <summary>The explanation did not clear the pattern, or
    /// the pattern persists after the dialogue: a human
    /// reviews. Still no automatic sanction.</summary>
    StillUnclear,

    /// <summary>The monitor declined to answer. Declining is
    /// their right as a volunteer; the record goes to human
    /// review so a person, not the software, decides whether
    /// anything follows.</summary>
    MonitorDeclinedToAnswer
}
