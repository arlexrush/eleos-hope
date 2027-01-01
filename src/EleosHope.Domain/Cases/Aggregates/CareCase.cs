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
    IReadOnlyList<IncidentLayer> AttendingLayers,
    // Territory the incident was born in (Slice 4): zone-level data
    // that sectorises official actors; never a street address.
    string? TerritoryCountry = null,
    string? TerritoryRegion = null,
    string? TerritoryLocality = null,
    string? TerritoryPostalCode = null);

public sealed class CareCase : AggregateRoot<Guid>
{
    private readonly List<Observation> _observations = [];
    private readonly List<CaseNeed> _needs = [];
    private readonly List<ResourceAtScene> _resourcesAtScene = [];
    private readonly List<IncidentVariable> _variables = [];
    private readonly List<CaseReporter> _reporters = [];
    private readonly List<ExternalFamilyContribution> _externalContributions = [];
    private Territory? _territory = Territory.Empty;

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
        string language,
        Territory? territory = null) : base(id)
    {
        Layer = layer;
        EventType = eventType;
        Language = language;
        _territory = territory ?? Territory.Empty;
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
    /// <summary>Territory the incident was born in (Slice 4):
    /// country/region/locality/postal code as data, so official
    /// actors are sectorised by geographic competence. Empty when
    /// the report did not name it; never invented.</summary>
    public Territory Territory => _territory ?? Territory.Empty;
    /// <summary>Set when this report may duplicate an active family
    /// report but the relation was doubtful (Slice 3): nothing was
    /// merged and a human can follow up. Never set on a unified case.</summary>
    public Guid? PossibleDuplicateOfCaseId { get; private set; }
    public string? Outcome { get; private set; }
    public string? ClosureReason { get; private set; }

    public IReadOnlyCollection<Observation> Observations => _observations.AsReadOnly();
    public IReadOnlyCollection<CaseNeed> Needs => _needs.AsReadOnly();
    public IReadOnlyCollection<ResourceAtScene> ResourcesAtScene => _resourcesAtScene.AsReadOnly();
    public IReadOnlyCollection<IncidentVariable> Variables => _variables.AsReadOnly();
    /// <summary>Everyone who reported this incident; several members
    /// of one household after a unification (Slice 3).</summary>
    public IReadOnlyCollection<CaseReporter> Reporters => _reporters.AsReadOnly();
    /// <summary>External monitors whose requirements were summed into
    /// this family report (Arlex, 2027-01-01). Contributors are not
    /// reporters: no case access, no exact point, no household
    /// variables — only the outcome of their own report.</summary>
    public IReadOnlyCollection<ExternalFamilyContribution> ExternalContributions =>
        _externalContributions.AsReadOnly();

    /// <summary>The contribution with this id, when it belongs to
    /// this case; the outcome query checks its owner separately.</summary>
    public ExternalFamilyContribution? Contribution(Guid contributionId) =>
        _externalContributions.FirstOrDefault(c => c.Id == contributionId);

    /// <summary>True for the first reporter and for every member whose
    /// report was unified into this case.</summary>
    public bool IsReporter(Guid actorId) =>
        ReportedByActorId == actorId || _reporters.Any(r => r.ActorId == actorId);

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

    /// <summary>
    /// Immediate risk (ontology Slice 4): the official referral of
    /// the territory comes first and is never delayed by questions,
    /// waves or Eleos paperwork; Eleos accompanies and never
    /// replaces the official service. True for a person injured or
    /// unconscious, a minor/dependent at risk, a mental-health or
    /// emotional crisis carrying its risk flag, and any emergency
    /// reported as critical.
    /// </summary>
    public bool RequiresImmediateOfficialReferral()
    {
        if (EventType is IncidentEventType.InjuredOrUnconscious
            or IncidentEventType.MinorOrDependentAtRisk)
            return true;
        if (EventType == IncidentEventType.MentalHealthCrisisWithRisk
            && _variables.Any(v => v.Key == "immediateRisk" && v.BoolValue == true))
            return true;
        if (EventType == IncidentEventType.EmotionalDistressSignal
            && _variables.Any(v => v.Key == "riskToSelfOrOthers" && v.BoolValue == true))
            return true;
        // Catastrophe in course (Slice 5): a critical impact or
        // armed-conflict report puts the territory emergency
        // service first too; prevention, post-impact and
        // reconstruction coordinate inside the network without
        // that immediate referral.
        return Urgency.Level == UrgencyLevel.Critical
            && (Layer == IncidentLayer.Emergency
                || EventType is IncidentEventType.DisasterImpactOngoing
                    or IncidentEventType.ArmedConflictCollectiveViolence);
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
        IReadOnlyList<IncidentVariableInput>? variables = null,
        Territory? territory = null,
        FamilyLink? familyLink = null)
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
            definition.Layer, type, normalizedLanguage, territory);
        careCase._variables.AddRange(validated.Value);
        careCase._reporters.Add(new CaseReporter(
            Guid.NewGuid(), reportedByActorId, reportedAt,
            definition.Layer == IncidentLayer.Family ? familyLink : null));
        careCase.Raise(new CaseReported(careCase.Id, reportedByActorId, publicLocation.Area));
        return Result.Success(careCase);
    }


    /// <summary>Flags this report as a possible duplicate of an active
    /// family report whose relation was doubtful (Slice 3). The report
    /// stands on its own; nothing is merged on a guess.</summary>
    public void FlagPossibleDuplicateOf(Guid relatedCaseId) =>
        PossibleDuplicateOfCaseId = relatedCaseId;

    /// <summary>
    /// Unifies another member's report of the same household event into
    /// this case (Slice 3): every need and variable is captured, none
    /// duplicated and none lost. A need already present keeps the
    /// larger quantity (the same household need reported twice is not
    /// two needs) and both notes; a variable already present keeps the
    /// standing value and the conflict is returned for the audit, never
    /// silently overwritten. The incoming reporter stays attached.
    /// </summary>
    public FamilyReportAbsorption AbsorbFamilyReport(
        Guid reporterActorId, DateTimeOffset reportedAt, int peopleCount,
        Urgency urgency, IReadOnlyList<(NeedType Type, int Quantity, string? Note)> needs,
        IReadOnlyList<(NeedType Type, int Quantity, string? Note)> resourcesAtScene,
        IReadOnlyList<IncidentVariableInput> variables, string? description,
        FamilyLink? link = null)
    {
        var (addedNeeds, updatedNeeds) = AbsorbNeeds(reporterActorId, needs, resourcesAtScene);
        var addedVariables = 0; var conflicts = new List<string>();
        foreach (var input in variables)
        {
            var existing = _variables.FirstOrDefault(v => v.Key == input.Key);
            if (existing is null)
            {
                var definition = IncidentCatalog.Of(EventType).Variables
                    .FirstOrDefault(v => v.Key == input.Key);
                if (definition is null) { conflicts.Add(input.Key); continue; }
                _variables.Add(new IncidentVariable(Guid.NewGuid(), input.Key,
                    definition.Kind, input.TextValue?.Trim(),
                    input.NumberValue, input.BoolValue));
                addedVariables++;
            }
            else if (!SameValue(existing, input))
                conflicts.Add(input.Key);
        }
        if (peopleCount > PeopleCount) PeopleCount = peopleCount;
        if (urgency.Level > Urgency.Level) Urgency = urgency;
        if (!IsReporter(reporterActorId))
            _reporters.Add(new CaseReporter(
                Guid.NewGuid(), reporterActorId, reportedAt, link));
        if (!string.IsNullOrWhiteSpace(description))
            _observations.Add(new Observation(
                Guid.NewGuid(), reporterActorId, reportedAt, description.Trim()));
        return new FamilyReportAbsorption(
            addedNeeds, updatedNeeds, addedVariables, conflicts);
    }

    /// <summary>
    /// Sums an external monitor's requirements into this family
    /// report (Arlex, 2027-01-01): the family already reported the
    /// same event, so Eleos adds what the monitor observed instead
    /// of opening a duplicate incident. Only requirements travel —
    /// needs and resources at scene, urgency raised when higher.
    /// Household variables, people count and description do not:
    /// an unverified outsider must not rewrite the household's own
    /// data. The contributor is recorded as a contribution, never
    /// as a reporter, so no access to the case, its exact point or
    /// its variables is granted; they may only ask for the outcome
    /// of their own report by contribution id.
    /// </summary>
    public (ExternalFamilyContribution Contribution,
        FamilyReportAbsorption Absorption, bool VerificationRequested)
        AbsorbExternalRequirements(
            Guid actorId, FamilyLink link, DateTimeOffset reportedAt,
            Urgency urgency,
            IReadOnlyList<(NeedType Type, int Quantity, string? Note)> needs,
            IReadOnlyList<(NeedType Type, int Quantity, string? Note)> resourcesAtScene)
    {
        var (addedNeeds, updatedNeeds) = AbsorbNeeds(actorId, needs, resourcesAtScene);
        if (urgency.Level > Urgency.Level) Urgency = urgency;
        // Second household member (Arlex, 2027-01-01, option 2):
        // requirements sum at once with no access, and the first
        // household reporter is asked whether this person is of
        // their house. The question exists only when the
        // contributor declared HouseholdMember AND the standing
        // report was opened by someone who also declared
        // HouseholdMember — a neighbour who reported first is
        // never asked to vouch for the family, and a declared
        // relative, neighbour or external monitor is never put to
        // the question. One question per person per report: a
        // repeat report while pending asks nothing new, and a
        // rejected person is not asked about again. The repeat
        // report reuses that same contribution (Copilot PR #80):
        // a fresh NotRequested record would shadow the pending or
        // rejected verification, and the contributor would be
        // told not_requested, losing the real state and the
        // outcome of their own report.
        var standing = link == FamilyLink.HouseholdMember
            ? _externalContributions.FirstOrDefault(c =>
                c.ActorId == actorId
                && c.VerificationStatus is
                    FamilyMemberVerificationStatus.Pending
                    or FamilyMemberVerificationStatus.Rejected)
            : null;
        if (standing is not null)
            return (standing, new FamilyReportAbsorption(
                addedNeeds, updatedNeeds, 0, []), false);
        var contribution = new ExternalFamilyContribution(
            Guid.NewGuid(), actorId, link, reportedAt);
        var verificationRequested = false;
        if (link == FamilyLink.HouseholdMember
            && !IsReporter(actorId)
            && FirstReporterDeclaredHouseholdMember())
        {
            contribution.RequestVerification(reportedAt);
            verificationRequested = true;
        }
        _externalContributions.Add(contribution);
        return (contribution, new FamilyReportAbsorption(
            addedNeeds, updatedNeeds, 0, []), verificationRequested);
    }

    /// <summary>Contributions waiting for the first household
    /// reporter's confirmation (Arlex, 2027-01-01).</summary>
    public IReadOnlyCollection<ExternalFamilyContribution>
        PendingFamilyVerifications =>
        _externalContributions
            .Where(c => c.VerificationStatus
                == FamilyMemberVerificationStatus.Pending)
            .ToList().AsReadOnly();

    private bool FirstReporterDeclaredHouseholdMember() =>
        _reporters
            .Where(r => r.ActorId == ReportedByActorId)
            .OrderBy(r => r.ReportedAt)
            .FirstOrDefault()?.Link == FamilyLink.HouseholdMember;

    /// <summary>
    /// The first household reporter answers whether the pending
    /// contributor is of their house (Arlex, 2027-01-01, option
    /// 2). Confirmation verifies the second member: they become a
    /// reporter of this household report, with the same access as
    /// any member who reported it, and their future reports
    /// unify into it. Rejection leaves them external forever for
    /// this report. Only the first reporter may decide — the
    /// handler enforces who is asking; the aggregate enforces
    /// that the question was pending and is decided once.
    /// </summary>
    public Result<ExternalFamilyContribution> DecideFamilyMemberVerification(
        Guid contributionId, bool confirmed, DateTimeOffset now)
    {
        var contribution = Contribution(contributionId);
        if (contribution is null)
            return Result.Failure<ExternalFamilyContribution>(new Error(
                "family_verification.not_found",
                "No family contribution with that id on this report."));
        if (contribution.VerificationStatus
            != FamilyMemberVerificationStatus.Pending)
            return Result.Failure<ExternalFamilyContribution>(new Error(
                "family_verification.not_pending",
                "This verification is not pending: it was never " +
                "requested or was already decided."));
        contribution.DecideVerification(confirmed, ReportedByActorId, now);
        if (confirmed && !IsReporter(contribution.ActorId))
            _reporters.Add(new CaseReporter(
                Guid.NewGuid(), contribution.ActorId, now,
                FamilyLink.HouseholdMember));
        return Result.Success(contribution);
    }

    private (int AddedNeeds, int UpdatedNeeds) AbsorbNeeds(
        Guid actorId,
        IReadOnlyList<(NeedType Type, int Quantity, string? Note)> needs,
        IReadOnlyList<(NeedType Type, int Quantity, string? Note)> resourcesAtScene)
    {
        var addedNeeds = 0; var updatedNeeds = 0;
        foreach (var need in needs)
        {
            var existing = _needs.FirstOrDefault(n => n.Type == need.Type && !n.IsCovered);
            if (existing is null)
            {
                _needs.Add(new CaseNeed(Guid.NewGuid(), need.Type, need.Quantity, need.Note));
                addedNeeds++;
            }
            else if (existing.Absorb(need.Quantity, need.Note))
                updatedNeeds++;
        }
        foreach (var resource in resourcesAtScene)
        {
            if (!_resourcesAtScene.Any(r => r.ProviderActorId == actorId
                    && r.Type == resource.Type))
                _resourcesAtScene.Add(new ResourceAtScene(
                    Guid.NewGuid(), actorId, resource.Type,
                    resource.Quantity, resource.Note));
        }
        return (addedNeeds, updatedNeeds);
    }

    private static bool SameValue(IncidentVariable existing, IncidentVariableInput input) =>
        string.Equals(existing.TextValue, input.TextValue?.Trim(), StringComparison.Ordinal)
        && existing.NumberValue == input.NumberValue
        && existing.BoolValue == input.BoolValue;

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
            Language, AttendingLayers(),
            Territory.Country, Territory.Region,
            Territory.Locality, Territory.PostalCode);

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

/// <summary>What a unification absorbed, for the audit and the
/// logistics confirmation. Conflicting variable keys kept the
/// standing value; nothing was overwritten in silence.</summary>
public sealed record FamilyReportAbsorption(
    int AddedNeeds, int UpdatedNeeds, int AddedVariables,
    IReadOnlyList<string> ConflictingVariableKeys);
