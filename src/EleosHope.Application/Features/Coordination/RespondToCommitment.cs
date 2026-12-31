using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Cases.Aggregates;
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
    /// Withdraws still-proposed commitments for the same resource
    /// beyond what the case still needs after this acceptance —
    /// duplicates to the same provider included. Earliest proposals
    /// are kept while a remainder exists; the rest become terminal
    /// and release their reserved capacity, so a second acceptance
    /// of an already-covered need is impossible.
    /// </summary>
    private async Task WithdrawSurplusProposalsAsync(
        CareCase careCase, Commitment accepted, CancellationToken cancellationToken)
    {
        var allProviders = await providers.ListAsync(cancellationToken);
        var resourceByOffer = allProviders
            .SelectMany(p => p.CapacityOffers.Select(o => (o.Id, o.Resource)))
            .ToDictionary(x => x.Id, x => x.Resource);
        if (!resourceByOffer.TryGetValue(accepted.OfferId, out var resource))
            return;

        var wanted = careCase.Needs
            .Where(n => NeedResourceMap.ResourceFor(n.Type) == resource)
            .Sum(n => n.Quantity);
        var atScene = careCase.ResourcesAtScene
            .Where(r => NeedResourceMap.ResourceFor(r.Type) == resource)
            .Sum(r => r.Quantity);
        var caseCommitments = await commitments.ListByCaseIdAsync(
            careCase.Id, cancellationToken);
        bool SameResource(Commitment c) =>
            resourceByOffer.TryGetValue(c.OfferId, out var r) && r == resource;
        var covering = caseCommitments
            .Where(c => SameResource(c) && c.IsCovering)
            .Sum(c => c.ReservedQuantity);
        var remaining = Math.Max(0, wanted - atScene - covering);

        foreach (var proposed in caseCommitments
                     .Where(c => c.Id != accepted.Id
                         && c.Status == CommitmentStatus.Proposed
                         && SameResource(c))
                     .OrderBy(c => c.ExpiresAt))
        {
            if (remaining >= proposed.ReservedQuantity)
            {
                remaining -= proposed.ReservedQuantity;
                continue;
            }
            // Partial remainder smaller than this proposal: the wave
            // re-proposes the exact remainder later; keeping an
            // oversized duplicate actionable is how double deliveries
            // happen.
            if (proposed.WithdrawAsCovered().IsSuccess)
                await CommitmentCapacity.ReleaseReservedAsync(
                    proposed, providers, cancellationToken);
        }
    }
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


internal static class CommitmentCapacity
{
    public static async Task ReleaseReservedAsync(
        Commitment commitment, IProviderRepository providers, CancellationToken cancellationToken)
    {
        var provider = await providers.GetByIdAsync(commitment.ProviderId, cancellationToken);
        provider?.ReleaseCapacity(commitment.OfferId, commitment.ReservedQuantity);
    }
}
