using EleosHope.Domain.Notifications.Aggregates;
using EleosHope.Domain.Notifications.Enums;

namespace EleosHope.Application.Abstractions;

/// <summary>
/// Per-actor notification inbox port. The Worker writes notices here when
/// integration events land; the actor's personal agent collects them via
/// the <c>list_my_notifications</c> MCP tool. Implementations live in
/// Infrastructure; handlers depend only on this port.
/// </summary>
public interface INotificationInbox
{
    /// <summary>
    /// Adds a notice unless one already exists for its source event
    /// (idempotent under at-least-once delivery). Returns true when added.
    /// </summary>
    Task<bool> AddAsync(ActorNotification notification, CancellationToken cancellationToken = default);

    /// <summary>
    /// True when a notice of any of <paramref name="kinds"/> already
    /// exists for the commitment (recovery sweep: a proposed commitment
    /// without its notice gets the event re-emitted, never duplicated).
    /// </summary>
    Task<bool> ExistsForCommitmentAsync(
        Guid commitmentId, IReadOnlyCollection<NotificationKind> kinds,
        CancellationToken cancellationToken = default);

    /// <summary>Newest first; unread only unless <paramref name="includeRead"/>.</summary>
    Task<IReadOnlyList<ActorNotification>> ListForActorAsync(
        Guid recipientActorId, bool includeRead, int limit,
        CancellationToken cancellationToken = default);

    /// <summary>Marks the actor's own notices read; returns how many changed.</summary>
    Task<int> MarkReadAsync(
        Guid recipientActorId, IReadOnlyCollection<Guid> notificationIds,
        DateTimeOffset now, CancellationToken cancellationToken = default);
}
