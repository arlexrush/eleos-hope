using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.Ontology;
using EleosHope.Domain.Audit.Aggregates;
using EleosHope.Domain.Audit.Enums;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Application.Features.Cases;

public sealed record NeedInput(NeedType Type, int Quantity, string? Note = null);

public sealed record ResourceAtSceneInput(NeedType Type, int Quantity, string? Note = null);

public sealed record CreateCaseCommand(
    double Latitude,
    double Longitude,
    string PublicArea,
    int PeopleCount,
    UrgencyLevel Urgency,
    ConsentStatus Consent,
    IReadOnlyList<NeedInput> Needs,
    IReadOnlyList<ResourceAtSceneInput> ResourcesAtScene,
    string? Description = null,
    string? UrgencyReason = null,
    string? ConsentNote = null,
    // Ontology classification (Slice 1, 2026-12-31), all optional so
    // existing agents keep working: without them the incident is
    // layer Individual, typed by inference from its needs, in
    // Spanish. With them, the server validates layer against type
    // and every typed variable against the catalog.
    IncidentLayer? Layer = null,
    IncidentEventType? EventType = null,
    string? Language = null,
    IReadOnlyList<IncidentVariableInput>? Variables = null,
    // Territory the incident was born in (Slice 4), all optional:
    // it sectorises official actors by geographic competence.
    // Unknown stays unknown; never invent it.
    string? TerritoryCountry = null,
    string? TerritoryRegion = null,
    string? TerritoryLocality = null,
    string? TerritoryPostalCode = null);

/// <summary>
/// Case id, public view and the logistics confirmation the agent relays
/// to its person; the exact location never leaves the server here.
/// </summary>
public sealed record CreateCaseResponse(
    Guid CaseId,
    PublicCaseView PublicView,
    IReadOnlyList<NeedInput> RemainingNeeds,
    LogisticsConfirmation Logistics,
    // Typed variables as stored, so the agent can confirm to its
    // person exactly what Eleos captured (anti-simulation).
    IReadOnlyList<IncidentVariableInput> Variables,
    // Family unification (Slice 3): true when this report was unified
    // into the standing household report (CaseId is that report, no
    // second case exists); PossibleDuplicateOfCaseId is set when the
    // relation was doubtful and nothing was merged.
    bool Unified = false,
    Guid? PossibleDuplicateOfCaseId = null,
    // Immediate official referral (Slice 4): true when the territory
    // emergency service comes first, before any Eleos wave. The
    // guidance is the first next step, never buried.
    bool OfficialReferralRequired = false,
    string? OfficialReferralGuidance = null);

public sealed class CreateCaseHandler(
    ICareCaseRepository cases,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    IClock clock,
    ICurrentActor current,
    ICaseUnificationAuditLog? unificationAudit = null)
{
    // Serializes family matching + absorption in-process so two
    // concurrent reports cannot both miss the standing case or race
    // its updates (Copilot review, PR #64). The database unique
    // constraints remain the cross-instance backstop.
    private static readonly SemaphoreSlim FamilyGate = new(1, 1);

    public async Task<Result<CreateCaseResponse>> HandleAsync(
        CreateCaseCommand command, CancellationToken cancellationToken = default)
    {
        if (command.Layer != IncidentLayer.Family)
            return await HandleCoreAsync(command, cancellationToken);
        await FamilyGate.WaitAsync(cancellationToken);
        try
        {
            return await HandleCoreAsync(command, cancellationToken);
        }
        finally
        {
            FamilyGate.Release();
        }
    }

    private async Task<Result<CreateCaseResponse>> HandleCoreAsync(
        CreateCaseCommand command, CancellationToken cancellationToken)
    {
        var authorized = Authorization.Require(current, Scopes.CasesReport,
            ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<CreateCaseResponse>(authorized.Error);

        var exactLocation = GeoPoint.Create(command.Latitude, command.Longitude);
        if (exactLocation.IsFailure)
            return Result.Failure<CreateCaseResponse>(exactLocation.Error);

        var publicLocation = PublicLocation.Create(command.PublicArea);
        if (publicLocation.IsFailure)
            return Result.Failure<CreateCaseResponse>(publicLocation.Error);

        var consent = command.Consent switch
        {
            ConsentStatus.Granted => Consent.Granted(command.ConsentNote),
            ConsentStatus.Refused => Consent.Refused(command.ConsentNote),
            _ => Consent.Unknown(),
        };

        var territory = Territory.Create(
            command.TerritoryCountry, command.TerritoryRegion,
            command.TerritoryLocality, command.TerritoryPostalCode);
        if (territory.IsFailure)
            return Result.Failure<CreateCaseResponse>(territory.Error);

        var now = clock.UtcNow;
        var eventType = command.EventType
            ?? IncidentCatalog.InferFromNeeds(command.Needs.Select(n => n.Type));
        var reported = CareCase.Report(
            current.ActorId, exactLocation.Value, publicLocation.Value, command.PeopleCount,
            Urgency.Of(command.Urgency, command.UrgencyReason), consent, now,
            eventType, command.Layer, command.Language, command.Variables,
            territory.Value);
        if (reported.IsFailure)
            return Result.Failure<CreateCaseResponse>(reported.Error);

        var careCase = reported.Value;

        // Family self-report unification (Slice 3, Arlex 2026-12-31):
        // several members may report the same household event, each
        // naming different needs. The server looks for relations; a
        // strong match unifies into the standing report instead of
        // creating a duplicate, a doubtful one merges nothing and is
        // flagged. The incoming report is validated first (above), so
        // nothing unvalidated ever enters the standing case.
        var match = FamilyReportUnification.Match(
            careCase.Layer == IncidentLayer.Family
                ? await cases.ListActiveAsync(cancellationToken)
                : [],
            careCase.Layer, careCase.EventType, careCase.PublicLocation.Area,
            command.Latitude, command.Longitude, command.Variables, now,
            current.ActorId);
        if (match is { Relation: FamilyReportRelation.SameHouseholdEvent, Related: { } standing })
        {
            var absorption = standing.AbsorbFamilyReport(
                current.ActorId, now, command.PeopleCount,
                Urgency.Of(command.Urgency, command.UrgencyReason),
                command.Needs.Select(n => (n.Type, n.Quantity, n.Note)).ToList(),
                command.ResourcesAtScene
                    .Select(r => (r.Type, r.Quantity, r.Note)).ToList(),
                command.Variables ?? [], command.Description);
            if (unificationAudit is not null)
                await unificationAudit.AppendAsync(
                    CaseUnificationAuditEntry.Record(
                        CaseUnificationDecision.Unified, standing.Id, null,
                        current.ActorId, standing.EventType, match.Evidence,
                        absorption.AddedNeeds, absorption.UpdatedNeeds,
                        absorption.AddedVariables,
                        absorption.ConflictingVariableKeys, now),
                    cancellationToken);
            // Re-coordinate the standing case: unified needs are new
            // remaining needs the waves have not seen yet.
            await events.PublishAsync(new CaseReported(
                Guid.NewGuid(), now, standing.Id, current.ActorId,
                standing.PublicLocation.Area, command.Urgency,
                standing.PeopleCount), cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Success(new CreateCaseResponse(
                standing.Id, standing.ToPublicView(),
                standing.RemainingNeeds()
                    .Select(n => new NeedInput(n.Type, n.Quantity, n.Note)).ToList(),
                new LogisticsConfirmation(
                    "unified",
                    "Report unified by Eleos into the standing household " +
                    "report: every need was captured in one report, " +
                    "nothing duplicated. Coordination mobilises the " +
                    "remaining needs of the unified report.",
                    [
                        "Tell the person their report joined the household " +
                        "report already open; help is being arranged for " +
                        "all of it together.",
                        "Check get_case_status for commitments, who brings " +
                        "what and by when."
                    ],
                    []),
                standing.Variables
                    .Select(v => new IncidentVariableInput(
                        v.Key, v.TextValue, v.NumberValue, v.BoolValue))
                    .ToList(),
                Unified: true,
                OfficialReferralRequired:
                    standing.RequiresImmediateOfficialReferral(),
                OfficialReferralGuidance:
                    standing.RequiresImmediateOfficialReferral()
                        ? OfficialReferral.Guidance : null));
        }

        foreach (var need in command.Needs)
        {
            var added = careCase.AddNeed(need.Type, need.Quantity, need.Note);
            if (added.IsFailure)
                return Result.Failure<CreateCaseResponse>(added.Error);
        }
        foreach (var resource in command.ResourcesAtScene)
        {
            var added = careCase.AddResourceAtScene(current.ActorId, resource.Type, resource.Quantity, resource.Note);
            if (added.IsFailure)
                return Result.Failure<CreateCaseResponse>(added.Error);
        }
        if (!string.IsNullOrWhiteSpace(command.Description))
        {
            var observed = careCase.AddObservation(current.ActorId, now, command.Description);
            if (observed.IsFailure)
                return Result.Failure<CreateCaseResponse>(observed.Error);
        }

        if (match is { Relation: FamilyReportRelation.Doubtful, Related: { } related })
        {
            careCase.FlagPossibleDuplicateOf(related.Id);
            if (unificationAudit is not null)
                await unificationAudit.AppendAsync(
                    CaseUnificationAuditEntry.Record(
                        CaseUnificationDecision.FlaggedPossibleDuplicate,
                        careCase.Id, related.Id, current.ActorId,
                        careCase.EventType, match.Evidence, 0, 0, 0, [], now),
                    cancellationToken);
        }

        await cases.AddAsync(careCase, cancellationToken);
        // Outbox: publish before saving so the event row shares the transaction.
        await events.PublishAsync(new CaseReported(
            Guid.NewGuid(), now, careCase.Id, current.ActorId,
            careCase.PublicLocation.Area, command.Urgency, command.PeopleCount), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var remaining = careCase.RemainingNeeds()
            .Select(n => new NeedInput(n.Type, n.Quantity, n.Note))
            .ToList();
        var attending = careCase.AttendingLayers();
        // Immediate risk (Slice 4): the official referral of the
        // territory comes first, without delaying it for questions
        // or waves; other emergency/catastrophe incidents still
        // name the official services of their layer and zone.
        var referralRequired = careCase.RequiresImmediateOfficialReferral();
        var officialFirst = referralRequired
            || careCase.Layer is IncidentLayer.Emergency
                or IncidentLayer.Catastrophe
            || attending.Contains(IncidentLayer.Emergency);
        var nextSteps = new List<string>
        {
            "Tell the person the report arrived and help is being arranged.",
            "Stay with the person if it is safe and they consent.",
            "Check get_case_status for commitments, who brings what and by when."
        };
        if (careCase.EventType
                == IncidentEventType.PostDisasterReunification)
            nextSteps.Insert(0,
                "Reunification is referral only: Eleos never " +
                "publishes lists of people; refer to the official " +
                "reunification service of the territory.");
        else if (careCase.EventType
                == IncidentEventType.ArmedConflictCollectiveViolence)
            nextSteps.Insert(0,
                "Never report positions of armed actors; " +
                "volunteers only where safe and permitted.");
        if (referralRequired)
            nextSteps.Insert(0, OfficialReferral.Guidance);
        else if (officialFirst)
            nextSteps.Insert(0,
                "This incident is attended by official services of the " +
                "territory inside the network, by layer and zone; Eleos " +
                "accompanies and never replaces them.");
        var logistics = new LogisticsConfirmation(
            "received",
            "Report received by Eleos. Resources already at the scene are " +
            "counted; coordination mobilises only the remaining needs. No " +
            "commitment is confirmed yet.",
            nextSteps,
            []);
        return Result.Success(new CreateCaseResponse(
            careCase.Id, careCase.ToPublicView(), remaining, logistics,
            careCase.Variables
                .Select(v => new IncidentVariableInput(
                    v.Key, v.TextValue, v.NumberValue, v.BoolValue))
                .ToList(),
            PossibleDuplicateOfCaseId: careCase.PossibleDuplicateOfCaseId,
            OfficialReferralRequired: referralRequired,
            OfficialReferralGuidance:
                referralRequired ? OfficialReferral.Guidance : null));
    }
}
