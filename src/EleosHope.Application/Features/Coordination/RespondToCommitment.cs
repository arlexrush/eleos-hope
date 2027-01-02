using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Services;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Coordination;

public sealed record AcceptCommitmentCommand(
    Guid CommitmentId,
    // On accepting, the provider declares the precise pickup
    // address/coords of the resources and the vehicle that will
    // carry them (Arlex, 2026-12-31). The console requires both;
    // the agent asks by chat before accept_commitment. Telegram's
    // one-tap accept may omit them: nothing is invented then, the
    // map falls back to the offer node and says vehicle unknown.
    string? PickupAddress = null,
    double? PickupLatitude = null,
    double? PickupLongitude = null,
    TransportMode? Vehicle = null);

public sealed record DeclineInvitationCommand(Guid CommitmentId);

public sealed record CommitmentResponse(
    Guid CommitmentId, CommitmentStatus Status, Guid CaseId,
    LogisticsConfirmation Logistics,
    // Exact meeting point, only on a successful accept and only for
    // the accepting provider (2026-12-31): before acceptance the
    // provider sees the public area alone. Null on decline.
    DeliveryPoint? DeliveryPoint = null);

/// <summary>Shared gate: only the invited provider (or an administrator) may respond.</summary>
internal static class CommitmentResponder
{
    public static async Task<Result<Commitment>> LoadForResponderAsync(
        Guid commitmentId,
        ICommitmentRepository commitments,
        IProviderRepository providers,
        ICurrentActor current,
        CancellationToken cancellationToken)
    {
        var authorized = Authorization.Require(current, Scopes.CommitmentsRespond,
            ActorRole.Provider, ActorRole.Monitor, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<Commitment>(authorized.Error);

        var commitment = await commitments.GetByIdAsync(commitmentId, cancellationToken);
        if (commitment is null)
            return Result.Failure<Commitment>(ApplicationErrors.NotFound("Commitment"));

        var provider = await providers.GetByIdAsync(commitment.ProviderId, cancellationToken);
        if (provider is null)
            return Result.Failure<Commitment>(ApplicationErrors.NotFound("Provider"));
        if (provider.ActorId != current.ActorId && !current.Role.Has(ActorRole.Administrator))
            return Result.Failure<Commitment>(
                ApplicationErrors.Forbidden("Only the invited provider can respond to this commitment."));

        return Result.Success(commitment);
    }
}

public sealed class AcceptCommitmentHandler(
    ICareCaseRepository cases,
    ICommitmentRepository commitments,
    IProviderRepository providers,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    IClock clock,
    ICurrentActor current)
{
    public Task<Result<CommitmentResponse>> HandleAsync(
        AcceptCommitmentCommand command, CancellationToken cancellationToken = default) =>
        HandleForActorAsync(command, current, cancellationToken);

    /// <summary>
    /// Same accept logic for a responder authenticated outside the agent
    /// mandate (Telegram Acepto button: the linked chat is the person's
    /// own explicit yes). Rules are never duplicated per channel.
    /// </summary>
    public async Task<Result<CommitmentResponse>> HandleForActorAsync(
        AcceptCommitmentCommand command, ICurrentActor responder,
        CancellationToken cancellationToken = default)
    {
        var loaded = await CommitmentResponder.LoadForResponderAsync(
            command.CommitmentId, commitments, providers, responder, cancellationToken);
        if (loaded.IsFailure)
            return Result.Failure<CommitmentResponse>(loaded.Error);

        var commitment = loaded.Value;
        var now = clock.UtcNow;
        // A proposal for a requirement that no longer stands —
        // annulled with the report that summed it, or reduced
        // below this reservation (Copilot PR #83) — is not
        // actionable: withdraw it and release its capacity
        // instead of handing out delivery instructions for a
        // cancelled requirement.
        var caseBeforeAccept = await cases.GetByIdAsync(
            commitment.CaseId, cancellationToken);
        // Daily limit per person (Arlex, 2027-01-02): accepting
        // must not take the report past its limit, counting
        // what is already at the scene and what covering
        // commitments already bring, bed and shelter place as
        // one sleeping place. This is the backstop for legacy
        // needs recorded before the limit and for oversized
        // manual reserves. Blocked whole: the proposal is
        // withdrawn, its capacity released, and the message
        // names only the public base — never the household's
        // size or what it already holds.
        if (caseBeforeAccept is not null
            && commitment.Status == CommitmentStatus.Proposed
            && now <= commitment.ExpiresAt
            && await DailyLimitBlockAsync(
                caseBeforeAccept, commitment, cancellationToken)
                is { } limitError)
        {
            commitment.WithdrawAsCovered();
            await CommitmentCapacity.ReleaseReservedAsync(
                commitment, providers, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Failure<CommitmentResponse>(limitError);
        }
        if (caseBeforeAccept is not null
            && commitment.Status == CommitmentStatus.Proposed
            && await SurplusProposals.IsSurplusAsync(
                caseBeforeAccept, commitment, commitments, providers,
                cancellationToken))
        {
            commitment.WithdrawAsCovered();
            await CommitmentCapacity.ReleaseReservedAsync(
                commitment, providers, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Failure<CommitmentResponse>(new Error(
                "commitment.need_no_longer_stands",
                "The requirement this proposal was for no longer " +
                "stands at that quantity; the proposal was " +
                "withdrawn and its reserved capacity released."));
        }
        var accepted = commitment.Accept(now, command.PickupAddress,
            command.PickupLatitude, command.PickupLongitude, command.Vehicle);
        if (commitment.Status == CommitmentStatus.Expired)
            await CommitmentCapacity.ReleaseReservedAsync(commitment, providers, cancellationToken);
        // Outbox: publish before saving so the event row shares the transaction.
        var provider = await providers.GetByIdAsync(commitment.ProviderId, cancellationToken);
        var careCase = accepted.IsSuccess
            ? await cases.GetByIdAsync(commitment.CaseId, cancellationToken)
            : null;
        if (accepted.IsSuccess)
        {
            await events.PublishAsync(new CommitmentAccepted(
                Guid.NewGuid(), now, commitment.Id, commitment.CaseId, commitment.ProviderId,
                careCase?.ReportedByActorId ?? Guid.Empty,
                careCase?.PublicLocation.Area ?? string.Empty,
                provider?.ActorId ?? Guid.Empty), cancellationToken);
            // Real failure 2026-12-31: two proposals for the same case
            // coexisted and accepting one left the other actionable.
            // Whatever this acceptance now covers beyond the remaining
            // need is withdrawn in the same transaction, capacity
            // released, so nobody can accept a duplicate delivery.
            if (careCase is not null)
                await WithdrawSurplusProposalsAsync(careCase, commitment, cancellationToken);
        }
        // Save even on expiry: the aggregate moved to Expired and that must persist.
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (accepted.IsFailure)
            return Result.Failure<CommitmentResponse>(accepted.Error);
        var logistics = new LogisticsConfirmation(
            "resources_confirmed",
            "Commitment accepted: the legs below are the logistics " +
            "operation to bring the resources to the site.",
            ["Carry out each leg by its deadline.",
             "Record the outcome with record_outcome when done."],
            [LogisticsConfirmation.Summarize(commitment, provider?.DisplayName)]);
        return Result.Success(new CommitmentResponse(
            commitment.Id, commitment.Status, commitment.CaseId, logistics,
            careCase is null ? null : DeliveryPoint.For(careCase)));
    }

    /// <summary>
    /// The daily-limit error when accepting this proposal would
    /// pass the report's limit for its resource group, or null
    /// when it stands (including resources with no daily cap).
    /// </summary>
    private async Task<Error?> DailyLimitBlockAsync(
        CareCase careCase, Commitment proposal,
        CancellationToken cancellationToken)
    {
        var resourceByOffer = (await providers.ListAsync(cancellationToken))
            .SelectMany(p => p.CapacityOffers
                .Select(o => (o.Id, o.Resource)))
            .ToDictionary(x => x.Id, x => x.Resource);
        if (!resourceByOffer.TryGetValue(proposal.OfferId, out var resource)
            || ResourceDailyLimits.ForResource(resource) is not { } limit)
            return null;
        var atScene = careCase.ResourcesAtScene
            .Where(r => ResourceDailyLimits.ForNeed(r.Type)?.Group
                == limit.Group)
            .Sum(r => r.Quantity);
        var covering = (await commitments.ListByCaseIdAsync(
                careCase.Id, cancellationToken))
            .Where(c => c.Id != proposal.Id && c.IsCovering
                && resourceByOffer.TryGetValue(c.OfferId, out var r)
                && ResourceDailyLimits.ForResource(r)?.Group
                    == limit.Group)
            .Sum(c => c.ReservedQuantity);
        return ResourceDailyLimits.Check(
            limit, careCase.PeopleCount,
            atScene + covering + proposal.ReservedQuantity,
            revealNumbers: false,
            code: "commitment.resource_daily_limit");
    }

    /// <summary>
    /// Withdraws still-proposed commitments for the same resource
    /// beyond what the case still needs after this acceptance —
    /// duplicates to the same provider included. Earliest proposals
    /// are kept while a remainder exists; the rest become terminal
    /// and release their reserved capacity, so a second acceptance
    /// of an already-covered need is impossible.
    /// </summary>
    private Task WithdrawSurplusProposalsAsync(
        CareCase careCase, Commitment accepted, CancellationToken cancellationToken) =>
        SurplusProposals.WithdrawAsync(
            careCase, commitments, providers, accepted.Id, cancellationToken);
}

public sealed class DeclineInvitationHandler(
    ICareCaseRepository cases,
    ICommitmentRepository commitments,
    IProviderRepository providers,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    IClock clock,
    ICurrentActor current)
{
    public Task<Result<CommitmentResponse>> HandleAsync(
        DeclineInvitationCommand command, CancellationToken cancellationToken = default) =>
        HandleForActorAsync(command, current, cancellationToken);

    /// <summary>Same decline logic for the Telegram No puedo button.</summary>
    public async Task<Result<CommitmentResponse>> HandleForActorAsync(
        DeclineInvitationCommand command, ICurrentActor responder,
        CancellationToken cancellationToken = default)
    {
        var loaded = await CommitmentResponder.LoadForResponderAsync(
            command.CommitmentId, commitments, providers, responder, cancellationToken);
        if (loaded.IsFailure)
            return Result.Failure<CommitmentResponse>(loaded.Error);

        var commitment = loaded.Value;
        var declined = commitment.Decline();
        if (declined.IsFailure)
            return Result.Failure<CommitmentResponse>(declined.Error);

        await CommitmentCapacity.ReleaseReservedAsync(commitment, providers, cancellationToken);
        // Outbox: the monitor is notified so coordination can mobilise
        // another provider. Publish before saving (same transaction).
        var careCase = await cases.GetByIdAsync(commitment.CaseId, cancellationToken);
        await events.PublishAsync(new CommitmentDeclined(
            Guid.NewGuid(), clock.UtcNow, commitment.Id, commitment.CaseId,
            commitment.ProviderId, careCase?.ReportedByActorId ?? Guid.Empty,
            careCase?.PublicLocation.Area ?? string.Empty,
            (await providers.GetByIdAsync(commitment.ProviderId, cancellationToken))?.ActorId
                ?? Guid.Empty), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var provider = await providers.GetByIdAsync(commitment.ProviderId, cancellationToken);
        var logistics = new LogisticsConfirmation(
            "declined",
            "Invitation declined and reserved capacity released. " +
            "Coordination must mobilise another provider for this case.",
            ["No further action for this provider."],
            [LogisticsConfirmation.Summarize(commitment, provider?.DisplayName)]);
        return Result.Success(new CommitmentResponse(
            commitment.Id, commitment.Status, commitment.CaseId, logistics));
    }
}


/// <summary>
/// Proposals beyond what a case still needs for a resource:
/// withdrawn and their reserved capacity released, earliest
/// proposals kept while a remainder exists. Shared by accepting
/// (a duplicate must not stay actionable) and by annulling a
/// second member's report (a cancelled requirement must not
/// stay actionable, Copilot PR #83).
/// </summary>
internal static class SurplusProposals
{
    public static async Task<bool> IsSurplusAsync(
        CareCase careCase, Commitment proposal,
        ICommitmentRepository commitments,
        IProviderRepository providers,
        CancellationToken cancellationToken)
    {
        var resourceByOffer = await ResourceByOfferAsync(
            providers, cancellationToken);
        if (!resourceByOffer.TryGetValue(proposal.OfferId, out var resource))
            return false;
        var caseCommitments = await commitments.ListByCaseIdAsync(
            careCase.Id, cancellationToken);
        var remaining = Remaining(careCase, caseCommitments,
            resourceByOffer, resource);
        return proposal.ReservedQuantity > remaining;
    }

    public static async Task WithdrawAsync(
        CareCase careCase,
        ICommitmentRepository commitments,
        IProviderRepository providers,
        Guid? keepCommitmentId,
        CancellationToken cancellationToken)
    {
        var resourceByOffer = await ResourceByOfferAsync(
            providers, cancellationToken);
        var caseCommitments = await commitments.ListByCaseIdAsync(
            careCase.Id, cancellationToken);
        foreach (var resource in caseCommitments
                     .Where(c => c.Status == CommitmentStatus.Proposed
                         && resourceByOffer.ContainsKey(c.OfferId))
                     .Select(c => resourceByOffer[c.OfferId])
                     .Distinct())
        {
            var remaining = Remaining(careCase, caseCommitments,
                resourceByOffer, resource);
            foreach (var proposed in caseCommitments
                         .Where(c => c.Id != keepCommitmentId
                             && c.Status == CommitmentStatus.Proposed
                             && resourceByOffer.TryGetValue(
                                 c.OfferId, out var r) && r == resource)
                         .OrderBy(c => c.ExpiresAt))
            {
                if (remaining >= proposed.ReservedQuantity)
                {
                    remaining -= proposed.ReservedQuantity;
                    continue;
                }
                // Partial remainder smaller than this proposal:
                // the wave re-proposes the exact remainder later;
                // keeping an oversized proposal actionable is how
                // deliveries for cancelled requirements happen.
                if (proposed.WithdrawAsCovered().IsSuccess)
                    await CommitmentCapacity.ReleaseReservedAsync(
                        proposed, providers, cancellationToken);
            }
        }
    }

    private static async Task<Dictionary<Guid, ResourceType>>
        ResourceByOfferAsync(
            IProviderRepository providers,
            CancellationToken cancellationToken) =>
        (await providers.ListAsync(cancellationToken))
            .SelectMany(p => p.CapacityOffers
                .Select(o => (o.Id, o.Resource)))
            .ToDictionary(x => x.Id, x => x.Resource);

    private static int Remaining(
        CareCase careCase,
        IReadOnlyList<Commitment> caseCommitments,
        Dictionary<Guid, ResourceType> resourceByOffer,
        ResourceType resource)
    {
        var wanted = careCase.Needs
            .Where(n => NeedResourceMap.ResourceFor(n.Type) == resource)
            .Sum(n => n.Quantity);
        var atScene = careCase.ResourcesAtScene
            .Where(r => NeedResourceMap.ResourceFor(r.Type) == resource)
            .Sum(r => r.Quantity);
        var covering = caseCommitments
            .Where(c => c.IsCovering
                && resourceByOffer.TryGetValue(c.OfferId, out var r)
                && r == resource)
            .Sum(c => c.ReservedQuantity);
        return Math.Max(0, wanted - atScene - covering);
    }
}

internal static class CommitmentCapacity
{
    public static async Task ReleaseReservedAsync(
        Commitment commitment, IProviderRepository providers, CancellationToken cancellationToken)
    {
        var provider = await providers.GetByIdAsync(commitment.ProviderId, cancellationToken);
        provider?.ReleaseCapacity(commitment.OfferId, commitment.ReservedQuantity);
    }
}
