using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.Events;
using EleosHope.Domain.Cases.Ontology;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Domain.Cases.Aggregates;

/// <summary>Public projection of a case. Contains no exact location by construction.</summary>
public sealed record PublicCaseView(
    Guid CaseId,
    string Area,
    CaseStatus Status,
    UrgencyLevel Urgency,
    int PeopleCount,
    DateTimeOffset ReportedAt,
    // Ontology classification (Slice 1, 2026-12-31): layer, event
    // type, language the incident was born in and the actor layers
    // that attend it. Labels travel so consoles never invent them.
    IncidentLayer Layer,
    IncidentEventType EventType,
    string LayerLabel,
    string EventTypeLabel,
    string Language,
    IReadOnlyList<IncidentLayer> AttendingLayers);

public sealed class CareCase : AggregateRoot<Guid>
{
    private readonly List<Observation> _observations = [];
    private readonly List<CaseNeed> _needs = [];
    private readonly List<ResourceAtScene> _resourcesAtScene = [];
    private readonly List<IncidentVariable> _variables = [];

    // For EF Core materialisation.
    private CareCase() { }

    private CareCase(
        Guid id,
        Guid reportedByActorId,
        GeoPoint exactLocation,
        PublicLocation publicLocation,
        int peopleCount,
        Urgency urgency,
        Consent consent,
        DateTimeOffset reportedAt,
        IncidentLayer layer,
        IncidentEventType eventType,
        string language) : base(id)
    {
        Layer = layer;
        EventType = eventType;
        Language = language;
        ReportedByActorId = reportedByActorId;
        ExactLocation = exactLocation;
        PublicLocation = publicLocation;
        PeopleCount = peopleCount;
        Urgency = urgency;
        Consent = consent;
        ReportedAt = reportedAt;
        Status = CaseStatus.Reported;
    }

    public Guid ReportedByActorId { get; private set; }
    /// <summary>Sensitive. Only coordinator / assigned provider may read it (enforced in Api).</summary>
    public GeoPoint ExactLocation { get; private set; } = null!;
    public PublicLocation PublicLocation { get; private set; } = null!;
    public int PeopleCount { get; private set; }
    public Urgency Urgency { get; private set; } = null!;
    public Consent Consent { get; private set; } = null!;
    public CaseStatus Status { get; private set; }
    public DateTimeOffset ReportedAt { get; private set; }
    /// <summary>Ontology layer of the incident (v0.2).</summary>
    public IncidentLayer Layer { get; private set; }
    /// <summary>Ontology event type; its catalog entry declares the
    /// actor layers that attend it and its typed variables.</summary>
    public IncidentEventType EventType { get; private set; }
    /// <summary>Language the incident was born in (BCP 47-ish tag,
    /// e.g. "es", "pt-BR"); information travels in that language so
    /// the flow never waits on translation (Arlex, 2026-12-31).</summary>
    public string Language { get; private set; } = "es";
    public string? Outcome { get; private set; }
    public string? ClosureReason { get; private set; }

    public IReadOnlyCollection<Observation> Observations => _observations.AsReadOnly();
    public IReadOnlyCollection<CaseNeed> Needs => _needs.AsReadOnly();
    public IReadOnlyCollection<ResourceAtScene> ResourcesAtScene => _resourcesAtScene.AsReadOnly();
    public IReadOnlyCollection<IncidentVariable> Variables => _variables.AsReadOnly();

    /// <summary>
    /// Actor layers that attend this incident: the catalog layers of
    /// its type, plus Emergency when an emotional-distress signal
    /// carries risk to self or others — that risk is referred to the
    /// official service of the territory first, Eleos accompanies.
    /// </summary>
    public IReadOnlyList<IncidentLayer> AttendingLayers()
    {
        var layers = IncidentCatalog.Of(EventType).AttendingLayers.ToList();
        if (EventType == IncidentEventType.EmotionalDistressSignal
            && _variables.Any(v => v.Key == "riskToSelfOrOthers" && v.BoolValue == true)
            && !layers.Contains(IncidentLayer.Emergency))
            layers.Add(IncidentLayer.Emergency);
        return layers;
    }

    public static Result<CareCase> Report(
        Guid reportedByActorId,
        GeoPoint exactLocation,
        PublicLocation publicLocation,
        int peopleCount,
        Urgency urgency,
        Consent consent,
        DateTimeOffset reportedAt,
        IncidentEventType? eventType = null,
        IncidentLayer? layer = null,
        string? language = null,
        IReadOnlyList<IncidentVariableInput>? variables = null)
    {
        if (peopleCount < 1)
            return Result.Failure<CareCase>(new Error("case.people_count", "At least one person must be reported."));

        // Ontology classification (Slice 1): an unclassified report
        // keeps working exactly as before, as layer Individual with
        // the type the handler inferred from its needs. A declared
        // layer must be the catalog layer of the declared type.
        var type = eventType ?? IncidentEventType.FoodWater;
        var definition = IncidentCatalog.Of(type);
        if (layer is { } declared && declared != definition.Layer)
            return Result.Failure<CareCase>(new Error("case.layer_mismatch",
                $"Event type {type} belongs to layer {definition.Layer}, not {declared}."));

        var normalizedLanguage = NormalizeLanguage(language);
        if (normalizedLanguage is null)
            return Result.Failure<CareCase>(new Error("case.language",
                "Language must be a tag like 'es' or 'pt-BR'."));

        var validated = ValidateVariables(definition, variables ?? []);
        if (validated.IsFailure)
            return Result.Failure<CareCase>(validated.Error);

        var careCase = new CareCase(
            Guid.NewGuid(), reportedByActorId, exactLocation, publicLocation,
            peopleCount, urgency, consent, reportedAt,
            definition.Layer, type, normalizedLanguage);
        careCase._variables.AddRange(validated.Value);
        careCase.Raise(new CaseReported(careCase.Id, reportedByActorId, publicLocation.Area));
        return Result.Success(careCase);
    }

    public Result AddObservation(Guid actorId, DateTimeOffset observedAt, string description)
    {
        if (Status == CaseStatus.Closed)
            return Result.Failure(new Error("case.closed", "A closed case accepts no observations."));
        if (string.IsNullOrWhiteSpace(description))
            return Result.Failure(new Error("case.observation", "Description is required."));
        _observations.Add(new Observation(Guid.NewGuid(), actorId, observedAt, description.Trim()));
        return Result.Success();
    }

    public Result AddNeed(NeedType type, int quantity, string? note = null)
    {
        if (quantity < 1)
            return Result.Failure(new Error("case.need_quantity", "Quantity must be at least 1."));
        _needs.Add(new CaseNeed(Guid.NewGuid(), type, quantity, note));
        return Result.Success();
    }

    public Result AddResourceAtScene(Guid providerActorId, NeedType type, int quantity, string? note = null)
    {
        if (quantity < 1)
            return Result.Failure(new Error("case.resource_quantity", "Quantity must be at least 1."));
        _resourcesAtScene.Add(new ResourceAtScene(Guid.NewGuid(), providerActorId, type, quantity, note));
        return Result.Success();
    }

    /// <summary>Needs not yet covered by resources at scene or commitments.</summary>
    public IReadOnlyCollection<CaseNeed> RemainingNeeds() =>
        _needs.Where(need => !need.IsCovered
            && _resourcesAtScene.Where(r => r.Type == need.Type).Sum(r => r.Quantity) < need.Quantity)
            .ToList().AsReadOnly();

    public void UpdateConsent(Consent consent) => Consent = consent;

    public Result Escalate(string reason)
    {
        if (Status == CaseStatus.Closed)
            return Result.Failure(new Error("case.closed", "A closed case cannot be escalated."));
        if (string.IsNullOrWhiteSpace(reason))
            return Result.Failure(new Error("case.escalation_reason", "Escalation reason is required."));
        Status = CaseStatus.Escalated;
        Raise(new CaseEscalated(Id, reason.Trim()));
        return Result.Success();
    }

    /// <summary>Invariant: a case never closes without an outcome or a closure reason.</summary>
    public Result Close(string? outcome, string? closureReason)
    {
        if (Status == CaseStatus.Closed)
            return Result.Failure(new Error("case.closed", "Case is already closed."));
        if (string.IsNullOrWhiteSpace(outcome) && string.IsNullOrWhiteSpace(closureReason))
            return Result.Failure(new Error("case.closure", "Outcome or closure reason is required to close a case."));

        Outcome = string.IsNullOrWhiteSpace(outcome) ? null : outcome.Trim();
        ClosureReason = string.IsNullOrWhiteSpace(closureReason) ? null : closureReason.Trim();
        Status = CaseStatus.Closed;
        if (Outcome is not null)
            Raise(new OutcomeRecorded(Id, Outcome));
        return Result.Success();
    }

    public PublicCaseView ToPublicView() =>
        new(Id, PublicLocation.Area, Status, Urgency.Level, PeopleCount, ReportedAt,
            Layer, EventType,
            IncidentCatalog.LayerLabel(Layer),
            IncidentCatalog.Of(EventType).Label,
            Language, AttendingLayers());

    private static string? NormalizeLanguage(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
            return "es";
        var parts = language.Trim().Split('-');
        if (parts.Length > 2
            || parts[0].Length is < 2 or > 3
            || !parts[0].All(char.IsAsciiLetter)
            || (parts.Length == 2
                && (parts[1].Length is < 2 or > 4 || !parts[1].All(char.IsAsciiLetter))))
            return null;
        return parts.Length == 1
            ? parts[0].ToLowerInvariant()
            : $"{parts[0].ToLowerInvariant()}-{parts[1].ToUpperInvariant()}";
    }

    /// <summary>
    /// Typed variables are validated against the catalog of the event
    /// type: unknown keys, duplicates, wrong kinds, choices outside
    /// the list and missing required variables are rejected, never
    /// silently stored. The monitor's signal is captured as reported;
    /// no diagnosis is accepted or derived here.
    /// </summary>
    private static Result<List<IncidentVariable>> ValidateVariables(
        IncidentTypeDefinition definition,
        IReadOnlyList<IncidentVariableInput> inputs)
    {
        var byKey = definition.Variables.ToDictionary(v => v.Key);
        var seen = new HashSet<string>();
        var validated = new List<IncidentVariable>();
        foreach (var input in inputs)
        {
            if (!byKey.TryGetValue(input.Key, out var variable))
                return Result.Failure<List<IncidentVariable>>(new Error(
                    "case.variable_unknown",
                    $"Variable '{input.Key}' does not belong to event type {definition.Type}."));
            if (!seen.Add(input.Key))
                return Result.Failure<List<IncidentVariable>>(new Error(
                    "case.variable_duplicate",
                    $"Variable '{input.Key}' was reported twice."));
            var filled = (input.TextValue is not null ? 1 : 0)
                + (input.NumberValue is not null ? 1 : 0)
                + (input.BoolValue is not null ? 1 : 0);
            var kindMatches = variable.Kind switch
            {
                IncidentVariableKind.Text or IncidentVariableKind.Choice =>
                    input.TextValue is not null,
                IncidentVariableKind.Number => input.NumberValue is not null,
                IncidentVariableKind.Boolean => input.BoolValue is not null,
                _ => false
            };
            if (filled != 1 || !kindMatches)
                return Result.Failure<List<IncidentVariable>>(new Error(
                    "case.variable_kind",
                    $"Variable '{input.Key}' must carry exactly one {variable.Kind} value."));
            if (input.TextValue is { Length: > 1000 })
                return Result.Failure<List<IncidentVariable>>(new Error(
                    "case.variable_too_long",
                    $"Variable '{input.Key}' exceeds 1000 characters."));
            if (input.NumberValue is { } number && !double.IsFinite(number))
                return Result.Failure<List<IncidentVariable>>(new Error(
                    "case.variable_number",
                    $"Variable '{input.Key}' must be a finite number."));
            if (variable.Kind == IncidentVariableKind.Choice
                && !(variable.Choices?.Contains(input.TextValue!) ?? false))
                return Result.Failure<List<IncidentVariable>>(new Error(
                    "case.variable_choice",
                    $"Variable '{input.Key}' must be one of: " +
                    string.Join(", ", variable.Choices ?? [])));
            validated.Add(new IncidentVariable(
                Guid.NewGuid(), input.Key, variable.Kind,
                input.TextValue?.Trim(), input.NumberValue, input.BoolValue));
        }
        foreach (var required in definition.Variables.Where(v => v.Required))
        {
            if (!seen.Contains(required.Key))
                return Result.Failure<List<IncidentVariable>>(new Error(
                    "case.variable_required",
                    $"Variable '{required.Key}' ({required.Label}) is required " +
                    $"for event type {definition.Type}."));
        }
        return Result.Success(validated);
    }
}
