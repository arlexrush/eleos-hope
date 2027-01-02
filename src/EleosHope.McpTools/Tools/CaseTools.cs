using System.ComponentModel;
using EleosHope.Application.Features.Cases;
using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;
using ModelContextProtocol.Server;

namespace EleosHope.McpTools.Tools;

/// <summary>Monitor-facing tools. Thin wrappers over Application handlers.</summary>
[McpServerToolType]
public sealed class CaseTools(
    GetIncidentCatalogHandler getIncidentCatalog,
    CreateCaseHandler createCase,
    AddObservationHandler addObservation,
    GetCaseStatusHandler getCaseStatus,
    GetFamilyContributionResultHandler getFamilyContributionResult,
    ListPendingFamilyVerificationsHandler listPendingFamilyVerifications,
    DecideFamilyMemberVerificationHandler decideFamilyMemberVerification,
    ListMyIncidentsHandler listMyIncidents,
    TrackCaseResourcesHandler trackCaseResources,
    RecordOutcomeHandler recordOutcome,
    GetZonePatternDataHandler getZonePatternData,
    RecordPatternDialogueHandler recordPatternDialogue,
    ListPatternReviewsHandler listPatternReviews)
{
    [McpServerTool(Name = "get_incident_catalog"), Description(
        "Guided report, step 1 (ontology Slice 2): call this BEFORE " +
        "questioning your person about a situation to report, and before " +
        "create_case. It returns the incident ontology: four layers " +
        "(Individual, Family, Emergency, Catastrophe), every event type " +
        "with its label, the actor layers that attend it, its typed " +
        "variables (key, label, kind, required, value slot, how to ask, " +
        "choice values) and suggested needs. Listen to the monitor first, " +
        "classify what they tell into ONE event type, then ask only the " +
        "variables of that type: required ones always, optional ones only " +
        "when they help attend. Never run through the whole catalog, never " +
        "read it aloud, never invent a value the person did not give: omit " +
        "unknown optional variables. Filter by layer or eventType to keep " +
        "the answer small once you suspect the classification. With " +
        "immediate risk to life or health, do not delay the official " +
        "referral to finish the questions.")]
    public async Task<string> GetIncidentCatalog(
        [Description("Optional layer filter: Individual, Family, Emergency or Catastrophe.")]
        string? layer = null,
        [Description("Optional event type filter, e.g. LonelinessCompany, HouseholdWithoutFood, InjuredOrUnconscious.")]
        string? eventType = null,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await getIncidentCatalog.HandleAsync(
            new GetIncidentCatalogQuery(
                layer is null ? null : ToolSupport.ParseEnum<IncidentLayer>(layer, "layer"),
                eventType is null
                    ? null
                    : ToolSupport.ParseEnum<IncidentEventType>(eventType, "event type")),
            cancellationToken));

    [McpServerTool(Name = "create_case"), Description(
        "Guided report, step 2: report the classified incident. First call " +
        "get_incident_catalog, classify what the monitor tells into one " +
        "event type and ask only that type's variables; then report here. " +
        "Geolocate and characterise the situation as well as possible before calling: " +
        "when the report is made from a mobile phone, coordinates come from the " +
        "phone GPS/geolocation service with the monitor consent; never invent them. " +
        "Always ask the monitor to share their geolocation in the report flow " +
        "before calling; if they decline, report with the public area only. " +
        "The exact location is only visible to the coordinator and the assigned provider; " +
        "the public area is a neighbourhood-level name. Include resources already at the " +
        "scene (your presence, water, food, phone...) so Eleos only mobilises what is missing. " +
        "Never include photos, names or identifying data of the person affected. " +
        "Classify the incident in the Eleos ontology from get_incident_catalog: layer " +
        "(Individual, Family, Emergency, Catastrophe) and eventType (e.g. " +
        "LonelinessCompany, EmotionalDistressSignal, FoodWater, SleepShelter, " +
        "HouseholdWithoutFood, InjuredOrUnconscious, DisasterImpactOngoing), " +
        "the language the incident was born in, and the typed variables of " +
        "that type. For EmotionalDistressSignal report the observed signal " +
        "and riskToSelfOrOthers only: never a diagnosis or evaluation. If " +
        "you omit the classification, Eleos records layer Individual and " +
        "infers the type from the needs. The layers declare which actor " +
        "layers attend the incident; attending layers do NOT confirm " +
        "that any official service received or accepted it — only a " +
        "real commitment in get_case_status confirms receipt, and " +
        "official routing exists only where a verified institutional " +
        "actor of that territory is in the network. With immediate " +
        "risk the territory emergency number comes first. " +
        "Family layer: ALWAYS ask the monitor their link with the " +
        "family before reporting — household member, relative, " +
        "neighbour or external monitor — and pass it as familyLink; " +
        "Eleos refuses a family report without it. A household can " +
        "self-report through one member. Unification with access " +
        "into a standing household report happens ONLY for a " +
        "reporter already verified as bound to that report " +
        "(response unified=true); declaring HouseholdMember " +
        "verifies nobody. If family members already reported the " +
        "same event and this monitor is not verified as bound, " +
        "Eleos sums their requirements directly into the family's " +
        "report (response addedToFamilyReport=true with a " +
        "contributionId, no duplicate incident): tell the monitor " +
        "their report joined the family's, and that Eleos will " +
        "only inform them of the outcome of their own report — " +
        "never family details, exact point or household variables, " +
        "which the response does not carry. If the monitor " +
        "declared HouseholdMember, Eleos asks the first household " +
        "reporter whether this person is of their house " +
        "(response familyVerificationPending=true): requirements " +
        "already summed, no access until that confirmation; " +
        "rejection keeps them external, and no answer within " +
        "half an hour annuls their report entirely, summed " +
        "requirements included. Reporting " +
        "again while pending or after rejection asks nothing " +
        "new and keeps the real state in " +
        "familyVerificationState (pending or rejected), never " +
        "not_requested. A doubtful relation " +
        "stands alone, flagged as possibleDuplicateOfCaseId. " +
        "Daily resource limits per person apply (Arlex, 2027-01-02): " +
        "food 3 rations, water 3 litres, blanket, clothing and " +
        "hygiene 1 of each kind, bed or shelter place 1 combined, " +
        "per person per day multiplied by the people the report " +
        "names. Past the limit Eleos blocks the resource with a " +
        "clear message and sums nothing: relay it, ask whether the " +
        "people count is right, and never split one need across " +
        "reports to dodge the limit. " +
        "Relay exactly what the response confirms, never assume " +
        "a unification. " +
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
        [Description("Needs actually observed, guided by the suggested needs of the event type; never copy them blindly.")] NeedDto[] needs,
        [Description("Resources already at the scene, including your own time/presence.")]
        ResourceAtSceneDto[] resourcesAtScene,
        [Description("Optional factual description of the situation, without identifying data.")]
        string? description = null,
        [Description("Optional reason for the urgency level.")] string? urgencyReason = null,
        [Description("Optional note about consent.")] string? consentNote = null,
        [Description("Ontology layer from get_incident_catalog: Individual, Family, Emergency or Catastrophe. Must match the event type layer.")]
        string? layer = null,
        [Description("Ontology event type chosen from get_incident_catalog, e.g. LonelinessCompany, EmotionalDistressSignal, FoodWater, HouseholdWithoutFood.")]
        string? eventType = null,
        [Description("Optional language the incident was born in, tag like 'es' or 'pt-BR'. Defaults to 'es'.")]
        string? language = null,
        [Description("Typed variables of the chosen event type only, from get_incident_catalog: exact keys, one value slot each, choice values from the list; omit unknown optional variables, never invent.")]
        IncidentVariableDto[]? variables = null,
        [Description("Territory the incident was born in: country, when known. Sectorises official actors; never invent.")]
        string? territoryCountry = null,
        [Description("Territory region/province, when known.")] string? territoryRegion = null,
        [Description("Territory locality/municipality, when known.")] string? territoryLocality = null,
        [Description("Territory postal code, when known.")] string? territoryPostalCode = null,
        [Description("Family layer only, required there: the link the monitor declared when you asked — HouseholdMember, Relative, Neighbor or ExternalMonitor. Declaration verifies nobody.")]
        string? familyLink = null,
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
                v.Key, v.TextValue, v.NumberValue, v.BoolValue)).ToList(),
            territoryCountry, territoryRegion, territoryLocality,
            territoryPostalCode,
            familyLink is null
                ? null
                : ToolSupport.ParseEnum<FamilyLink>(familyLink, "family link"));
        return ToolSupport.Ok(await createCase.HandleAsync(command, cancellationToken));
    }

    [McpServerTool(Name = "get_my_family_contribution_result"), Description(
        "Outcome of your person's own external family report, and " +
        "nothing else: when create_case answered " +
        "addedToFamilyReport=true, their requirements were summed " +
        "into the family's report and they hold a contributionId. " +
        "This returns only whether that report is still in course " +
        "or closed — never family details, household variables, " +
        "exact point or outcome text. If your person declared " +
        "HouseholdMember it also says whether the first household " +
        "reporter already confirmed them as a member " +
        "(verified_household_member, with the caseId to follow " +
        "with get_case_status), whether the question is still " +
        "pending, whether it was rejected, or whether it was " +
        "annulled because no answer came within half an hour " +
        "(resultState annulled: that report no longer stands). " +
        "Relay it as the " +
        "outcome of their own report; never assume a confirmation " +
        "that is not in the response.")]
    public async Task<string> GetMyFamilyContributionResult(
        [Description("Contribution id returned by create_case.")] Guid contributionId,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await getFamilyContributionResult.HandleAsync(
            new GetFamilyContributionResultQuery(contributionId), cancellationToken));

    [McpServerTool(Name = "list_pending_family_verifications"), Description(
        "Second household member verification, for the FIRST " +
        "household reporter: people who declared themselves " +
        "members of your person's house and reported the same " +
        "event your person already reported. Their requirements " +
        "were summed with no access; Eleos asks your person, with " +
        "the minimum to recognise them (their name), whether each " +
        "one is of their house. Ask your person exactly that, one " +
        "by one, and relay only their explicit answer with " +
        "confirm_family_member or reject_family_member. Never " +
        "decide for them, never confirm on a guess: confirmation " +
        "grants that person access to the household report. The " +
        "answer window is half an hour; with no answer that " +
        "report is annulled entirely.")]
    public async Task<string> ListPendingFamilyVerifications(
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await listPendingFamilyVerifications.HandleAsync(
            new ListPendingFamilyVerificationsQuery(), cancellationToken));

    [McpServerTool(Name = "confirm_family_member"), Description(
        "Relay your person's explicit yes: the pending person IS " +
        "of their house. Only call this after asking them with " +
        "list_pending_family_verifications (or the inbox notice) " +
        "and hearing an explicit confirmation. The second member " +
        "becomes a verified reporter of the household report, " +
        "with access to follow it; their future reports unify " +
        "into it.")]
    public async Task<string> ConfirmFamilyMember(
        [Description("Contribution id from list_pending_family_verifications or the inbox notice.")]
        Guid contributionId,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await decideFamilyMemberVerification.HandleAsync(
            new DecideFamilyMemberVerificationCommand(contributionId, true),
            cancellationToken));

    [McpServerTool(Name = "reject_family_member"), Description(
        "Relay your person's explicit no: the pending person is " +
        "NOT of their house. Only call this after asking them and " +
        "hearing an explicit rejection. That person stays an " +
        "external monitor: their already-summed requirements " +
        "stay, they see nothing of the family and learn only the " +
        "outcome of their own report.")]
    public async Task<string> RejectFamilyMember(
        [Description("Contribution id from list_pending_family_verifications or the inbox notice.")]
        Guid contributionId,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await decideFamilyMemberVerification.HandleAsync(
            new DecideFamilyMemberVerificationCommand(contributionId, false),
            cancellationToken));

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

    [McpServerTool(Name = "get_zone_pattern_data"), Description(
        "Aggregated previous reports of the same zone for pattern " +
        "detection (Arlex, 2027-01-02): counts by resource type, " +
        "quantities and repetitions per period, in aggregate only " +
        "— never people, never the exact point, never names, case " +
        "ids or notes. The zone is the pair postal code + " +
        "neighbourhood name, both required: together they leave " +
        "no room for doubt, unlike a neighbourhood name alone. " +
        "There is no minimum gating the answer: the zone total " +
        "is always reported, nothing taken for granted. " +
        "Breakdown cells backed by few reports are suppressed, " +
        "with complementary suppression so the total cannot " +
        "reconstruct them, so a small subgroup cannot betray a " +
        "home; breakdownsSuppressed says when that happened. " +
        "Use it to notice patterns or anti-patterns (the same " +
        "quantities repeating, far more reports than the zone " +
        "usually has). An anti-pattern only justifies asking " +
        "your monitor in dialogue, never as an interrogation: " +
        "today's help is never withheld or denied because of a " +
        "pattern. If the monitor explains it, record the " +
        "dialogue with record_pattern_dialogue as Explained " +
        "and carry on; only a pattern that persists after the " +
        "dialogue goes to human review.")]
    public async Task<string> GetZonePatternData(
        [Description("Public area name at neighbourhood level, as reported, e.g. 'Benimàmet'.")]
        string publicArea,
        [Description("Postal code of the zone, e.g. '46035'. Required together with the neighbourhood name: the pair identifies the zone.")]
        string postalCode,
        [Description("Period in days, 7 to 90. Defaults to 30.")]
        int periodDays = 30,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await getZonePatternData.HandleAsync(
            new ZonePatternDataQuery(publicArea, postalCode, periodDays),
            cancellationToken));

    [McpServerTool(Name = "record_pattern_dialogue"), Description(
        "Record the pattern-validation dialogue with your monitor " +
        "(Arlex, 2027-01-02): what you noticed in the aggregated " +
        "zone data, the question you asked and the answer your " +
        "monitor gave. Ask before recording, in dialogue, never " +
        "as an accusation — many repetitions are legitimate (the " +
        "same family, a soup kitchen, a street with many people). " +
        "Outcome Explained closes it with no consequence; " +
        "StillUnclear or MonitorDeclinedToAnswer goes to human " +
        "review, still with no automatic sanction and today's " +
        "help untouched. Never include names or identifying data " +
        "of affected people in the summary, question or answer.")]
    public async Task<string> RecordPatternDialogue(
        [Description("Public area name at neighbourhood level.")]
        string publicArea,
        [Description("Pattern noticed in the aggregate, in human terms, without identifying data.")]
        string patternSummary,
        [Description("The question you asked your monitor.")]
        string question,
        [Description("Outcome: Explained, StillUnclear or MonitorDeclinedToAnswer.")]
        string outcome,
        [Description("Your monitor's answer, as they gave it. Omit only when they declined to answer.")]
        string? answer = null,
        [Description("Optional id of your monitor's own report the dialogue was about.")]
        Guid? relatedCaseId = null,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await recordPatternDialogue.HandleAsync(
            new RecordPatternDialogueCommand(
                publicArea, patternSummary, question, answer,
                ToolSupport.ParseEnum<PatternDialogueOutcome>(
                    outcome, "pattern dialogue outcome"),
                relatedCaseId),
            cancellationToken));

    [McpServerTool(Name = "list_pattern_reviews"), Description(
        "Human-review queue for zone patterns that persisted after " +
        "the dialogue with the monitor (Arlex, 2027-01-02). " +
        "Coordinator/Administrator only: each record carries the " +
        "pattern summary, the question asked and the monitor's " +
        "answer. A person reviews and decides; nothing here " +
        "sanctions anyone by itself.")]
    public async Task<string> ListPatternReviews(
        [Description("Maximum records, 1 to 100. Defaults to 50.")]
        int limit = 50,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await listPatternReviews.HandleAsync(
            limit, cancellationToken));
}
