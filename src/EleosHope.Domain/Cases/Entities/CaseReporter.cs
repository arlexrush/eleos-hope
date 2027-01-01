using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.Entities;

/// <summary>
/// One person who reported this incident (ontology Slice 3, family
/// layer). A household may self-report through several members, each
/// through their own agent; when the server unifies those reports
/// into one case, every reporter stays attached to the unified case
/// so each of them keeps seeing it in their console and can follow
/// it up. The first reporter is also
/// <see cref="Aggregates.CareCase.ReportedByActorId"/>.
/// </summary>
public sealed class CaseReporter : Entity<Guid>
{
    // For EF Core materialisation.
    private CaseReporter() { }

    internal CaseReporter(
        Guid id, Guid actorId, DateTimeOffset reportedAt,
        FamilyLink? link = null) : base(id)
    {
        ActorId = actorId;
        ReportedAt = reportedAt;
        Link = link;
    }

    public Guid ActorId { get; private set; }
    public DateTimeOffset ReportedAt { get; private set; }
    /// <summary>Link with the family declared at report time
    /// (family layer, Arlex 2027-01-01); null for other layers and
    /// for reports made before the question existed. Declaration
    /// alone never verified anyone: being a reporter of this case
    /// is the verified association.</summary>
    public FamilyLink? Link { get; private set; }
}
