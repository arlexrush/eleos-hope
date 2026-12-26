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

public sealed record CommitmentResponse(
    Guid CommitmentId, CommitmentStatus Status, Guid CaseId,
    LogisticsConfirmation Logistics);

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
        var accepted = commitment.Accept(now);
        if (commitment.Status == CommitmentStatus.Expired)
            await CommitmentCapacity.ReleaseReservedAsync(commitment, providers, cancellationToken);
        // Outbox: publish before saving so the event row shares the transaction.
        var provider = await providers.GetByIdAsync(commitment.ProviderId, cancellationToken);
        if (accepted.IsSuccess)
        {
            var careCase = await cases.GetByIdAsync(commitment.CaseId, cancellationToken);
            await events.PublishAsync(new CommitmentAccepted(
                Guid.NewGuid(), now, commitment.Id, commitment.CaseId, commitment.ProviderId,
                careCase?.ReportedByActorId ?? Guid.Empty,
                careCase?.PublicLocation.Area ?? string.Empty,
                provider?.ActorId ?? Guid.Empty), cancellationToken);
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
            commitment.Id, commitment.Status, commitment.CaseId, logistics));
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
