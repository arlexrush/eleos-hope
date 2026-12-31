using EleosHope.Domain.Coordination.Entities;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Providers.Enums;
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
    /// <summary>When the provider confirmed, through their agent, that the resource left (Arlex, 2026-12-29).</summary>
    public DateTimeOffset? DepartureConfirmedAt { get; private set; }
    /// <summary>When the reporting monitor confirmed, through their agent, that the resource arrived.</summary>
    public DateTimeOffset? ArrivalConfirmedAt { get; private set; }
    /// <summary>Precise pickup address/coords and vehicle declared by
    /// the provider on accepting (Arlex, 2026-12-31), so monitor and
    /// provider see where the resource leaves from and how it travels.
    /// Only ever set on acceptance; never public, never pre-acceptance.</summary>
    public string? PickupAddress { get; private set; }
    public double? PickupLatitude { get; private set; }
    public double? PickupLongitude { get; private set; }
    public TransportMode? Vehicle { get; private set; }
    /// <summary>Still travelling or awaiting a confirmation: proposed, accepted or departure confirmed.</summary>
    public bool IsActive => Status is CommitmentStatus.Proposed
        or CommitmentStatus.Accepted or CommitmentStatus.DepartureConfirmed;
    /// <summary>Counts as covered help: accepted, on its way, arrived or completed.</summary>
    public bool IsCovering => Status is CommitmentStatus.Accepted
        or CommitmentStatus.DepartureConfirmed or CommitmentStatus.ArrivalConfirmed
        or CommitmentStatus.Completed;
    public IReadOnlyCollection<CommitmentLeg> Legs => _legs.AsReadOnly();

    /// <summary>Claims the one-time nearby alert. True only for the first caller.</summary>
    public bool TryMarkNearbyAlertSent(DateTimeOffset now)
    {
        if (Status is not (CommitmentStatus.Accepted or CommitmentStatus.DepartureConfirmed)
            || NearbyAlertSentAt is not null)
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
    public Result Accept(DateTimeOffset now, string? pickupAddress = null,
        double? pickupLatitude = null, double? pickupLongitude = null,
        TransportMode? vehicle = null)
    {
        if ((pickupLatitude is null) != (pickupLongitude is null)
            || pickupLatitude is < -90 or > 90 || pickupLongitude is < -180 or > 180)
            return Result.Failure(new Error("commitment.pickup",
                "Pickup coordinates must come as a valid latitude/longitude pair."));
        if (vehicle is { } mode && !Enum.IsDefined(mode))
            return Result.Failure(new Error("commitment.vehicle", "Unknown vehicle type."));
        if (Status != CommitmentStatus.Proposed)
            return Result.Failure(new Error("commitment.state", "Only a proposed commitment can be accepted."));
        if (now > ExpiresAt)
        {
            Status = CommitmentStatus.Expired;
            Raise(new CommitmentExpired(Id, CaseId, ProviderId));
            return Result.Failure(new Error("commitment.expired", "Commitment has expired."));
        }
        Status = CommitmentStatus.Accepted;
        PickupAddress = string.IsNullOrWhiteSpace(pickupAddress) ? null : pickupAddress.Trim();
        PickupLatitude = pickupLatitude;
        PickupLongitude = pickupLongitude;
        Vehicle = vehicle;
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

    /// <summary>
    /// Withdraws a still-proposed commitment because the need it was
    /// proposed for is already covered (another provider accepted, or
    /// it duplicated a proposal to the same provider). Terminal like
    /// expiry, so it can never be accepted afterwards and its proposal
    /// notice stops being actionable; no CommitmentExpired domain
    /// event, because nothing timed out and coordination must not
    /// treat the provider as silent.
    /// </summary>
    public Result WithdrawAsCovered()
    {
        if (Status != CommitmentStatus.Proposed)
            return Result.Failure(new Error("commitment.state", "Only a proposed commitment can be withdrawn."));
        Status = CommitmentStatus.Expired;
        return Result.Success();
    }

    public Result Decline()
    {
        if (Status != CommitmentStatus.Proposed)
            return Result.Failure(new Error("commitment.state", "Only a proposed commitment can be declined."));
        Status = CommitmentStatus.Declined;
        return Result.Success();
    }

    /// <summary>
    /// Provider confirms the resource left (Arlex, 2026-12-29).
    /// Idempotent: confirming again (or after arrival) succeeds without
    /// changing anything, so callers publish no duplicate notification.
    /// Returns true only when this call made the transition.
    /// </summary>
    public Result<bool> ConfirmDeparture(DateTimeOffset now)
    {
        if (Status is CommitmentStatus.DepartureConfirmed
            or CommitmentStatus.ArrivalConfirmed or CommitmentStatus.Completed)
            return Result.Success(false);
        if (Status != CommitmentStatus.Accepted)
            return Result.Failure<bool>(new Error("commitment.state",
                "Only an accepted commitment can confirm departure."));
        Status = CommitmentStatus.DepartureConfirmed;
        DepartureConfirmedAt = now;
        return Result.Success(true);
    }

    /// <summary>
    /// Reporting monitor confirms the resource arrived. Allowed from
    /// Accepted too: if the provider forgot to confirm departure, the
    /// monitor at the scene must never be stuck. Idempotent like
    /// departure; true only when this call made the transition.
    /// </summary>
    public Result<bool> ConfirmArrival(DateTimeOffset now)
    {
        if (Status is CommitmentStatus.ArrivalConfirmed or CommitmentStatus.Completed)
            return Result.Success(false);
        if (Status is not (CommitmentStatus.Accepted or CommitmentStatus.DepartureConfirmed))
            return Result.Failure<bool>(new Error("commitment.state",
                "Only an accepted or departed commitment can confirm arrival."));
        Status = CommitmentStatus.ArrivalConfirmed;
        ArrivalConfirmedAt = now;
        return Result.Success(true);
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
