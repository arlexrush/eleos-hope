using EleosHope.Domain.Audit.Enums;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Notifications.Enums;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Audit.Aggregates;

/// <summary>
/// Append-only audit record of one resource movement confirmation
/// (Arlex, 2026-12-29: «El servidor deberia registrar las
/// confirmaciones, es importante por muchas razones entre ellas,
/// auditoria y seguimiento»).
///
/// One entry per real state transition: who confirmed (actor and the
/// capacity they acted in), which commitment/resource offer and case,
/// previous and new status, server timestamp, channel, and the
/// notification event generated with its recipient. Idempotent repeats
/// create NO second entry: the audit records transitions that
/// happened, not attempts, and a unique index on
/// (CommitmentId, Kind) enforces exactly one confirmation record per
/// commitment and kind even under concurrency.
///
/// Immutability is layered: no setters or mutating methods here, the
/// application port exposes append/read only, the DbContext refuses
/// updates/deletes of these entries, and a PostgreSQL trigger created
/// by the migration rejects UPDATE/DELETE at the database itself.
/// Data-minimal: ids and states only, never locations or data of the
/// person affected.
/// </summary>
public sealed class ConfirmationAuditEntry : AggregateRoot<Guid>
{
    // For EF Core materialisation.
    private ConfirmationAuditEntry() { }

    private ConfirmationAuditEntry(
        Guid id, ConfirmationKind kind, Guid commitmentId, Guid caseId,
        Guid providerId, Guid offerId, Guid confirmedByActorId,
        ConfirmerRole confirmerRole, CommitmentStatus previousStatus,
        CommitmentStatus newStatus, DateTimeOffset occurredAt,
        ConfirmationChannel channel, Guid notificationEventId,
        NotificationKind notificationKind, Guid notificationRecipientActorId)
        : base(id)
    {
        Kind = kind;
        CommitmentId = commitmentId;
        CaseId = caseId;
        ProviderId = providerId;
        OfferId = offerId;
        ConfirmedByActorId = confirmedByActorId;
        ConfirmerRole = confirmerRole;
        PreviousStatus = previousStatus;
        NewStatus = newStatus;
        OccurredAt = occurredAt;
        Channel = channel;
        NotificationEventId = notificationEventId;
        NotificationKind = notificationKind;
        NotificationRecipientActorId = notificationRecipientActorId;
    }

    public ConfirmationKind Kind { get; private set; }
    public Guid CommitmentId { get; private set; }
    public Guid CaseId { get; private set; }
    public Guid ProviderId { get; private set; }
    /// <summary>The published resource/service offer being moved.</summary>
    public Guid OfferId { get; private set; }
    public Guid ConfirmedByActorId { get; private set; }
    public ConfirmerRole ConfirmerRole { get; private set; }
    public CommitmentStatus PreviousStatus { get; private set; }
    public CommitmentStatus NewStatus { get; private set; }
    /// <summary>Server clock at the transition; never client-supplied.</summary>
    public DateTimeOffset OccurredAt { get; private set; }
    public ConfirmationChannel Channel { get; private set; }
    /// <summary>Integration event published in the same transaction.</summary>
    public Guid NotificationEventId { get; private set; }
    public NotificationKind NotificationKind { get; private set; }
    public Guid NotificationRecipientActorId { get; private set; }

    public static ConfirmationAuditEntry Record(
        ConfirmationKind kind, Guid commitmentId, Guid caseId,
        Guid providerId, Guid offerId, Guid confirmedByActorId,
        ConfirmerRole confirmerRole, CommitmentStatus previousStatus,
        CommitmentStatus newStatus, DateTimeOffset occurredAt,
        ConfirmationChannel channel, Guid notificationEventId,
        NotificationKind notificationKind, Guid notificationRecipientActorId) =>
        new(Guid.NewGuid(), kind, commitmentId, caseId, providerId, offerId,
            confirmedByActorId, confirmerRole, previousStatus, newStatus,
            occurredAt, channel, notificationEventId, notificationKind,
            notificationRecipientActorId);
}
