using EleosHope.Application.Abstractions;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Notifications.Enums;

namespace EleosHope.Application.Features.Notifications;

/// <summary>
/// Recovery sweep (real failure 2026-12-30): a commitment was proposed
/// and visible in the provider's incidents, but no notice ever reached
/// their inbox — the CommitmentProposed handler could not be built by
/// Wolverine (typed-HttpClient factory in its dependency chain) and the
/// message dead-lettered. Dead-lettered events are not redelivered, so
/// every still-proposed commitment without its notice gets the proposal
/// event re-emitted through the outbox. The inbox dedupes by
/// (commitment, kind), so if the original delivery lands after all, the
/// provider still gets exactly one notice. Idempotent and safe to run
/// on every deadline-watcher tick.
/// </summary>
public sealed class EnsureProposalNoticesHandler(
    ICommitmentRepository commitments,
    IProviderRepository providers,
    ICareCaseRepository cases,
    INotificationInbox inbox,
    IEventPublisher events,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    private static readonly NotificationKind[] ProposalKinds =
        [NotificationKind.CommitmentProposed, NotificationKind.ReporterOwnOfferProposed];

    /// <summary>Returns how many missing proposal notices were re-emitted.</summary>
    public async Task<int> HandleAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var recovered = 0;
        foreach (var commitment in await commitments.ListActiveAsync(cancellationToken))
        {
            if (commitment.Status != CommitmentStatus.Proposed
                || commitment.ExpiresAt <= now)
                continue;
            if (await inbox.ExistsForCommitmentAsync(
                    commitment.Id, ProposalKinds, cancellationToken))
                continue;
            var provider = await providers.GetByIdAsync(
                commitment.ProviderId, cancellationToken);
            var careCase = await cases.GetByIdAsync(
                commitment.CaseId, cancellationToken);
            if (provider is null || careCase is null)
                continue;
            await events.PublishAsync(new CommitmentProposed(
                Guid.NewGuid(), now, commitment.Id, commitment.CaseId,
                commitment.ProviderId, provider.ActorId,
                careCase.PublicLocation.Area, commitment.ReservedQuantity,
                commitment.ExpiresAt,
                commitment.Legs.Select(l => new CommitmentLegEvent(
                    l.OwnerActorId, l.Description, l.DueAt)).ToList(),
                ReporterOwnOffer: careCase.ReportedByActorId == provider.ActorId,
                Resource: provider.CapacityOffers
                    .FirstOrDefault(o => o.Id == commitment.OfferId)
                    ?.Resource.ToString() ?? ""),
                cancellationToken);
            recovered++;
        }
        if (recovered > 0)
            await unitOfWork.SaveChangesAsync(cancellationToken);
        return recovered;
    }
}
