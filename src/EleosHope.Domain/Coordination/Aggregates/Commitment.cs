using EleosHope.Domain.Coordination.Entities;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Coordination.Events;
using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Domain.Coordination.Aggregates;

/// <summary>A provider's promise to apply a resource to a case, possibly in several legs.</summary>
public sealed class Commitment : AggregateRoot<Guid>
{
    private readonly List<CommitmentLeg> _legs = [];

    // For EF Core materialisation.
    private Commitment() { }

    private Commitment(Guid id, Guid caseId, Guid providerId, Guid offerId, int reservedQuantity, DateTimeOffset expiresAt) : base(id)
    {
        CaseId = caseId;
        ProviderId = providerId;
        OfferId = offerId;
        ReservedQuantity = reservedQuantity;
        ExpiresAt = expiresAt;
        Status = CommitmentStatus.Proposed;
    }

    public Guid CaseId { get; private set; }
    public Guid ProviderId { get; private set; }
    public Guid OfferId { get; private set; }
    public int ReservedQuantity { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public CommitmentStatus Status { get; private set; }
    /// <summary>
    /// When the monitor was alerted that this resource entered the
    /// nearby radius (Arlex, 2026-12-20). Persisted so the alert fires
    /// exactly once per commitment, however often the provider's
    /// on-duty position updates afterwards.
    /// </summary>
    public DateTimeOffset? NearbyAlertSentAt { get; private set; }
    public IReadOnlyCollection<CommitmentLeg> Legs => _legs.AsReadOnly();

    /// <summary>Claims the one-time nearby alert. True only for the first caller.</summary>
    public bool TryMarkNearbyAlertSent(DateTimeOffset now)
    {
        if (Status != CommitmentStatus.Accepted || NearbyAlertSentAt is not null)
            return false;
        NearbyAlertSentAt = now;
        return true;
    }

    public static Commitment Propose(Guid caseId, Guid providerId, Guid offerId, int reservedQuantity, DateTimeOffset expiresAt) =>
        new(Guid.NewGuid(), caseId, providerId, offerId, reservedQuantity, expiresAt);

    public Result AddLeg(Guid ownerActorId, string description, DateTimeOffset dueAt)
    {
        if (Status is CommitmentStatus.Declined or CommitmentStatus.Expired or CommitmentStatus.Completed)
            return Result.Failure(new Error("commitment.closed", "Cannot add legs to a closed commitment."));
        if (string.IsNullOrWhiteSpace(description))
            return Result.Failure(new Error("commitment.leg", "Leg description is required."));
        _legs.Add(new CommitmentLeg(Guid.NewGuid(), ownerActorId, description.Trim(), dueAt));
        return Result.Success();
    }

    /// <summary>Invariant: an expired commitment can never be accepted.</summary>
    public Result Accept(DateTimeOffset now)
    {
        if (Status != CommitmentStatus.Proposed)
            return Result.Failure(new Error("commitment.state", "Only a proposed commitment can be accepted."));
        if (now > ExpiresAt)
        {
            Status = CommitmentStatus.Expired;
            Raise(new CommitmentExpired(Id, CaseId, ProviderId));
            return Result.Failure(new Error("commitment.expired", "Commitment has expired."));
        }
        Status = CommitmentStatus.Accepted;
        Raise(new CommitmentAccepted(Id, CaseId, ProviderId));
        return Result.Success();
    }

    /// <summary>Expires a still-proposed commitment whose deadline has passed (deadline watcher).</summary>
    public Result Expire(DateTimeOffset now)
    {
        if (Status != CommitmentStatus.Proposed)
            return Result.Failure(new Error("commitment.state", "Only a proposed commitment can expire."));
        if (now <= ExpiresAt)
            return Result.Failure(new Error("commitment.not_due", "Commitment deadline has not passed yet."));
        Status = CommitmentStatus.Expired;
        Raise(new CommitmentExpired(Id, CaseId, ProviderId));
        return Result.Success();
    }

    public Result Decline()
    {
        if (Status != CommitmentStatus.Proposed)
            return Result.Failure(new Error("commitment.state", "Only a proposed commitment can be declined."));
        Status = CommitmentStatus.Declined;
        return Result.Success();
    }

    public Result CompleteLeg(Guid legId)
    {
        var leg = _legs.FirstOrDefault(l => l.Id == legId);
        if (leg is null)
            return Result.Failure(new Error("commitment.leg_not_found", "Leg not found."));
        leg.MarkDone();
        if (_legs.All(l => l.Status == LegStatus.Done))
            Status = CommitmentStatus.Completed;
        return Result.Success();
    }
}
