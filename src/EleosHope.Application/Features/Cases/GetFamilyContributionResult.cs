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
    /// verification_pending while the first household reporter
    /// has not answered; verified_household_member once they
    /// confirmed; annulled when no answer came within half an
    /// hour and the report was annulled entirely; closed when
    /// the family's report closed.</summary>
    string ResultState,
    string Message,
    /// <summary>not_requested, pending, confirmed, rejected or
    /// annulled (Arlex, 2027-01-01, option 2).</summary>
    string VerificationState = "not_requested",
    /// <summary>The household report id, only once verified as a
    /// member with access; never before.</summary>
    Guid? CaseId = null);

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
        // Verified second member (Arlex, 2027-01-01, option 2):
        // the first household reporter confirmed, so this person
        // is a reporter of the household report and may follow it
        // with get_case_status. Also true when an earlier
        // contribution of theirs was the confirmed one.
        // The queried contribution's own annulment is permanent
        // (Copilot PR #83): even if a fresh report from the same
        // person was later confirmed, this contribution's
        // outcome stays annulled, never verified.
        var annulled = contribution.VerificationStatus
            == FamilyMemberVerificationStatus.Annulled;
        var verified = !annulled
            && (contribution.VerificationStatus
                == FamilyMemberVerificationStatus.Confirmed
            || (contribution.Link == FamilyLink.HouseholdMember
                && careCase.IsReporter(contribution.ActorId)
                && careCase.ReportedByActorId != contribution.ActorId));
        // A repeat report must not shadow the real verification
        // state (Copilot PR #80): when this contribution itself
        // was never put to the question, the contributor's other
        // contributions on the same report still carry the
        // pending or rejected decision, and that is the state
        // their result keeps.
        var effectiveStatus = contribution.VerificationStatus;
        if (effectiveStatus == FamilyMemberVerificationStatus.NotRequested)
        {
            var siblings = careCase.ExternalContributions
                .Where(c => c.ActorId == contribution.ActorId
                    && c.Id != contribution.Id)
                .Select(c => c.VerificationStatus)
                .ToList();
            if (siblings.Contains(FamilyMemberVerificationStatus.Pending))
                effectiveStatus = FamilyMemberVerificationStatus.Pending;
            // An annulled sibling is never inherited (Copilot
            // PR #83): a fresh report after annulment — as
            // neighbour, external, or household member asking
            // anew — keeps its own state and summed result.
            else if (siblings.Contains(
                         FamilyMemberVerificationStatus.Rejected))
                effectiveStatus = FamilyMemberVerificationStatus.Rejected;
        }
        var verificationState = verified
            ? "confirmed"
            : effectiveStatus switch
            {
                FamilyMemberVerificationStatus.Pending => "pending",
                FamilyMemberVerificationStatus.Rejected => "rejected",
                FamilyMemberVerificationStatus.Annulled => "annulled",
                _ => "not_requested"
            };
        // Annulled for lack of an answer within half an hour
        // (Arlex, 2027-01-01): their report no longer stands,
        // summed requirements included, and that outcome is
        // theirs to know — still no family detail, no case id.
        if (annulled)
            return Result.Success(new FamilyContributionResultResponse(
                contribution.Id, contribution.Link, contribution.ReportedAt,
                "annulled",
                "The first household reporter did not answer " +
                "within half an hour whether you are of their " +
                "house, so your report was annulled entirely, " +
                "including the requirements it had summed into " +
                "the household report. You never had access to " +
                "that report; if the need stands, report it " +
                "again and Eleos will ask anew.",
                verificationState));
        if (verified)
            return Result.Success(new FamilyContributionResultResponse(
                contribution.Id, contribution.Link, contribution.ReportedAt,
                "verified_household_member",
                "The first household reporter confirmed you are of " +
                "their house: you are a verified member of the " +
                "household report, with access to follow it with " +
                "get_case_status" +
                (closed ? "; that report has closed." : "."),
                verificationState, careCase.Id));
        if (effectiveStatus
            == FamilyMemberVerificationStatus.Pending && !closed)
            return Result.Success(new FamilyContributionResultResponse(
                contribution.Id, contribution.Link, contribution.ReportedAt,
                "verification_pending",
                "Your requirements were summed into the household " +
                "report and Eleos asked the first household " +
                "reporter whether you are of their house. Until " +
                "they confirm you have no access to the report; " +
                "help is in course meanwhile.",
                verificationState));
        return Result.Success(new FamilyContributionResultResponse(
            contribution.Id, contribution.Link, contribution.ReportedAt,
            closed ? "closed" : "added_to_family_report",
            closed
                ? "The report your requirements joined has closed. " +
                  "Thank you for reporting; Eleos shares no family " +
                  "details with external monitors."
                : effectiveStatus
                    == FamilyMemberVerificationStatus.Rejected
                    ? "Your report was added to the family report " +
                      "already open and help is in course. The " +
                      "first household reporter did not confirm " +
                      "you are of their house, so you remain an " +
                      "external monitor with no access; Eleos " +
                      "only informs you of the outcome of your " +
                      "own report."
                    : "Your report was added to the family report " +
                      "already open and help is in course. Eleos will " +
                      "only inform you of the outcome of your own report.",
            verificationState));
    }
}
