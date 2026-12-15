using EleosHope.Application.Abstractions;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Coordination;

public sealed record ExpireCommitmentsCommand(int Limit = 100);

public sealed record ExpireCommitmentsResult(int Expired);

/// <summary>
/// System use case run by the Worker's deadline watcher: expires proposed
/// commitments past their deadline, releases the reserved capacity and
/// publishes <see cref="CommitmentExpired"/> through the outbox (same
/// transaction). No current actor: this is the coordinator itself acting.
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
            if (commitment.Expire(now).IsFailure)
                continue; // Raced with accept/decline; the other transition wins.
            await CommitmentCapacity.ReleaseReservedAsync(commitment, providers, cancellationToken);
            await events.PublishAsync(new CommitmentExpired(
                Guid.NewGuid(), now, commitment.Id, commitment.CaseId, commitment.ProviderId),
                cancellationToken);
            expired++;
        }

        if (expired > 0)
            await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success(new ExpireCommitmentsResult(expired));
    }
}
