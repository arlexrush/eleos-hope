namespace EleosHope.Domain.Audit.Enums;

/// <summary>Which movement confirmation was registered. Stored as string.</summary>
public enum ConfirmationKind
{
    Departure,
    Arrival
}

/// <summary>
/// Role in which the confirmer acted for this confirmation (a volunteer
/// carries Monitor|Provider; the audit records the capacity used, not
/// every attribute held). Stored as string.
/// </summary>
public enum ConfirmerRole
{
    Provider,
    Monitor,
    Administrator
}

/// <summary>
/// Channel through which the confirmation reached the server. Today
/// both confirmations arrive through the person's agent (MCP tool);
/// Telegram/console values exist so future entry points record
/// themselves honestly instead of impersonating the agent. Stored as
/// string.
/// </summary>
public enum ConfirmationChannel
{
    Agent,
    Telegram,
    Console
}
