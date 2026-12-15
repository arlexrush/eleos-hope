using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.Entities;

public sealed class Observation : Entity<Guid>
{
    internal Observation(Guid id, Guid reportedByActorId, DateTimeOffset observedAt, string description)
        : base(id)
    {
        ReportedByActorId = reportedByActorId;
        ObservedAt = observedAt;
        Description = description;
    }

    public Guid ReportedByActorId { get; }
    public DateTimeOffset ObservedAt { get; }
    public string Description { get; }
}
