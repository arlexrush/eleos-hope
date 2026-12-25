using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.Features.Coordination;
using Microsoft.Extensions.Options;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Cases;

public sealed record GetCaseStatusQuery(Guid CaseId);

/// <summary>
/// Status for the owner/coordinator, including the logistics
/// confirmation (commitments and legs) the agent relays to its person.
/// No exact location in this projection.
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
    IReadOnlyList<NeedCoverageState> NeedCoverage);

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
        if (careCase.ReportedByActorId != current.ActorId && !Authorization.IsEleosCoordinadorOrAdmin(current))
            return Result.Failure<CaseStatusResponse>(
                ApplicationErrors.Forbidden("Only the reporting monitor or a coordinator can read this case."));

        var remaining = careCase.RemainingNeeds()
            .Select(n => new NeedInput(n.Type, n.Quantity, n.Note))
            .ToList();

        var caseCommitments = await commitments.ListByCaseIdAsync(query.CaseId, cancellationToken);
        var allProviders = await providers.ListAsync(cancellationToken);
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

        return Result.Success(new CaseStatusResponse(
            careCase.Id, careCase.Status, careCase.ToPublicView(),
            remaining, careCase.Observations.Count, careCase.Outcome, logistics,
            CoverageAssessment.Overall(needCoverage.Select(n => n.Coverage).ToList()),
            needCoverage));
    }
}
