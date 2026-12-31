using System.ComponentModel;

namespace EleosHope.McpTools.Tools;

public sealed record NeedDto(
    [Description("Need type: Food, Water, Blanket, Clothing, Hygiene, Shower, Bed, Shelter, Transport, Accompaniment, Healthcare, CoveredSpace, Electricity or Presence.")]
    string Type,
    [Description("How many units are needed.")] int Quantity,
    [Description("Optional short note.")] string? Note = null);

public sealed record ResourceAtSceneDto(
    [Description("Resource type already present at the scene (same values as need type).")]
    string Type,
    [Description("How many units are already being provided.")] int Quantity,
    [Description("Optional short note.")] string? Note = null);

public sealed record CommitmentLegDto(
    [Description("Actor id responsible for this leg.")] Guid OwnerActorId,
    [Description("What this leg does, e.g. 'bring blankets to the monitor'.")] string Description,
    [Description("Deadline for this leg (ISO 8601).")] DateTimeOffset DueAt);

/// <summary>One typed ontology variable of an incident; fill exactly
/// one value slot, matching the catalog kind for the event type.</summary>
public sealed record IncidentVariableDto(
    [Description("Variable key from the ontology catalog for the event type, e.g. 'observedSignal', 'riskToSelfOrOthers', 'contactMode'.")]
    string Key,
    [Description("Text or choice value, when the variable is Text/Choice.")]
    string? TextValue = null,
    [Description("Numeric value, when the variable is Number.")]
    double? NumberValue = null,
    [Description("Boolean value, when the variable is Boolean.")]
    bool? BoolValue = null);
