using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.Features.Coordination;
using Microsoft.Extensions.Options;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Cases;

public sealed record GetCaseStatusQuery(Guid CaseId);

/// <summary>
/// Status for the reporting monitor, the coordinator, and — since
/// 2026-12-31 — a provider whose commitment to this case was
/// accepted, so they can follow the delivery they committed to.
/// The exact meeting point travels only to the reporting monitor
/// and that accepted provider; a merely proposed provider and any
/// third party get neither access nor point.
/// </summary>
public sealed record CaseStatusResponse(
    Guid CaseId,
    CaseStatus Status,
    PublicCaseView PublicView,
    IReadOnlyList<NeedInput> RemainingNeeds,
    int ObservationCount,
    string? Outcome,
    LogisticsConfirmation Logistics,
    // Geographic coverage by ETA waves (Arlex, 2026-12-21): human state
    // for the monitor — searching near, expanding the search, nearest
    // viable provider at X estimated minutes, or nobody viable yet.
    CoverageState Coverage,
    IReadOnlyList<NeedCoverageState> NeedCoverage,
    DeliveryPoint? DeliveryPoint = null,
    // Typed ontology variables as captured (Slice 1); classification
    // itself travels in PublicView.
    IReadOnlyList<IncidentVariableInput>? Variables = null,
    // Immediate official referral (Slice 4), same truth as
    // create_case: first, never buried under logistics.
    bool OfficialReferralRequired = false,
    string? OfficialReferralGuidance = null);

public sealed class GetCaseStatusHandler(
    ICareCaseRepository cases,
    ICommitmentRepository commitments,
    IProviderRepository providers,
    IActorRepository actors,
    IClock clock,
    ICurrentActor current,
    IOptions<CoverageOptions> coverageOptions)
{
    public async Task<Result<CaseStatusResponse>> HandleAsync(
        GetCaseStatusQuery query, CancellationToken cancellationToken = default)
    {
        // Either reading own cases or managing coordination grants the scope gate;
        // ownership below decides who actually sees this case.
        var authorized = current.HasScope(Scopes.CoordinationManage)
            ? Authorization.Require(current, Scopes.CoordinationManage)
            : Authorization.Require(current, Scopes.CasesReadOwn);
        if (authorized.IsFailure)
            return Result.Failure<CaseStatusResponse>(authorized.Error);

        var careCase = await cases.GetByIdAsync(query.CaseId, cancellationToken);
        if (careCase is null)
            return Result.Failure<CaseStatusResponse>(ApplicationErrors.NotFound("Case"));

        var caseCommitments = await commitments.ListByCaseIdAsync(query.CaseId, cancellationToken);
        var allProviders = await providers.ListAsync(cancellationToken);
        var myProviderIds = allProviders
            .Where(p => p.ActorId == current.ActorId).Select(p => p.Id).ToHashSet();
        // Tracking access begins at acceptance, never at proposal:
        // only a covering commitment (accepted and beyond) opens the
        // case and its meeting point to its provider.
        var iAccepted = caseCommitments.Any(c =>
            myProviderIds.Contains(c.ProviderId) && c.IsCovering);
        var iReported = careCase.IsReporter(current.ActorId);
        if (!iReported && !iAccepted && !Authorization.IsEleosCoordinadorOrAdmin(current))
            return Result.Failure<CaseStatusResponse>(
                ApplicationErrors.Forbidden(
                    "Only the reporting monitor, a coordinator, or a provider " +
                    "who accepted a commitment for this case can read it."));

        var remaining = careCase.RemainingNeeds()
            .Select(n => new NeedInput(n.Type, n.Quantity, n.Note))
            .ToList();
        var providerById = allProviders.ToDictionary(p => p.Id);
        var summaries = caseCommitments
            .Select(commitment => LogisticsConfirmation.Summarize(
                commitment, providerById.GetValueOrDefault(commitment.ProviderId)?.DisplayName))
            .ToList();

        var now = clock.UtcNow;
        var dutyByActor = (await actors.ListOnDutyAsync(now, cancellationToken))
            .ToDictionary(a => a.Id);
        var needCoverage = careCase.Status == CaseStatus.Closed
            ? []
            : CoverageAssessment.Assess(
                    careCase, caseCommitments, allProviders, dutyByActor, now, coverageOptions.Value)
                .Select(a => new NeedCoverageState(
                    a.Need, a.Resource, a.RemainingQuantity,
                    CoverageAssessment.StateOf(a, coverageOptions.Value)))
                .ToList();
        var logistics = LogisticsConfirmation.ForCase(
            careCase.Status == CaseStatus.Closed, summaries);
        var referralRequired = careCase.Status != CaseStatus.Closed
            && careCase.RequiresImmediateOfficialReferral();
        if (referralRequired)
            logistics = logistics with
            {
                NextSteps = [OfficialReferral.Guidance, .. logistics.NextSteps]
            };

        return Result.Success(new CaseStatusResponse(
            careCase.Id, careCase.Status, careCase.ToPublicView(),
            remaining, careCase.Observations.Count, careCase.Outcome, logistics,
            CoverageAssessment.Overall(needCoverage.Select(n => n.Coverage).ToList()),
            needCoverage,
            iReported || iAccepted ? DeliveryPoint.For(careCase) : null,
            careCase.Variables
                .Select(v => new IncidentVariableInput(
                    v.Key, v.TextValue, v.NumberValue, v.BoolValue))
                .ToList(),
            referralRequired,
            referralRequired ? OfficialReferral.Guidance : null));
    }
}
