namespace EleosHope.Domain.Cases.Enums;

/// <summary>
/// Link the monitor declares with the family when reporting a
/// family-layer event (Arlex, 2027-01-01): the agent always asks
/// «¿cuál es tu vínculo con la familia?» before create_case.
/// Declaration is a statement, never verification: declaring
/// HouseholdMember grants no access by itself — only a reporter
/// already bound to the standing household report unifies into it
/// with access. Anyone else whose requirements match the family's
/// open report contributes them from outside and learns only the
/// outcome of their own report. Stored as string.
/// </summary>
public enum FamilyLink
{
    /// <summary>Member of the household itself (self-report).</summary>
    HouseholdMember,
    /// <summary>Relative who does not live in the household.</summary>
    Relative,
    /// <summary>Neighbour of the family.</summary>
    Neighbor,
    /// <summary>External monitor with no family tie.</summary>
    ExternalMonitor
}
