using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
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
    LogisticsConfirmation Logistics);

public sealed class GetCaseStatusHandler(
    ICareCaseRepository cases,
    ICommitmentRepository commitments,
    IProviderRepository providers,
    ICurrentActor current)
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

        var summaries = new List<CommitmentSummary>();
        foreach (var commitment in await commitments.ListByCaseIdAsync(query.CaseId, cancellationToken))
        {
            var provider = await providers.GetByIdAsync(commitment.ProviderId, cancellationToken);
            summaries.Add(LogisticsConfirmation.Summarize(commitment, provider?.DisplayName));
        }
        var logistics = LogisticsConfirmation.ForCase(
            careCase.Status == CaseStatus.Closed, summaries);

        return Result.Success(new CaseStatusResponse(
            careCase.Id, careCase.Status, careCase.ToPublicView(),
            remaining, careCase.Observations.Count, careCase.Outcome, logistics));
    }
}
