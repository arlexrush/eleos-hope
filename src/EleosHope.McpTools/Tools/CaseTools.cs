using System.ComponentModel;
using EleosHope.Application.Features.Cases;
using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;
using ModelContextProtocol.Server;

namespace EleosHope.McpTools.Tools;

/// <summary>Monitor-facing tools. Thin wrappers over Application handlers.</summary>
[McpServerToolType]
public sealed class CaseTools(
    CreateCaseHandler createCase,
    AddObservationHandler addObservation,
    GetCaseStatusHandler getCaseStatus,
    ListMyIncidentsHandler listMyIncidents,
    TrackCaseResourcesHandler trackCaseResources,
    RecordOutcomeHandler recordOutcome)
{
    [McpServerTool(Name = "create_case"), Description(
        "Report a person in a street situation or another situation needing social care. " +
        "Geolocate and characterise the situation as well as possible before calling: " +
        "when the report is made from a mobile phone, coordinates come from the " +
        "phone GPS/geolocation service with the monitor consent; never invent them. " +
        "Always ask the monitor to share their geolocation in the report flow " +
        "before calling; if they decline, report with the public area only. " +
        "The exact location is only visible to the coordinator and the assigned provider; " +
        "the public area is a neighbourhood-level name. Include resources already at the " +
        "scene (your presence, water, food, phone...) so Eleos only mobilises what is missing. " +
        "Never include photos, names or identifying data of the person affected. " +
        "Classify the incident in the Eleos ontology when you can: layer " +
        "(Individual, Family, Emergency, Catastrophe) and eventType (e.g. " +
        "LonelinessCompany, EmotionalDistressSignal, FoodWater, SleepShelter, " +
        "HouseholdWithoutFood, InjuredOrUnconscious, DisasterImpactOngoing), " +
        "the language the incident was born in, and the typed variables of " +
        "that type. For EmotionalDistressSignal report the observed signal " +
        "and riskToSelfOrOthers only: never a diagnosis or evaluation. If " +
        "you omit the classification, Eleos records layer Individual and " +
        "infers the type from the needs. The layers declare which actor " +
        "layers attend the incident; official services attend inside the " +
        "network, and with immediate risk the territory emergency number " +
        "comes first. " +
        "The response carries a logistics confirmation (state, summary, next steps): " +
        "relay it to your person; commitments appear later via get_case_status.")]
    public async Task<string> CreateCase(
        [Description("Exact latitude of the situation.")] double latitude,
        [Description("Exact longitude of the situation.")] double longitude,
        [Description("Public area name at neighbourhood level, e.g. 'Benimàmet'. Never a street address.")]
        string publicArea,
        [Description("How many people are affected.")] int peopleCount,
        [Description("Urgency: Low, Medium, High or Critical.")] string urgency,
        [Description("Consent to receive help: Granted, Refused or Unknown.")] string consent,
        [Description("Needs observed.")] NeedDto[] needs,
        [Description("Resources already at the scene, including your own time/presence.")]
        ResourceAtSceneDto[] resourcesAtScene,
        [Description("Optional factual description of the situation, without identifying data.")]
        string? description = null,
        [Description("Optional reason for the urgency level.")] string? urgencyReason = null,
        [Description("Optional note about consent.")] string? consentNote = null,
        [Description("Optional ontology layer: Individual, Family, Emergency or Catastrophe. Must match the event type's layer.")]
        string? layer = null,
        [Description("Optional ontology event type, e.g. LonelinessCompany, EmotionalDistressSignal, FoodWater, HouseholdWithoutFood.")]
        string? eventType = null,
        [Description("Optional language the incident was born in, tag like 'es' or 'pt-BR'. Defaults to 'es'.")]
        string? language = null,
        [Description("Optional typed variables of the event type, validated against the ontology catalog.")]
        IncidentVariableDto[]? variables = null,
        CancellationToken cancellationToken = default)
    {
        var command = new CreateCaseCommand(
            latitude, longitude, publicArea, peopleCount,
            ToolSupport.ParseEnum<UrgencyLevel>(urgency, "urgency"),
            ToolSupport.ParseEnum<ConsentStatus>(consent, "consent"),
            needs.Select(n => new NeedInput(
                ToolSupport.ParseEnum<NeedType>(n.Type, "need type"), n.Quantity, n.Note)).ToList(),
            resourcesAtScene.Select(r => new ResourceAtSceneInput(
                ToolSupport.ParseEnum<NeedType>(r.Type, "resource type"), r.Quantity, r.Note)).ToList(),
            description, urgencyReason, consentNote,
            layer is null ? null : ToolSupport.ParseEnum<IncidentLayer>(layer, "layer"),
            eventType is null
                ? null
                : ToolSupport.ParseEnum<IncidentEventType>(eventType, "event type"),
            language,
            variables?.Select(v => new IncidentVariableInput(
                v.Key, v.TextValue, v.NumberValue, v.BoolValue)).ToList());
        return ToolSupport.Ok(await createCase.HandleAsync(command, cancellationToken));
    }

    [McpServerTool(Name = "add_observation"), Description(
        "Add a follow-up observation to a case you reported or coordinate.")]
    public async Task<string> AddObservation(
        [Description("Case id.")] Guid caseId,
        [Description("Factual observation, without identifying data.")] string description,
        [Description("When it was observed (ISO 8601); defaults to now.")] DateTimeOffset? observedAt = null,
        CancellationToken cancellationToken = default)
    {
        var result = await addObservation.HandleAsync(
            new AddObservationCommand(caseId, description, observedAt), cancellationToken);
        return ToolSupport.Ok(result, new { caseId, recorded = true });
    }

    [McpServerTool(Name = "get_case_status"), Description(
        "Read the status of a case you reported, any case if you coordinate, or a " +
        "case where your person accepted a commitment (tracking access begins at " +
        "acceptance, never at proposal). Returns the public view, remaining needs " +
        "and the logistics confirmation: commitments with provider name, reserved " +
        "quantity and legs (who does what, by when) so you can tell your person " +
        "what help arrives, plus the geographic coverage state (searching near, " +
        "expanding search, nearest viable provider at X estimated minutes, or no " +
        "viable provider yet): relay its message as-is. deliveryPoint (exact " +
        "meeting point of the reporting monitor) is present only for the reporting " +
        "monitor and the provider who accepted; it does not identify the person " +
        "affected and must never be shared beyond whoever carries the resource.")]
    public async Task<string> GetCaseStatus(
        [Description("Case id.")] Guid caseId,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await getCaseStatus.HandleAsync(new GetCaseStatusQuery(caseId), cancellationToken));

    [McpServerTool(Name = "list_my_incidents"), Description(
        "List the console incidents of your person: only active incidents and " +
        "incidents awaiting resource confirmation, in two differentiated sections " +
        "(active / awaitingConfirmation). Each resource carries its human state " +
        "(propuesto, aceptado, salida_confirmada, llegada_confirmada) and whether " +
        "your person must confirm next (provider confirms departure with " +
        "confirm_resource_departure; reporting monitor confirms arrival with " +
        "confirm_resource_arrival). An incident stays visible while resources " +
        "travel and one day after the last arrival, then leaves the console. " +
        "deliveryPoint (exact meeting point) appears only on incidents your person " +
        "reported or where they accepted a commitment; a merely proposed incident " +
        "shows the public area alone. Each resource names its type and reserved " +
        "quantity; originName/originAddress/originLatitude/originLongitude appear " +
        "only after acceptance, so monitor and provider both see what travels, " +
        "from where and to which meeting point, and the console can draw the " +
        "origin-to-destination route once departure is confirmed.")]
    public async Task<string> ListMyIncidents(
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await listMyIncidents.HandleAsync(
            new ListMyIncidentsQuery(), cancellationToken));

    [McpServerTool(Name = "track_case_resources"), Description(
        "Track the committed resources travelling to a case you reported (or any case " +
        "if you coordinate): per proposed/accepted commitment, the resource, provider, " +
        "status, current distance to the case and estimated arrival in minutes, from " +
        "the provider's consented live on-duty position (positionSource Live, with its " +
        "timestamp) or the offer's located node (Node). Unknown position means unknown " +
        "ETA: say so, never invent an arrival time. ETA is an estimate: relay it as " +
        "'llega en unos X min'. Exact provider position is included only while the " +
        "commitment is active and only for the reporting monitor/coordinator; use it " +
        "to show your person where help is coming from (map/route) and never share it " +
        "beyond them.")]
    public async Task<string> TrackCaseResources(
        [Description("Case id.")] Guid caseId,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await trackCaseResources.HandleAsync(
            new TrackCaseResourcesQuery(caseId), cancellationToken));

    [McpServerTool(Name = "record_outcome"), Description(
        "Close a case with its outcome, or with a closure reason when there is no outcome. " +
        "A case cannot close without one of the two.")]
    public async Task<string> RecordOutcome(
        [Description("Case id.")] Guid caseId,
        [Description("What happened, e.g. 'accepted shelter place at CAST'.")] string? outcome = null,
        [Description("Why the case closes without an outcome.")] string? closureReason = null,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await recordOutcome.HandleAsync(
            new RecordOutcomeCommand(caseId, outcome, closureReason), cancellationToken));
}
