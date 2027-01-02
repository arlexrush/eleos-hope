using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Domain.Cases.Aggregates;

/// <summary>
/// Append-only record of one pattern-validation dialogue
/// (Arlex, 2027-01-02, spec v4.12): the agent noticed a
/// pattern or anti-pattern in the aggregated zone data, asked
/// its monitor about it in dialogue — never as an accusation —
/// and this row keeps the pattern summary, the question and
/// the monitor's answer. Human review happens only when the
/// pattern persists after the dialogue
/// (<see cref="NeedsHumanReview"/>); the record itself never
/// sanctions anyone and never withholds today's help.
///
/// Data-minimal by construction: public area name only, no
/// exact point, no affected people, no household variables.
/// The monitor is the actor whose agent held the dialogue.
/// Immutability is layered like the audit logs: no setters or
/// mutating methods, an append/read-only application port, and
/// the DbContext refusing updates/deletes.
/// </summary>
public sealed class PatternDialogueRecord : AggregateRoot<Guid>
{
    // For EF Core materialisation.
    private PatternDialogueRecord() { }

    private PatternDialogueRecord(
        Guid id, Guid monitorActorId, string publicArea,
        string patternSummary, string question, string? answer,
        PatternDialogueOutcome outcome, Guid? relatedCaseId,
        DateTimeOffset recordedAt) : base(id)
    {
        MonitorActorId = monitorActorId;
        PublicArea = publicArea;
        PatternSummary = patternSummary;
        Question = question;
        Answer = answer;
        Outcome = outcome;
        RelatedCaseId = relatedCaseId;
        RecordedAt = recordedAt;
    }

    /// <summary>The monitor whose agent held the dialogue.</summary>
    public Guid MonitorActorId { get; private set; }
    /// <summary>Neighbourhood-level public area, never an address.</summary>
    public string PublicArea { get; private set; } = null!;
    /// <summary>What the agent noticed in the aggregate, in
    /// human terms, without identifying data.</summary>
    public string PatternSummary { get; private set; } = null!;
    public string Question { get; private set; } = null!;
    /// <summary>The monitor's answer as transmitted by their
    /// agent; null only when they declined to answer.</summary>
    public string? Answer { get; private set; }
    public PatternDialogueOutcome Outcome { get; private set; }
    /// <summary>The monitor's own report the dialogue was
    /// about, when there is one. Never another household's.</summary>
    public Guid? RelatedCaseId { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }

    /// <summary>Human review only when the pattern persists
    /// after the dialogue (Arlex, 2027-01-02): explained
    /// repetitions close here, with no consequence.</summary>
    public bool NeedsHumanReview =>
        Outcome != PatternDialogueOutcome.Explained;

    public static Result<PatternDialogueRecord> Record(
        Guid monitorActorId, string publicArea,
        string patternSummary, string question, string? answer,
        PatternDialogueOutcome outcome, Guid? relatedCaseId,
        DateTimeOffset recordedAt)
    {
        if (monitorActorId == Guid.Empty)
            return Result.Failure<PatternDialogueRecord>(new Error(
                "pattern_dialogue.monitor", "A monitor is required."));
        var area = Clean(publicArea);
        var summary = Clean(patternSummary);
        var asked = Clean(question);
        var replied = Clean(answer);
        if (area is null || area.Length > 120)
            return Result.Failure<PatternDialogueRecord>(new Error(
                "pattern_dialogue.area",
                "Public area is required (neighbourhood level, max 120 characters)."));
        if (summary is null || summary.Length > 1000)
            return Result.Failure<PatternDialogueRecord>(new Error(
                "pattern_dialogue.summary",
                "Pattern summary is required (max 1000 characters, no identifying data)."));
        if (asked is null || asked.Length > 1000)
            return Result.Failure<PatternDialogueRecord>(new Error(
                "pattern_dialogue.question",
                "The question asked is required (max 1000 characters)."));
        if (outcome != PatternDialogueOutcome.MonitorDeclinedToAnswer
            && replied is null)
            return Result.Failure<PatternDialogueRecord>(new Error(
                "pattern_dialogue.answer",
                "The monitor's answer is required unless they declined to answer."));
        if (replied is { Length: > 2000 })
            return Result.Failure<PatternDialogueRecord>(new Error(
                "pattern_dialogue.answer",
                "The monitor's answer is too long (max 2000 characters)."));
        return Result.Success(new PatternDialogueRecord(
            Guid.NewGuid(), monitorActorId, area, summary, asked,
            outcome == PatternDialogueOutcome.MonitorDeclinedToAnswer
                ? null
                : replied,
            outcome, relatedCaseId, recordedAt));
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
