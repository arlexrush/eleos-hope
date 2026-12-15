using EleosHope.Application.Abstractions;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Coordination;

public sealed record ExpireCommitmentsCommand(int Limit = 100);

public sealed record ExpireCommitmentsResult(int Expired);

/// <summary>
/// System use case run by the Worker's deadline watcher: expires proposed
/// commitments past their deadline, releases the reserved capacity and
/// publishes <see cref="CommitmentExpired"/> through the outbox. No human
/// actor: this is the coordinator itself acting (the Worker registers
/// <c>SystemCurrentActor</c> for the slices that require one).
///
/// Concurrency: each commitment is claimed with an atomic conditional
/// transition (Proposed -&gt; Expired) inside its own transaction together
/// with the capacity release and the outbox row. Only the watcher that wins
/// the claim releases capacity and publishes the event; a concurrent watcher
/// (or a racing accept/decline) that loses does nothing, and a failure rolls
/// the claim back so the next run retries the whole unit.
/// </summary>
public sealed class ExpireCommitmentsHandler(
    ICommitmentRepository commitments,
    IProviderRepository providers,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    IClock clock)
{
    public async Task<Result<ExpireCommitmentsResult>> HandleAsync(
        ExpireCommitmentsCommand command, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var due = await commitments.ListExpiredProposedAsync(
            now, Math.Clamp(command.Limit, 1, 500), cancellationToken);

        var expired = 0;
        foreach (var commitment in due)
        {
            var won = await unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                if (!await commitments.TryExpireAsync(commitment, now, cancellationToken))
                    return false; // Another watcher/transition won; it owns the side effects.
                await CommitmentCapacity.ReleaseReservedAsync(commitment, providers, cancellationToken);
                await events.PublishAsync(new CommitmentExpired(
                    Guid.NewGuid(), now, commitment.Id, commitment.CaseId, commitment.ProviderId),
                    cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return true;
            }, cancellationToken);
            if (won)
                expired++;
        }

        return Result.Success(new ExpireCommitmentsResult(expired));
    }
}
