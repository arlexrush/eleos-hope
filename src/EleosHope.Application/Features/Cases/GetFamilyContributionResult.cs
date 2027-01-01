using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Cases;

public sealed record GetFamilyContributionResultQuery(Guid ContributionId);

/// <summary>
/// Outcome of an external monitor's own report, and nothing else
/// (Arlex, 2027-01-01). Their requirements were summed into the
/// family's report; Eleos informs them only how their report
/// ended — still in course, or closed — never family details,
/// household variables, exact point, needs or outcome text, which
/// may describe the family. Only the contributor who made the
/// contribution may ask; anyone else gets the same not-found as
/// an unknown id, so the id alone reveals nothing.
/// </summary>
public sealed record FamilyContributionResultResponse(
    Guid ContributionId,
    FamilyLink Link,
    DateTimeOffset ReportedAt,
    /// <summary>added_to_family_report while help is in course;
    /// closed when the family's report closed.</summary>
    string ResultState,
    string Message);

public sealed class GetFamilyContributionResultHandler(
    ICareCaseRepository cases,
    ICurrentActor current)
{
    public async Task<Result<FamilyContributionResultResponse>> HandleAsync(
        GetFamilyContributionResultQuery query,
        CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CasesReadOwn,
            ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<FamilyContributionResultResponse>(authorized.Error);

        var careCase = await cases.GetByExternalContributionIdAsync(
            query.ContributionId, cancellationToken);
        var contribution = careCase?.Contribution(query.ContributionId);
        if (careCase is null || contribution is null
            || contribution.ActorId != current.ActorId)
            return Result.Failure<FamilyContributionResultResponse>(
                ApplicationErrors.NotFound("Family contribution"));

        var closed = careCase.Status == CaseStatus.Closed;
        return Result.Success(new FamilyContributionResultResponse(
            contribution.Id, contribution.Link, contribution.ReportedAt,
            closed ? "closed" : "added_to_family_report",
            closed
                ? "The report your requirements joined has closed. " +
                  "Thank you for reporting; Eleos shares no family " +
                  "details with external monitors."
                : "Your report was added to the family report " +
                  "already open and help is in course. Eleos will " +
                  "only inform you of the outcome of your own report."));
    }
}
