using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.Ontology;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Cases;

/// <summary>
/// Guided report (Slice 2 of the ontology, Arlex 2027-01-01): the
/// agent asks Eleos for the catalog before questioning its person,
/// classifies what the monitor tells, and asks only the variables
/// of that one event type. Filters keep the payload small: a layer
/// returns its types, an event type returns just itself.
/// </summary>
public sealed record GetIncidentCatalogQuery(
    IncidentLayer? Layer = null,
    IncidentEventType? EventType = null);

public sealed record IncidentCatalogChoice(string Value, string Label);

public sealed record IncidentCatalogVariable(
    string Key,
    string Label,
    string Kind,
    bool Required,
    /// <summary>Slot of create_case variables[] to fill: textValue,
    /// numberValue or boolValue. Exactly one, matching Kind.</summary>
    string ValueSlot,
    /// <summary>How to ask it, in human words; the agent adapts the
    /// wording to its person and never reads the catalog aloud.</summary>
    string Ask,
    IReadOnlyList<IncidentCatalogChoice> Choices);

public sealed record IncidentCatalogType(
    IncidentEventType EventType,
    string Label,
    IncidentLayer Layer,
    string LayerLabel,
    IReadOnlyList<IncidentLayer> AttendingLayers,
    IReadOnlyList<string> AttendingLayerLabels,
    IReadOnlyList<IncidentCatalogVariable> Variables,
    /// <summary>Needs that usually cover this type. Guidance only:
    /// report the needs actually observed, never copy blindly.</summary>
    IReadOnlyList<NeedType> SuggestedNeeds,
    IReadOnlyList<string> Guidance);

public sealed record IncidentCatalogLayer(
    IncidentLayer Layer,
    string Label,
    IReadOnlyList<IncidentEventType> EventTypes);

public sealed record GetIncidentCatalogResponse(
    string OntologyVersion,
    IReadOnlyList<string> Instructions,
    IReadOnlyList<IncidentCatalogLayer> Layers,
    IReadOnlyList<IncidentCatalogType> Types);

public sealed class GetIncidentCatalogHandler(ICurrentActor current)
{
    public Task<Result<GetIncidentCatalogResponse>> HandleAsync(
        GetIncidentCatalogQuery query, CancellationToken cancellationToken = default)
    {
        // Same gate as create_case: the catalog guides a report, so
        // it belongs to a mandated monitor/provider agent.
        var authorized = Authorization.Require(current, Scopes.CasesReport,
            ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Task.FromResult(
                Result.Failure<GetIncidentCatalogResponse>(authorized.Error));

        var definitions = IncidentCatalog.All
            .Where(d => query.Layer is null || d.Layer == query.Layer)
            .Where(d => query.EventType is null || d.Type == query.EventType)
            .ToList();
        if (query.EventType is { } type && definitions.Count == 0)
            return Task.FromResult(Result.Failure<GetIncidentCatalogResponse>(
                new Error("catalog.event_type", $"Unknown event type {type}.")));

        var layers = Enum.GetValues<IncidentLayer>()
            .Select(layer => new IncidentCatalogLayer(
                layer,
                IncidentCatalog.LayerLabel(layer),
                IncidentCatalog.All
                    .Where(d => d.Layer == layer).Select(d => d.Type).ToList()))
            .ToList();

        return Task.FromResult(Result.Success(new GetIncidentCatalogResponse(
            "0.2",
            [
                "Listen first: classify what the monitor tells into ONE " +
                "event type, then ask only the variables of that type. " +
                "Never run through the whole catalog or read it aloud.",
                "Ask required variables always; ask optional ones only " +
                "when they help attend the incident. If the person does " +
                "not know, omit the variable: never invent a value.",
                "Fill exactly one value slot per variable, matching its " +
                "kind; choice values must be one of the listed values.",
                "Suggested needs guide you: report the needs actually " +
                "observed, with quantities, plus resources already at " +
                "the scene so Eleos mobilises only what is missing.",
                "Never include photos, names or identifying data of the " +
                "person affected, and never money or donations: Eleos " +
                "attends with people, material resources and referral.",
                "Report in the language the incident was born in. Ask " +
                "geolocation consent before create_case; coordinates " +
                "come from the phone GPS, never estimated.",
                "With immediate risk to life or health, do not delay " +
                "the official referral to finish the questions: the " +
                "territory emergency number comes first and Eleos " +
                "accompanies, never replaces official services.",
                "Name the territory the incident was born in when " +
                "you know it (country, region, locality, postal " +
                "code): it sectorises the official actors of that " +
                "zone inside the network. Unknown stays unknown; " +
                "never invent it. Attending layers never confirm " +
                "official receipt: only a real commitment does, " +
                "and only where a verified institutional actor " +
                "of that territory exists in the network.",
            ],
            layers,
            definitions.Select(ToType).ToList())));
    }

    private static IncidentCatalogType ToType(IncidentTypeDefinition definition) =>
        new(
            definition.Type,
            definition.Label,
            definition.Layer,
            IncidentCatalog.LayerLabel(definition.Layer),
            definition.AttendingLayers,
            definition.AttendingLayers
                .Select(IncidentCatalog.LayerLabel).ToList(),
            definition.Variables.Select(ToVariable).ToList(),
            definition.SuggestedNeeds,
            GuidanceFor(definition));

    private static IncidentCatalogVariable ToVariable(
        IncidentVariableDefinition variable) =>
        new(
            variable.Key,
            variable.Label,
            variable.Kind.ToString(),
            variable.Required,
            variable.Kind switch
            {
                IncidentVariableKind.Number => "numberValue",
                IncidentVariableKind.Boolean => "boolValue",
                _ => "textValue"
            },
            variable.Required
                ? $"Pregunta siempre: {variable.Label}."
                : $"Pregunta solo si ayuda a atender: {variable.Label}.",
            (variable.Choices ?? [])
                .Select(c => new IncidentCatalogChoice(
                    c, IncidentVariableDisplay.ChoiceLabel(c)))
                .ToList());

    private static IReadOnlyList<string> GuidanceFor(
        IncidentTypeDefinition definition)
    {
        var guidance = new List<string>();
        if (definition.AttendingLayers.Contains(IncidentLayer.Emergency)
            || definition.AttendingLayers.Contains(IncidentLayer.Catastrophe))
            guidance.Add(
                "Official services of the territory attend this type " +
                "inside the network; the layers decide who receives " +
                "it, not mere closeness.");
        switch (definition.Type)
        {
            case IncidentEventType.EmotionalDistressSignal:
                guidance.Add(
                    "Capture the observed signal and the risk flag " +
                    "only: never a diagnosis or evaluation. With " +
                    "risk, emergency services join the attending " +
                    "layers and the official referral comes first.");
                break;
            case IncidentEventType.InjuredOrUnconscious:
            case IncidentEventType.MentalHealthCrisisWithRisk:
            case IncidentEventType.MinorOrDependentAtRisk:
                guidance.Add(
                    "Immediate risk: refer to the territory " +
                    "emergency number first; stay with the person " +
                    "if safe and consented until the service arrives.");
                break;
            case IncidentEventType.UrgentLocalSocialNeed:
                guidance.Add(
                    "The social services of the locality attend " +
                    "this type inside the network, by territory; " +
                    "nearby people accompany with layer-1 " +
                    "resources meanwhile.");
                break;
            case IncidentEventType.ArmedConflictCollectiveViolence:
                guidance.Add(
                    "Never report positions of armed actors; " +
                    "volunteers only where safe and permitted.");
                break;
            case IncidentEventType.DisasterAlertPrevention:
                guidance.Add(
                    "Prevention information only from official " +
                    "sources: name the source, and check " +
                    "list_external_alerts for the registered " +
                    "alert of that territory before reporting; " +
                    "never invent or extend an alert.");
                break;
            case IncidentEventType.DisasterImpactOngoing:
                guidance.Add(
                    "Impact in course: the large emergency " +
                    "services of the territory attend inside the " +
                    "network; volunteers only where the authority " +
                    "permits. With critical urgency the official " +
                    "referral comes first.");
                break;
            case IncidentEventType.PostDisasterBasicNeeds:
            case IncidentEventType.PostDisasterReconstruction:
                guidance.Add(
                    "Post-impact: community layers attend at " +
                    "scale ordered by zone, alongside the " +
                    "official services of the territory. No " +
                    "money or donations are managed by Eleos.");
                break;
            case IncidentEventType.PostDisasterReunification:
                guidance.Add(
                    "Referral only: Eleos never publishes lists " +
                    "of people and captures no names here; refer " +
                    "to the official reunification service of " +
                    "the territory.");
                break;
            case IncidentEventType.HouseholdWithoutFood:
            case IncidentEventType.HouseholdEmergency:
            case IncidentEventType.CohabitationDifficulties:
            case IncidentEventType.ConflictWithThirdParty:
            case IncidentEventType.CaregiverOverwhelmed:
                guidance.Add(
                    "Always ask the monitor their link with the " +
                    "family — household member, relative, " +
                    "neighbour or external monitor — and pass it " +
                    "as familyLink in create_case; Eleos refuses " +
                    "a family report without it. A household can " +
                    "self-report through one member. If family " +
                    "members already reported the same event and " +
                    "this monitor is not verified as bound to " +
                    "that report, Eleos sums their requirements " +
                    "directly into the family's report and " +
                    "informs them only of the outcome of their " +
                    "own report, never family details.");
                break;
        }
        return guidance;
    }
}
