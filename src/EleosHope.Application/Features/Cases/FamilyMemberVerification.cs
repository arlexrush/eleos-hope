using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.Features.Coordination;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Audit.Aggregates;
using EleosHope.Domain.Audit.Enums;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Cases;

/// <summary>
/// Second household member verification by confirmation of the
/// first (Arlex, 2027-01-01, option 2). Each member reports
/// through their own agent; when a declared household member
/// reports the same event the family already reported, their
/// requirements sum at once with no access and the first household
/// reporter is asked — through their agent's inbox and this list —
/// whether that person is of their house, with the minimum to
/// recognise them: their name. Only the first reporter's explicit
/// confirmation verifies the second member, who then unifies with
/// access as a reporter of the household report. Rejection
/// leaves them external: nothing of the family visible, only
/// the outcome of their own report. No answer within half an
/// hour annuls the second report entirely, summed requirements
/// included (Arlex, 2027-01-01). The agent never decides for
/// its person: it asks, and relays the explicit answer.
/// </summary>
public static class FamilyMemberVerificationPolicy
{
    /// <summary>How long the first household reporter has to
    /// answer before the second report is annulled entirely
    /// (Arlex, 2027-01-01: media hora). Counted from when the
    /// question was first asked; a repeat report does not
    /// extend it.</summary>
    public static readonly TimeSpan AnswerWindow =
        TimeSpan.FromMinutes(30);
}
public sealed record ListPendingFamilyVerificationsQuery;

public sealed record PendingFamilyVerification(
    Guid ContributionId,
    Guid CaseId,
    string PublicArea,
    IncidentEventType EventType,
    string EventTypeLabel,
    /// <summary>Minimum to recognise the person: their name.</summary>
    string PersonName,
    FamilyLink DeclaredLink,
    DateTimeOffset RequestedAt,
    string Question);

public sealed record ListPendingFamilyVerificationsResponse(
    IReadOnlyList<PendingFamilyVerification> Pending,
    string Guidance);

public sealed class ListPendingFamilyVerificationsHandler(
    ICareCaseRepository cases,
    IActorRepository actors,
    ICurrentActor current)
{
    public async Task<Result<ListPendingFamilyVerificationsResponse>> HandleAsync(
        ListPendingFamilyVerificationsQuery query,
        CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CasesReadOwn,
            ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<ListPendingFamilyVerificationsResponse>(
                authorized.Error);

        var householdCases = await cases.ListPendingFamilyVerificationsAsync(
            current.ActorId, cancellationToken);
        var pending = householdCases
            .SelectMany(c => c.PendingFamilyVerifications
                .Select(contribution => (Case: c, Contribution: contribution)))
            .OrderBy(x => x.Contribution.VerificationRequestedAt)
            .ToList();
        var names = (await actors.ListByIdsAsync(
                pending.Select(x => x.Contribution.ActorId).Distinct().ToList(),
                cancellationToken))
            .ToDictionary(a => a.Id, a => a.DisplayName);

        var items = pending.Select(x =>
        {
            var name = names.GetValueOrDefault(
                x.Contribution.ActorId, "Una persona");
            return new PendingFamilyVerification(
                x.Contribution.Id, x.Case.Id, x.Case.PublicLocation.Area,
                x.Case.EventType,
                EleosHope.Domain.Cases.Ontology.IncidentCatalog
                    .Of(x.Case.EventType).Label,
                name, x.Contribution.Link,
                x.Contribution.VerificationRequestedAt
                    ?? x.Contribution.ReportedAt,
                $"¿{name} es de tu casa? Reportó la misma " +
                "incidencia de tu hogar y sus requerimientos ya se " +
                "sumaron sin acceso. Si confirmas, quedará " +
                "verificado como miembro y verá el reporte del " +
                "hogar; si no es de tu casa, rechaza y seguirá " +
                "como monitor externo sin ver nada de la familia. " +
                "Si no respondes en media hora, su reporte se " +
                "anulará por completo, incluidos los " +
                "requerimientos sumados.");
        }).ToList();

        return Result.Success(new ListPendingFamilyVerificationsResponse(
            items,
            items.Count == 0
                ? "No hay verificaciones de miembros del hogar pendientes."
                : "Pregunta a tu persona por cada una y transmite su " +
                  "respuesta explícita con confirm_family_member o " +
                  "reject_family_member. Nunca decidas por ella: " +
                  "sin su sí, nadie gana acceso al reporte del hogar."));
    }
}

public sealed record DecideFamilyMemberVerificationCommand(
    Guid ContributionId, bool Confirm);

public sealed record DecideFamilyMemberVerificationResponse(
    Guid ContributionId,
    Guid CaseId,
    /// <summary>confirmed or rejected.</summary>
    string Decision,
    string PersonName,
    bool AlreadyDecided,
    string Message);

public sealed class DecideFamilyMemberVerificationHandler(
    ICareCaseRepository cases,
    IActorRepository actors,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    IClock clock,
    ICurrentActor current,
    ICaseUnificationAuditLog? unificationAudit = null)
{
    public async Task<Result<DecideFamilyMemberVerificationResponse>> HandleAsync(
        DecideFamilyMemberVerificationCommand command,
        CancellationToken cancellationToken = default)
    {
        // Deciding grants or withholds access to private household
        // data, so it requires the report scope like every other
        // own-case mutation (Copilot PR #79); listing the pending
        // questions stays read-own.
        var authorized = Authorization.Require(current, Scopes.CasesReport,
            ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<DecideFamilyMemberVerificationResponse>(
                authorized.Error);

        var careCase = await cases.GetByExternalContributionIdAsync(
            command.ContributionId, cancellationToken);
        var contribution = careCase?.Contribution(command.ContributionId);
        // Only the first household reporter may answer. Anyone
        // else — including the pending person and other reporters
        // — gets the same not-found as an unknown id, so the id
        // alone reveals nothing.
        if (careCase is null || contribution is null
            || careCase.ReportedByActorId != current.ActorId)
            return Result.Failure<DecideFamilyMemberVerificationResponse>(
                ApplicationErrors.NotFound("Family verification"));

        var person = await actors.GetByIdAsync(
            contribution.ActorId, cancellationToken);
        var name = person?.DisplayName ?? "La persona";

        // Idempotent relay: the same answer twice is the same
        // decision; the opposite answer after deciding is refused,
        // never silently flipped.
        if (contribution.VerificationStatus
            is FamilyMemberVerificationStatus.Confirmed
            or FamilyMemberVerificationStatus.Rejected)
        {
            var standingConfirmed = contribution.VerificationStatus
                == FamilyMemberVerificationStatus.Confirmed;
            if (standingConfirmed != command.Confirm)
                return Result.Failure<DecideFamilyMemberVerificationResponse>(
                    new Error(
                        "family_verification.already_decided",
                        "This verification was already decided and " +
                        "cannot be flipped."));
            return Result.Success(Response(
                careCase.Id, contribution.Id, standingConfirmed, name,
                alreadyDecided: true));
        }
        if (contribution.VerificationStatus
            == FamilyMemberVerificationStatus.Annulled)
            return Result.Failure<DecideFamilyMemberVerificationResponse>(
                new Error(
                    "family_verification.annulled",
                    "No answer arrived within half an hour, so " +
                    "that report was annulled entirely; it cannot " +
                    "be confirmed or rejected now."));
        if (contribution.VerificationStatus
            != FamilyMemberVerificationStatus.Pending)
            return Result.Failure<DecideFamilyMemberVerificationResponse>(
                ApplicationErrors.NotFound("Family verification"));

        var now = clock.UtcNow;
        // The answer window is half an hour (Arlex, 2027-01-01):
        // a late answer does not revive the report — the sweep
        // annuls it entirely, summed requirements included.
        if (contribution.VerificationRequestedAt is { } requestedAt
            && now >= requestedAt
                + FamilyMemberVerificationPolicy.AnswerWindow)
            return Result.Failure<DecideFamilyMemberVerificationResponse>(
                new Error(
                    "family_verification.annulled",
                    "The half-hour answer window elapsed with no " +
                    "answer, so that report is annulled entirely; " +
                    "it cannot be confirmed or rejected now."));
        // Single-winner decision (Copilot PR #79): the pending
        // verification is claimed with an atomic conditional
        // update inside one transaction with the reporter, audit
        // and outbox side effects. A concurrent opposite answer
        // loses the claim and never reaches the side effects, so
        // a winning rejection cannot leave behind the access a
        // racing confirmation would have granted (nor the reverse).
        var won = await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            if (!await cases
                    .TryClaimFamilyMemberVerificationDecisionAsync(
                        contribution.Id, command.Confirm,
                        current.ActorId, now, cancellationToken))
                return false;
            var decided = careCase.DecideFamilyMemberVerification(
                contribution.Id, command.Confirm, now);
            if (decided.IsFailure)
                throw new InvalidOperationException(
                    "Claimed verification was not pending in the " +
                    $"aggregate: {decided.Error.Code}");
            if (unificationAudit is not null)
                await unificationAudit.AppendAsync(
                    CaseUnificationAuditEntry.Record(
                        command.Confirm
                            ? CaseUnificationDecision.FamilyMemberVerified
                            : CaseUnificationDecision
                                .FamilyMemberVerificationRejected,
                        careCase.Id, null, contribution.ActorId,
                        careCase.EventType,
                        command.Confirm
                            ? "first household reporter confirmed the " +
                              "second member; verified reporter with access"
                            : "first household reporter said the pending " +
                              "contributor is not of their house; " +
                              "stays external, no access",
                        0, 0, 0, [], now),
                    cancellationToken);
            await events.PublishAsync(new FamilyMemberVerificationDecided(
                Guid.NewGuid(), now, careCase.Id, contribution.Id,
                contribution.ActorId, command.Confirm,
                careCase.PublicLocation.Area), cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);

        if (!won)
        {
            // Lost a concurrent decision: report the decision that
            // actually stands, read fresh — the tracked copy still
            // shows the pending state this request loaded.
            var standing = await cases
                .GetFamilyMemberVerificationStatusAsync(
                    contribution.Id, cancellationToken);
            if (standing == FamilyMemberVerificationStatus.Annulled)
                return Result.Failure<
                    DecideFamilyMemberVerificationResponse>(
                    new Error(
                        "family_verification.annulled",
                        "No answer arrived within half an hour, " +
                        "so that report was annulled entirely; " +
                        "it cannot be confirmed or rejected now."));
            if (standing is FamilyMemberVerificationStatus.Confirmed
                or FamilyMemberVerificationStatus.Rejected)
            {
                var standingConfirmed = standing
                    == FamilyMemberVerificationStatus.Confirmed;
                if (standingConfirmed != command.Confirm)
                    return Result.Failure<
                        DecideFamilyMemberVerificationResponse>(
                        new Error(
                            "family_verification.already_decided",
                            "This verification was already decided " +
                            "and cannot be flipped."));
                return Result.Success(Response(
                    careCase.Id, contribution.Id, standingConfirmed,
                    name, alreadyDecided: true));
            }
            return Result.Failure<DecideFamilyMemberVerificationResponse>(
                new Error(
                    "family_verification.conflict",
                    "This verification was decided concurrently; " +
                    "list the pending verifications again."));
        }

        return Result.Success(Response(
            careCase.Id, contribution.Id, command.Confirm, name,
            alreadyDecided: false));
    }

    private static DecideFamilyMemberVerificationResponse Response(
        Guid caseId, Guid contributionId, bool confirmed, string name,
        bool alreadyDecided) => new(
        contributionId, caseId,
        confirmed ? "confirmed" : "rejected", name, alreadyDecided,
        confirmed
            ? $"{name} quedó verificado como miembro de tu hogar: " +
              "ya forma parte del reporte familiar con acceso, y " +
              "sus próximos reportes se unifican en él."
            : $"{name} no quedó verificado: seguirá como monitor " +
              "externo, sus requerimientos ya sumados se quedan y " +
              "solo conocerá el resultado de su propio reporte, " +
              "sin ver nada de la familia.");
}

public sealed record AnnulExpiredFamilyVerificationsCommand(int Limit = 100);

public sealed record AnnulExpiredFamilyVerificationsResult(int Annulled);

/// <summary>
/// System sweep run by the Worker's deadline watcher (Arlex,
/// 2027-01-01): a second member's verification the first
/// household reporter did not answer within half an hour annuls
/// the second report entirely, including the requirements it had
/// summed into the household report. Each annulment is claimed
/// with the same atomic conditional transition as a decision,
/// inside one transaction with the reverted requirements, the
/// audit entry and the notice event — an answer racing the
/// sweep wins or loses exactly once, and a failure rolls the
/// whole unit back for the next tick. The second member is
/// notified through the outbox; no access was ever granted and
/// no family detail travels in the notice.
/// </summary>
public sealed class AnnulExpiredFamilyVerificationsHandler(
    ICareCaseRepository cases,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    IClock clock,
    ICaseUnificationAuditLog? unificationAudit = null,
    ICommitmentRepository? commitments = null,
    IProviderRepository? providers = null)
{
    public async Task<Result<AnnulExpiredFamilyVerificationsResult>>
        HandleAsync(
            AnnulExpiredFamilyVerificationsCommand command,
            CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var due = await cases
            .ListExpiredPendingFamilyVerificationsAsync(
                now - FamilyMemberVerificationPolicy.AnswerWindow,
                Math.Clamp(command.Limit, 1, 500), cancellationToken);

        var annulled = 0;
        foreach (var careCase in due)
        {
            // Snapshot: annulling mutates the aggregate, and one
            // household report may hold several expired questions.
            var expired = careCase.PendingFamilyVerifications
                .Where(c => c.VerificationRequestedAt is { } requestedAt
                    && requestedAt
                        + FamilyMemberVerificationPolicy.AnswerWindow
                        <= now)
                .ToList();
            foreach (var contribution in expired)
            {
                var won = await unitOfWork.ExecuteInTransactionAsync(
                    async () =>
                    {
                        if (!await cases
                                .TryClaimFamilyMemberVerificationAnnulmentAsync(
                                    contribution.Id, now,
                                    cancellationToken))
                            return false;
                        var annulment = careCase
                            .AnnulPendingFamilyVerification(
                                contribution.Id, now);
                        if (annulment.IsFailure)
                            throw new InvalidOperationException(
                                "Claimed verification was not pending " +
                                $"in the aggregate: {annulment.Error.Code}");
                        if (unificationAudit is not null)
                            await unificationAudit.AppendAsync(
                                CaseUnificationAuditEntry.Record(
                                    CaseUnificationDecision
                                        .FamilyMemberVerificationAnnulled,
                                    careCase.Id, null,
                                    contribution.ActorId,
                                    careCase.EventType,
                                    "no answer from the first " +
                                    "household reporter within half " +
                                    "an hour; second report annulled " +
                                    "entirely, summed requirements " +
                                    $"reverted (removed needs " +
                                    $"{annulment.Value.RemovedNeeds}, " +
                                    $"reverted needs " +
                                    $"{annulment.Value.RevertedNeeds}, " +
                                    $"withdrawn resources " +
                                    $"{annulment.Value.WithdrawnResources})",
                                    0, 0, 0, [], now),
                                cancellationToken);
                        // Proposals for the cancelled
                        // requirements are withdrawn and their
                        // capacity released in the same
                        // transaction (Copilot PR #83): nobody
                        // may accept delivery instructions for
                        // a requirement that no longer stands.
                        if (commitments is not null
                            && providers is not null)
                            await SurplusProposals.WithdrawAsync(
                                careCase, commitments, providers,
                                keepCommitmentId: null,
                                cancellationToken);
                        await events.PublishAsync(
                            new FamilyMemberVerificationAnnulled(
                                Guid.NewGuid(), now, careCase.Id,
                                contribution.Id, contribution.ActorId,
                                careCase.PublicLocation.Area),
                            cancellationToken);
                        await unitOfWork.SaveChangesAsync(
                            cancellationToken);
                        return true;
                    }, cancellationToken);
                if (won)
                    annulled++;
            }
        }

        return Result.Success(
            new AnnulExpiredFamilyVerificationsResult(annulled));
    }
}
