using EleosHope.Domain.Notifications.Enums;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Notifications.Aggregates;

/// <summary>
/// One notice waiting in an actor's inbox for their personal agent to
/// collect (Eleos cannot start a chat inside another person's agent, so
/// the notice waits here). Data-minimal: public area only, never an exact
/// location, never identifying data of the person affected.
/// <see cref="SourceEventId"/> is unique so a redelivered integration
/// event can never duplicate the notice.
/// </summary>
public sealed class ActorNotification : AggregateRoot<Guid>
{
    // For EF Core materialisation.
    private ActorNotification() { }

    private ActorNotification(
        Guid id, Guid recipientActorId, NotificationKind kind, Guid sourceEventId,
        Guid? caseId, Guid? commitmentId, string publicArea, string summary,
        string? legsJson, int? reservedQuantity,
        DateTimeOffset createdAt, DateTimeOffset? expiresAt) : base(id)
    {
        RecipientActorId = recipientActorId;
        Kind = kind;
        SourceEventId = sourceEventId;
        CaseId = caseId;
        CommitmentId = commitmentId;
        PublicArea = publicArea;
        Summary = summary;
        LegsJson = legsJson;
        ReservedQuantity = reservedQuantity;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid RecipientActorId { get; private set; }
    public NotificationKind Kind { get; private set; }
    public Guid SourceEventId { get; private set; }
    public Guid? CaseId { get; private set; }
    public Guid? CommitmentId { get; private set; }
    /// <summary>Neighbourhood-level area name; never a street address.</summary>
    public string PublicArea { get; private set; } = string.Empty;
    /// <summary>Human summary in Spanish, ready for the agent to relay.</summary>
    public string Summary { get; private set; } = string.Empty;
    /// <summary>Logistics legs as JSON (owner, description, due date); no locations.</summary>
    public string? LegsJson { get; private set; }
    public int? ReservedQuantity { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>Proposal deadline when the notice announces one.</summary>
    public DateTimeOffset? ExpiresAt { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }
    public bool IsRead => ReadAt is not null;

    public static ActorNotification Create(
        Guid recipientActorId, NotificationKind kind, Guid sourceEventId,
        Guid? caseId, Guid? commitmentId, string publicArea, string summary,
        string? legsJson, int? reservedQuantity,
        DateTimeOffset createdAt, DateTimeOffset? expiresAt) =>
        new(Guid.NewGuid(), recipientActorId, kind, sourceEventId, caseId,
            commitmentId, publicArea, summary, legsJson, reservedQuantity,
            createdAt, expiresAt);

    public void MarkRead(DateTimeOffset now) => ReadAt ??= now;
}
