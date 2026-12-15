using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Coordination;

public sealed record AcceptCommitmentCommand(Guid CommitmentId);

public sealed record DeclineInvitationCommand(Guid CommitmentId);

public sealed record CommitmentResponse(Guid CommitmentId, CommitmentStatus Status);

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
            ActorRole.Provider, ActorRole.Monitor, ActorRole.Coordinator);
        if (authorized.IsFailure)
            return Result.Failure<Commitment>(authorized.Error);

        var commitment = await commitments.GetByIdAsync(commitmentId, cancellationToken);
        if (commitment is null)
            return Result.Failure<Commitment>(ApplicationErrors.NotFound("Commitment"));

        var provider = await providers.GetByIdAsync(commitment.ProviderId, cancellationToken);
        if (provider is null)
            return Result.Failure<Commitment>(ApplicationErrors.NotFound("Provider"));
        if (provider.ActorId != current.ActorId && current.Role != ActorRole.Administrator)
            return Result.Failure<Commitment>(
                ApplicationErrors.Forbidden("Only the invited provider can respond to this commitment."));

        return Result.Success(commitment);
    }
}

public sealed class AcceptCommitmentHandler(
    ICommitmentRepository commitments,
    IProviderRepository providers,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<CommitmentResponse>> HandleAsync(
        AcceptCommitmentCommand command, CancellationToken cancellationToken = default)
    {
        var loaded = await CommitmentResponder.LoadForResponderAsync(
            command.CommitmentId, commitments, providers, current, cancellationToken);
        if (loaded.IsFailure)
            return Result.Failure<CommitmentResponse>(loaded.Error);

        var commitment = loaded.Value;
        var now = clock.UtcNow;
        var accepted = commitment.Accept(now);
        if (commitment.Status == CommitmentStatus.Expired)
            await CommitmentCapacity.ReleaseReservedAsync(commitment, providers, cancellationToken);
        // Outbox: publish before saving so the event row shares the transaction.
        if (accepted.IsSuccess)
            await events.PublishAsync(new CommitmentAccepted(
                Guid.NewGuid(), now, commitment.Id, commitment.CaseId, commitment.ProviderId), cancellationToken);
        // Save even on expiry: the aggregate moved to Expired and that must persist.
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (accepted.IsFailure)
            return Result.Failure<CommitmentResponse>(accepted.Error);
        return Result.Success(new CommitmentResponse(commitment.Id, commitment.Status));
    }
}

public sealed class DeclineInvitationHandler(
    ICommitmentRepository commitments,
    IProviderRepository providers,
    IUnitOfWork unitOfWork,
    ICurrentActor current)
{
    public async Task<Result<CommitmentResponse>> HandleAsync(
        DeclineInvitationCommand command, CancellationToken cancellationToken = default)
    {
        var loaded = await CommitmentResponder.LoadForResponderAsync(
            command.CommitmentId, commitments, providers, current, cancellationToken);
        if (loaded.IsFailure)
            return Result.Failure<CommitmentResponse>(loaded.Error);

        var commitment = loaded.Value;
        var declined = commitment.Decline();
        if (declined.IsFailure)
            return Result.Failure<CommitmentResponse>(declined.Error);

        await CommitmentCapacity.ReleaseReservedAsync(commitment, providers, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success(new CommitmentResponse(commitment.Id, commitment.Status));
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
