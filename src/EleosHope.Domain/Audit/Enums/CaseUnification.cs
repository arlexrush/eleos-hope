namespace EleosHope.Domain.Audit.Enums;

/// <summary>
/// What the server decided when a new family report related to an
/// active one (ontology Slice 3). Stored as string.
/// </summary>
public enum CaseUnificationDecision
{
    /// <summary>Same household event: needs and variables were unified
    /// into the existing report; no second case was created.</summary>
    Unified,

    /// <summary>Relation was doubtful: nothing was merged, the new
    /// report stands on its own and is flagged as a possible
    /// duplicate of the related case for human follow-up.</summary>
    FlaggedPossibleDuplicate
}
