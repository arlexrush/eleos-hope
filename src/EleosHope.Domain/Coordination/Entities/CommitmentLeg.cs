using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Coordination.Entities;

/// <summary>One leg of a logistics chain, with a single owner and a deadline.</summary>
public sealed class CommitmentLeg : Entity<Guid>
{
    // For EF Core materialisation.
    protected CommitmentLeg() { }

    internal CommitmentLeg(Guid id, Guid ownerActorId, string description, DateTimeOffset dueAt) : base(id)
    {
        OwnerActorId = ownerActorId;
        Description = description;
        DueAt = dueAt;
        Status = LegStatus.Pending;
    }

    public Guid OwnerActorId { get; private set; }
    public string Description { get; private set; } = null!;
    public DateTimeOffset DueAt { get; private set; }
    public LegStatus Status { get; private set; }

    internal void MarkDone() => Status = LegStatus.Done;
    internal void MarkFailed() => Status = LegStatus.Failed;
}
