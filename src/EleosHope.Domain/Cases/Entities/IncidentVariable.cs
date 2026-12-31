using EleosHope.Domain.Cases.Ontology;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.Entities;

/// <summary>
/// One typed variable value of an incident, validated against the
/// ontology catalog for its event type. Exactly one value slot is
/// filled, matching <see cref="Kind"/>; choices travel as text.
/// </summary>
public sealed class IncidentVariable : Entity<Guid>
{
    // For EF Core materialisation.
    private IncidentVariable() { }

    internal IncidentVariable(
        Guid id, string key, IncidentVariableKind kind,
        string? textValue, double? numberValue, bool? boolValue) : base(id)
    {
        Key = key;
        Kind = kind;
        TextValue = textValue;
        NumberValue = numberValue;
        BoolValue = boolValue;
    }

    public string Key { get; private set; } = null!;
    public IncidentVariableKind Kind { get; private set; }
    public string? TextValue { get; private set; }
    public double? NumberValue { get; private set; }
    public bool? BoolValue { get; private set; }
}

/// <summary>A typed variable value as reported by the agent.</summary>
public sealed record IncidentVariableInput(
    string Key,
    string? TextValue = null,
    double? NumberValue = null,
    bool? BoolValue = null);
