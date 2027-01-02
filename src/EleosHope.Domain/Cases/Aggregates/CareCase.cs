using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.Events;
using EleosHope.Domain.Cases.Ontology;
using EleosHope.Domain.Cases.Services;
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
    private readonly List<HouseholdDeclaration> _householdDeclarations = [];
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
    /// <summary>Optimistic-concurrency token (Copilot PR #83):
    /// every mutation bumps it and EF checks it on save, so a
    /// sweep that loaded the case before a household update
    /// cannot overwrite that update when it annuls; its save
    /// fails, the transaction rolls back, and the next sweep
    /// tick reloads and recomputes.</summary>
    public int Version { get; private set; }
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
    /// <summary>Needs and urgency the household itself declared:
    /// the baseline annulment recomputes from (Copilot PR #83).</summary>
    public IReadOnlyCollection<HouseholdDeclaration> HouseholdDeclarations =>
        _householdDeclarations.AsReadOnly();

    private void Touch() => Version++;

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
        careCase._householdDeclarations.Add(new HouseholdDeclaration(
            Guid.NewGuid(), reportedByActorId, reportedAt,
            type: null, quantity: 0, note: null,
            urgency.Level, urgency.Reason));
        careCase.Raise(new CaseReported(careCase.Id, reportedByActorId, publicLocation.Area));
        return Result.Success(careCase);
    }


    /// <summary>Flags this report as a possible duplicate of an active
    /// family report whose relation was doubtful (Slice 3). The report
    /// stands on its own; nothing is merged on a guess.</summary>
    public void FlagPossibleDuplicateOf(Guid relatedCaseId)
    {
        PossibleDuplicateOfCaseId = relatedCaseId;
        Touch();
    }

    /// <summary>
    /// Unifies another member's report of the same household event into
    /// this case (Slice 3): every need and variable is captured, none
    /// duplicated and none lost. A need already present keeps the
    /// larger quantity (the same household need reported twice is not
    /// two needs) and both notes; a variable already present keeps the
    /// standing value and the conflict is returned for the audit, never
    /// silently overwritten. The incoming reporter stays attached.
    /// </summary>
    public Result<FamilyReportAbsorption> AbsorbFamilyReport(
        Guid reporterActorId, DateTimeOffset reportedAt, int peopleCount,
        Urgency urgency, IReadOnlyList<(NeedType Type, int Quantity, string? Note)> needs,
        IReadOnlyList<(NeedType Type, int Quantity, string? Note)> resourcesAtScene,
        IReadOnlyList<IncidentVariableInput> variables, string? description,
        FamilyLink? link = null)
    {
        // Daily limits (Arlex, 2027-01-02) bind the unified
        // report too, multiplied by the larger people count
        // either member declared. Checked before any mutation:
        // a blocked update leaves the standing report untouched.
        var limitError = ValidateAbsorption(
            needs, Math.Max(PeopleCount, peopleCount),
            revealNumbers: true);
        if (limitError is not null)
            return Result.Failure<FamilyReportAbsorption>(limitError);
        var (addedNeeds, updatedNeeds, _) = AbsorbNeeds(reporterActorId, needs, resourcesAtScene);
        // Household baseline (Copilot PR #83): every verified
        // declaration is recorded, including a need the family
        // declares after a pending contribution created it and
        // an urgency that does not raise the standing level.
        foreach (var need in needs)
            _householdDeclarations.Add(new HouseholdDeclaration(
                Guid.NewGuid(), reporterActorId, reportedAt,
                need.Type, need.Quantity, need.Note?.Trim(),
                urgencyLevel: null, urgencyReason: null));
        _householdDeclarations.Add(new HouseholdDeclaration(
            Guid.NewGuid(), reporterActorId, reportedAt,
            type: null, quantity: 0, note: null,
            urgency.Level, urgency.Reason));
        Touch();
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
        return Result.Success(new FamilyReportAbsorption(
            addedNeeds, updatedNeeds, addedVariables, conflicts));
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
    public Result<(ExternalFamilyContribution Contribution,
        FamilyReportAbsorption Absorption, bool VerificationRequested)>
        AbsorbExternalRequirements(
            Guid actorId, FamilyLink link, DateTimeOffset reportedAt,
            Urgency urgency,
            IReadOnlyList<(NeedType Type, int Quantity, string? Note)> needs,
            IReadOnlyList<(NeedType Type, int Quantity, string? Note)> resourcesAtScene)
    {
        // Daily limits (Arlex, 2027-01-02) bind what an outsider
        // sums in, multiplied by the household's own people
        // count — never by a count the outsider declares. The
        // blocking message reveals no household figure: not its
        // size, not what it already holds. Checked before the
        // contribution or the verification question exists, so
        // a blocked report asks nothing and sums nothing.
        var limitError = ValidateAbsorption(
            needs, PeopleCount, revealNumbers: false);
        if (limitError is not null)
            return Result.Failure<(ExternalFamilyContribution,
                FamilyReportAbsorption, bool)>(limitError);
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
        // outcome of their own report. An annulled contribution
        // is not reused: that report ended, and a fresh report
        // asks anew.
        var standing = link == FamilyLink.HouseholdMember
            ? _externalContributions.FirstOrDefault(c =>
                c.ActorId == actorId
                && c.VerificationStatus is
                    FamilyMemberVerificationStatus.Pending
                    or FamilyMemberVerificationStatus.Rejected)
            : null;
        var contribution = standing ?? new ExternalFamilyContribution(
            Guid.NewGuid(), actorId, link, reportedAt);
        var verificationRequested = false;
        if (standing is null)
        {
            if (link == FamilyLink.HouseholdMember
                && !IsReporter(actorId)
                && FirstReporterDeclaredHouseholdMember())
            {
                contribution.RequestVerification(reportedAt);
                verificationRequested = true;
            }
            _externalContributions.Add(contribution);
        }
        // Effects are recorded as they land (Arlex, 2027-01-01):
        // if the verification question goes unanswered for half
        // an hour, the report is annulled entirely and exactly
        // these summed requirements are reverted.
        var (addedNeeds, updatedNeeds, effects) = AbsorbNeeds(
            actorId, needs, resourcesAtScene, recordEffects: true);
        contribution.RecordEffects(effects);
        // Every declared urgency is recorded, not only raises
        // (Copilot PR #83): annulment recomputes the level from
        // the household baseline plus surviving declarations.
        contribution.RecordDeclaredUrgency(
            Urgency.Level, Urgency.Reason, urgency.Level);
        if (urgency.Level > Urgency.Level)
            Urgency = urgency;
        Touch();
        return Result.Success((contribution, new FamilyReportAbsorption(
            addedNeeds, updatedNeeds, 0, []), verificationRequested));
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
        Touch();
        if (confirmed && !IsReporter(contribution.ActorId))
            _reporters.Add(new CaseReporter(
                Guid.NewGuid(), contribution.ActorId, now,
                FamilyLink.HouseholdMember));
        return Result.Success(contribution);
    }

    /// <summary>
    /// Annuls a second member's report whose verification went
    /// unanswered for half an hour (Arlex, 2027-01-01): the
    /// report is annulled entirely, including the requirements
    /// it had already summed into the household report. Each
    /// standing report is recomputed from the household
    /// baseline plus the contributions that still stand
    /// (Copilot PR #83) — quantity, note segments and urgency
    /// alike; a resource at scene it declared is withdrawn. A need already
    /// covered stays as history of help delivered; annulling a
    /// report does not erase that. Contributions summed before
    /// effects were recorded carry none, so only their state is
    /// annulled — the previous quantities are unrecoverable and
    /// are never invented. No access was ever granted, and none
    /// is granted here.
    /// </summary>
    public Result<FamilyVerificationAnnulment>
        AnnulPendingFamilyVerification(
            Guid contributionId, DateTimeOffset now)
    {
        var contribution = Contribution(contributionId);
        if (contribution is null)
            return Result.Failure<FamilyVerificationAnnulment>(new Error(
                "family_verification.not_found",
                "No family contribution with that id on this report."));
        if (!contribution.AnnulVerification(now))
            return Result.Failure<FamilyVerificationAnnulment>(new Error(
                "family_verification.not_pending",
                "This verification is not pending: it was never " +
                "requested or was already decided."));

        // Recompute, never restore snapshots (Copilot PR #83):
        // the standing quantity, note and urgency are rebuilt
        // from the household baseline plus the contributions
        // that still stand. A snapshot taken when this
        // contribution landed includes other contributions'
        // raises, so restoring snapshots in the wrong order
        // resurrects annulled quantities; and a household need
        // declared after this contribution created it has no
        // snapshot and must never be deleted.
        var removedNeeds = 0; var revertedNeeds = 0;
        var withdrawnResources = 0;
        var surviving = _externalContributions
            .Where(c => c.Id != contribution.Id
                && c.VerificationStatus
                    != FamilyMemberVerificationStatus.Annulled)
            .OrderBy(c => c.ReportedAt)
            .ToList();
        var survivingEffects = surviving
            .SelectMany(c => c.Effects).ToList();
        var hasBaseline = _householdDeclarations.Count > 0;
        foreach (var group in contribution.Effects
                     .Where(e => e.NeedId is not null)
                     .GroupBy(e => e.NeedId!.Value))
        {
            var need = _needs.FirstOrDefault(n => n.Id == group.Key);
            if (need is null || need.IsCovered)
                continue;
            var household = _householdDeclarations
                .Where(d => d.Type == need.Type).ToList();
            // Legacy cases summed before the baseline existed:
            // the earliest quantity that stood before any
            // contribution touched the need is the only
            // recoverable household quantity; never invented
            // beyond it.
            var baselineQuantity = household.Count > 0
                ? household.Max(d => d.Quantity)
                : hasBaseline
                    ? 0
                    : _externalContributions
                        .SelectMany(c => c.Effects)
                        .Where(e => e.NeedId == need.Id
                            && e.PreviousQuantity is not null)
                        .Select(e => e.PreviousQuantity!.Value)
                        .DefaultIfEmpty(0).Min();
            var survivingQuantity = survivingEffects
                .Where(e => e.NeedId == need.Id)
                .Select(e => e.DeclaredQuantity)
                .DefaultIfEmpty(0).Max();
            var targetQuantity = Math.Max(
                baselineQuantity, survivingQuantity);
            // Notes rebuild from declarations that still stand:
            // a note another contribution also declared survives
            // this annulment, and stays removable if that
            // contribution is annulled later.
            var noteSegments = household
                .Select(d => d.Note)
                .Concat(survivingEffects
                    .Where(e => e.NeedId == need.Id)
                    .Select(e => e.DeclaredNote))
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => n!.Trim())
                .Distinct()
                .ToList();
            if (!hasBaseline)
            {
                // Legacy note: keep standing segments this
                // contribution did not solely declare.
                var annulledOnly = group
                    .Where(e => e.NoteAdded
                        && !string.IsNullOrWhiteSpace(e.DeclaredNote))
                    .Select(e => e.DeclaredNote!.Trim())
                    .Where(n => !survivingEffects.Any(e =>
                        e.NeedId == need.Id
                        && e.DeclaredNote?.Trim() == n))
                    .ToHashSet();
                noteSegments = (need.Note ?? "")
                    .Split(" | ", StringSplitOptions.RemoveEmptyEntries)
                    .Where(segment => !annulledOnly.Contains(segment))
                    .ToList();
            }
            var targetNote = noteSegments.Count == 0
                ? null : string.Join(" | ", noteSegments);
            if (targetQuantity == 0)
            {
                _needs.Remove(need);
                removedNeeds++;
            }
            else
            {
                if (need.Quantity != targetQuantity
                    || need.Note != targetNote)
                    revertedNeeds++;
                need.Restore(targetQuantity, targetNote);
            }
        }
        foreach (var resourceId in contribution.Effects
                     .Where(e => e.ResourceAtSceneId is not null)
                     .Select(e => e.ResourceAtSceneId!.Value)
                     .Distinct())
        {
            var resource = _resourcesAtScene
                .FirstOrDefault(r => r.Id == resourceId);
            if (resource is not null && _resourcesAtScene.Remove(resource))
                withdrawnResources++;
        }
        // Urgency recomputes the same way: household baseline
        // plus surviving declared levels, whichever is highest.
        var householdUrgency = _householdDeclarations
            .Where(d => d.UrgencyLevel is not null)
            .OrderByDescending(d => d.UrgencyLevel)
            .FirstOrDefault();
        var survivingUrgency = surviving
            .Where(c => c.ContributedUrgencyLevel is not null)
            .Select(c => c.ContributedUrgencyLevel!.Value)
            .DefaultIfEmpty()
            .Max();
        if (householdUrgency is not null || survivingUrgency != default)
        {
            var baselineLevel = householdUrgency?.UrgencyLevel
                ?? UrgencyLevel.Low;
            var targetLevel = baselineLevel > survivingUrgency
                ? baselineLevel : survivingUrgency;
            Urgency = Urgency.Of(targetLevel,
                targetLevel == baselineLevel
                    ? householdUrgency?.UrgencyReason
                    : Urgency.Reason);
        }
        else if (contribution.UrgencyBeforeContribution is { } previousLevel)
        {
            // Legacy contribution with no baseline recorded.
            Urgency = Urgency.Of(previousLevel,
                contribution.UrgencyReasonBeforeContribution);
        }
        Touch();
        return Result.Success(new FamilyVerificationAnnulment(
            contribution, removedNeeds, revertedNeeds,
            withdrawnResources));
    }

    /// <summary>
    /// Daily-limit check for needs about to be absorbed
    /// (Arlex, 2027-01-02), simulated exactly as
    /// <see cref="AbsorbNeeds"/> would land them — an uncovered
    /// need of the same type keeps the larger quantity, a
    /// covered or absent one is created whole — against the
    /// standing group total, covered needs included: help
    /// already received today counts towards today's limit.
    /// Returns the blocking error, or null when it stands.
    /// </summary>
    private Error? ValidateAbsorption(
        IReadOnlyList<(NeedType Type, int Quantity, string? Note)> needs,
        int peopleCount, bool revealNumbers)
    {
        foreach (var need in needs)
            if (need.Quantity < 1)
                return new Error("case.need_quantity",
                    "Quantity must be at least 1.");
        var simulated = _needs
            .Select(n => (n.Type, n.Quantity, n.IsCovered)).ToList();
        foreach (var need in needs)
        {
            var index = simulated.FindIndex(
                n => n.Type == need.Type && !n.IsCovered);
            if (index < 0)
                simulated.Add((need.Type, need.Quantity, false));
            else if (need.Quantity > simulated[index].Quantity)
                simulated[index] = (need.Type, need.Quantity, false);
        }
        // Only groups this absorption touches are judged: a
        // legacy need already over today's limit must not block
        // an unrelated requirement from joining the report.
        var touched = needs
            .Select(n => ResourceDailyLimits.ForNeed(n.Type)?.Group)
            .Where(g => g is not null).ToHashSet();
        foreach (var group in simulated
                     .Select(n => (Limit: ResourceDailyLimits.ForNeed(n.Type),
                         n.Quantity))
                     .Where(x => x.Limit is not null
                         && touched.Contains(x.Limit.Group))
                     .GroupBy(x => x.Limit!.Group))
        {
            var error = ResourceDailyLimits.Check(
                group.First().Limit!, peopleCount,
                group.Sum(x => x.Quantity), revealNumbers);
            if (error is not null)
                return error;
        }
        return null;
    }

    private (int AddedNeeds, int UpdatedNeeds,
        List<ExternalContributionEffect> Effects) AbsorbNeeds(
        Guid actorId,
        IReadOnlyList<(NeedType Type, int Quantity, string? Note)> needs,
        IReadOnlyList<(NeedType Type, int Quantity, string? Note)> resourcesAtScene,
        bool recordEffects = false)
    {
        var addedNeeds = 0; var updatedNeeds = 0;
        var effects = new List<ExternalContributionEffect>();
        foreach (var need in needs)
        {
            var existing = _needs.FirstOrDefault(n => n.Type == need.Type && !n.IsCovered);
            if (existing is null)
            {
                var created = new CaseNeed(
                    Guid.NewGuid(), need.Type, need.Quantity, need.Note);
                _needs.Add(created);
                addedNeeds++;
                if (recordEffects)
                    effects.Add(new ExternalContributionEffect(
                        Guid.NewGuid(), created.Id, need.Type,
                        need.Quantity, need.Note?.Trim(),
                        createdNeed: true, previousQuantity: null,
                        noteAdded: !string.IsNullOrWhiteSpace(need.Note),
                        resourceAtSceneId: null));
            }
            else
            {
                var previousQuantity = existing.Quantity;
                var noteAdded = !string.IsNullOrWhiteSpace(need.Note)
                    && !(existing.Note?.Contains(
                        need.Note.Trim(), StringComparison.Ordinal)
                        ?? false);
                if (existing.Absorb(need.Quantity, need.Note))
                    updatedNeeds++;
                if (recordEffects)
                    effects.Add(new ExternalContributionEffect(
                        Guid.NewGuid(), existing.Id, need.Type,
                        need.Quantity, need.Note?.Trim(),
                        createdNeed: false, previousQuantity,
                        noteAdded, resourceAtSceneId: null));
            }
        }
        foreach (var resource in resourcesAtScene)
        {
            if (!_resourcesAtScene.Any(r => r.ProviderActorId == actorId
                    && r.Type == resource.Type))
            {
                var declared = new ResourceAtScene(
                    Guid.NewGuid(), actorId, resource.Type,
                    resource.Quantity, resource.Note);
                _resourcesAtScene.Add(declared);
                if (recordEffects)
                    effects.Add(new ExternalContributionEffect(
                        Guid.NewGuid(), needId: null, resource.Type,
                        resource.Quantity, resource.Note?.Trim(),
                        createdNeed: false, previousQuantity: null,
                        noteAdded: false, declared.Id));
            }
        }
        return (addedNeeds, updatedNeeds, effects);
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
        Touch();
        return Result.Success();
    }

    public Result AddNeed(NeedType type, int quantity, string? note = null)
    {
        if (quantity < 1)
            return Result.Failure(new Error("case.need_quantity", "Quantity must be at least 1."));
        // Daily limit per person (Arlex, 2027-01-02): the
        // standing group total, covered needs included, plus
        // this quantity must fit the people this report names.
        if (ResourceDailyLimits.ForNeed(type) is { } limit)
        {
            var standing = _needs
                .Where(n => ResourceDailyLimits.ForNeed(n.Type)?.Group
                    == limit.Group)
                .Sum(n => n.Quantity);
            var error = ResourceDailyLimits.Check(
                limit, PeopleCount, standing + quantity,
                revealNumbers: true);
            if (error is not null)
                return Result.Failure(error);
        }
        _needs.Add(new CaseNeed(Guid.NewGuid(), type, quantity, note));
        _householdDeclarations.Add(new HouseholdDeclaration(
            Guid.NewGuid(), ReportedByActorId, ReportedAt,
            type, quantity, note?.Trim(),
            urgencyLevel: null, urgencyReason: null));
        Touch();
        return Result.Success();
    }

    public Result AddResourceAtScene(Guid providerActorId, NeedType type, int quantity, string? note = null)
    {
        if (quantity < 1)
            return Result.Failure(new Error("case.resource_quantity", "Quantity must be at least 1."));
        _resourcesAtScene.Add(new ResourceAtScene(Guid.NewGuid(), providerActorId, type, quantity, note));
        Touch();
        return Result.Success();
    }

    /// <summary>Needs not yet covered by resources at scene or commitments.</summary>
    public IReadOnlyCollection<CaseNeed> RemainingNeeds() =>
        _needs.Where(need => !need.IsCovered
            && _resourcesAtScene.Where(r => r.Type == need.Type).Sum(r => r.Quantity) < need.Quantity)
            .ToList().AsReadOnly();

    public void UpdateConsent(Consent consent)
    {
        Consent = consent;
        Touch();
    }

    public Result Escalate(string reason)
    {
        if (Status == CaseStatus.Closed)
            return Result.Failure(new Error("case.closed", "A closed case cannot be escalated."));
        if (string.IsNullOrWhiteSpace(reason))
            return Result.Failure(new Error("case.escalation_reason", "Escalation reason is required."));
        Status = CaseStatus.Escalated;
        Touch();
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
        Touch();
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

/// <summary>What an annulment reverted, for the audit: needs the
/// annulled report had created and were removed, needs it had
/// raised and were restored, and resources at scene withdrawn.</summary>
public sealed record FamilyVerificationAnnulment(
    ExternalFamilyContribution Contribution,
    int RemovedNeeds, int RevertedNeeds, int WithdrawnResources);
