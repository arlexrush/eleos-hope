using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Coordination;

public sealed record CommitmentLegInput(Guid OwnerActorId, string Description, DateTimeOffset DueAt);

public sealed record ReserveResourceCommand(
    Guid CaseId,
    Guid ProviderId,
    Guid OfferId,
    int Quantity,
    IReadOnlyList<CommitmentLegInput> Legs,
    DateTimeOffset ExpiresAt);

public sealed record ReserveResourceResponse(
    Guid CommitmentId, CommitmentStatus Status, DateTimeOffset ExpiresAt,
    LogisticsConfirmation Logistics);

/// <summary>
/// Eleos_Coordinador (the coordinating software) reserves provider capacity for a case and proposes the
/// commitment with its logistics legs. The provider still has to accept.
/// </summary>
public sealed class ReserveResourceHandler(
    ICareCaseRepository cases,
    IProviderRepository providers,
    ICommitmentRepository commitments,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<ReserveResourceResponse>> HandleAsync(
        ReserveResourceCommand command, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CoordinationManage, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<ReserveResourceResponse>(authorized.Error);

        if (command.Legs.Count == 0 || command.Legs.Any(l => string.IsNullOrWhiteSpace(l.Description)))
            return Result.Failure<ReserveResourceResponse>(
                ApplicationErrors.Validation("A commitment needs at least one leg with a description."));
        if (command.ExpiresAt <= clock.UtcNow)
            return Result.Failure<ReserveResourceResponse>(
                ApplicationErrors.Validation("Commitment expiry must be in the future."));

        var careCase = await cases.GetByIdAsync(command.CaseId, cancellationToken);
        if (careCase is null)
            return Result.Failure<ReserveResourceResponse>(ApplicationErrors.NotFound("Case"));
        if (careCase.Status == CaseStatus.Closed)
            return Result.Failure<ReserveResourceResponse>(
                new Error("case.closed", "Cannot reserve resources for a closed case."));

        var provider = await providers.GetByIdAsync(command.ProviderId, cancellationToken);
        if (provider is null)
            return Result.Failure<ReserveResourceResponse>(ApplicationErrors.NotFound("Provider"));

        // Coordination by layers (ontology Slice 4): even a manual
        // reserve cannot send an incident to a provider outside the
        // layers and territory that attend it.
        if (!provider.CanAttend(careCase.EventType,
                careCase.AttendingLayers(), careCase.Territory))
            return Result.Failure<ReserveResourceResponse>(new Error(
                "provider.layer_territory",
                "This provider does not attend the layers or territory " +
                "of this incident; Eleos does not notify who does not correspond."));

        var reserved = provider.ReserveCapacity(command.OfferId, command.Quantity);
        if (reserved.IsFailure)
            return Result.Failure<ReserveResourceResponse>(reserved.Error);

        var commitment = Commitment.Propose(command.CaseId, command.ProviderId, command.OfferId, command.Quantity, command.ExpiresAt);
        foreach (var leg in command.Legs)
        {
            var added = commitment.AddLeg(leg.OwnerActorId, leg.Description, leg.DueAt);
            if (added.IsFailure)
            {
                provider.ReleaseCapacity(command.OfferId, command.Quantity);
                return Result.Failure<ReserveResourceResponse>(added.Error);
            }
        }

        await commitments.AddAsync(commitment, cancellationToken);
        // Outbox: publish before saving so the event row shares the
        // transaction. The Worker turns it into a notice in the provider
        // actor's inbox (commitment id + legs, public area only).
        await events.PublishAsync(new CommitmentProposed(
            Guid.NewGuid(), clock.UtcNow, commitment.Id, commitment.CaseId,
            commitment.ProviderId, provider.ActorId,
            careCase.PublicLocation.Area, commitment.ReservedQuantity,
            commitment.ExpiresAt,
            commitment.Legs.Select(l => new CommitmentLegEvent(
                l.OwnerActorId, l.Description, l.DueAt)).ToList(),
            Resource: provider.CapacityOffers
                .FirstOrDefault(o => o.Id == commitment.OfferId)?.Resource.ToString() ?? ""),
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var summary = LogisticsConfirmation.Summarize(commitment, provider.DisplayName);
        var logistics = new LogisticsConfirmation(
            "resources_proposed",
            "Capacity reserved and commitment proposed. It is confirmed " +
            "only when the provider accepts before the deadline; legs say " +
            "who does what and by when.",
            ["Wait for the provider to accept or decline.",
             "If it expires, capacity is released and another provider must be mobilised."],
            [summary]);
        return Result.Success(new ReserveResourceResponse(
            commitment.Id, commitment.Status, commitment.ExpiresAt, logistics));
    }
}
