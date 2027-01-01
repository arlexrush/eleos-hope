using EleosHope.Domain.Audit.Enums;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Audit.Aggregates;

/// <summary>
/// Append-only audit record of one family-report unification decision
/// (ontology Slice 3, Arlex 2026-12-31/2027-01-01): each agent reports
/// what its person says, and the server looks for relations between
/// reports. When several members report the same household event with
/// different needs, the server unifies every need into one report —
/// never duplicating, never losing a need, never merging distinct
/// households. When the relation is doubtful it does not merge and
/// flags the new report instead.
///
/// One entry per decision: the case that stands, the related case
/// (for a unification, the incoming report never became a case, so
/// <see cref="RelatedCaseId"/> is null and the incoming reporter and
/// what was absorbed are recorded), the matching evidence in human
/// terms, and what was added or conflicted. Data-minimal: ids, counts
/// and variable keys only — never exact locations, variable values or
/// data of the household.
///
/// Immutability is layered like the confirmation audit: no setters or
/// mutating methods, an append/read-only application port, and the
/// DbContext refusing updates/deletes of these entries.
/// </summary>
public sealed class CaseUnificationAuditEntry : AggregateRoot<Guid>
{
    // For EF Core materialisation.
    private CaseUnificationAuditEntry() { }

    private CaseUnificationAuditEntry(
        Guid id, CaseUnificationDecision decision, Guid caseId,
        Guid? relatedCaseId, Guid incomingReporterActorId,
        IncidentEventType eventType, string evidence,
        int addedNeeds, int updatedNeeds, int addedVariables,
        string? conflictingVariableKeys, DateTimeOffset occurredAt)
        : base(id)
    {
        Decision = decision;
        CaseId = caseId;
        RelatedCaseId = relatedCaseId;
        IncomingReporterActorId = incomingReporterActorId;
        EventType = eventType;
        Evidence = evidence;
        AddedNeeds = addedNeeds;
        UpdatedNeeds = updatedNeeds;
        AddedVariables = addedVariables;
        ConflictingVariableKeys = conflictingVariableKeys;
        OccurredAt = occurredAt;
    }

    public CaseUnificationDecision Decision { get; private set; }
    /// <summary>The case that stands after the decision (the unified
    /// case, or the new flagged case).</summary>
    public Guid CaseId { get; private set; }
    /// <summary>For a doubtful relation, the active case it may
    /// duplicate. Null when unified: no second case ever existed.</summary>
    public Guid? RelatedCaseId { get; private set; }
    public Guid IncomingReporterActorId { get; private set; }
    public IncidentEventType EventType { get; private set; }
    /// <summary>Matching evidence in human terms (same public area,
    /// distance band, time window, type) — never exact coordinates.</summary>
    public string Evidence { get; private set; } = null!;
    public int AddedNeeds { get; private set; }
    public int UpdatedNeeds { get; private set; }
    public int AddedVariables { get; private set; }
    /// <summary>Comma-separated variable keys whose incoming value
    /// differed from the standing one (kept, not overwritten).</summary>
    public string? ConflictingVariableKeys { get; private set; }
    /// <summary>Server clock at the decision; never client-supplied.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    public static CaseUnificationAuditEntry Record(
        CaseUnificationDecision decision, Guid caseId, Guid? relatedCaseId,
        Guid incomingReporterActorId, IncidentEventType eventType,
        string evidence, int addedNeeds, int updatedNeeds,
        int addedVariables, IReadOnlyList<string> conflictingVariableKeys,
        DateTimeOffset occurredAt) =>
        new(Guid.NewGuid(), decision, caseId, relatedCaseId,
            incomingReporterActorId, eventType, evidence, addedNeeds,
            updatedNeeds, addedVariables,
            conflictingVariableKeys.Count == 0
                ? null
                : string.Join(",", conflictingVariableKeys),
            occurredAt);
}
