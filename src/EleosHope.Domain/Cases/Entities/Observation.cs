using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.Entities;

public sealed class Observation : Entity<Guid>
{
    // For EF Core materialisation.
    protected Observation() { }

    internal Observation(Guid id, Guid reportedByActorId, DateTimeOffset observedAt, string description)
        : base(id)
    {
        ReportedByActorId = reportedByActorId;
        ObservedAt = observedAt;
        Description = description;
    }

    public Guid ReportedByActorId { get; private set; }
    public DateTimeOffset ObservedAt { get; private set; }
    public string Description { get; private set; } = null!;
}
