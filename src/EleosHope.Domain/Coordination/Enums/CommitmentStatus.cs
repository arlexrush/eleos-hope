namespace EleosHope.Domain.Coordination.Enums;

public enum CommitmentStatus
{
    Proposed,
    Accepted,
    /// <summary>Provider confirmed through their agent that the resource left (Arlex, 2026-12-29).</summary>
    DepartureConfirmed,
    /// <summary>Reporting monitor confirmed through their agent that the resource arrived.</summary>
    ArrivalConfirmed,
    Declined,
    Expired,
    Completed
}
