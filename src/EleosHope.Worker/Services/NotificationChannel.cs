using EleosHope.Application.Abstractions;
using EleosHope.Domain.Notifications.Aggregates;

namespace EleosHope.Worker.Services;

/// <summary>
/// Delivers a structured notice to its recipient actor. Slice 1 writes it
/// to the actor's inbox in Eleos, where their personal agent collects it
/// via <c>list_my_notifications</c> (Eleos cannot start a chat inside
/// another person's agent). Slice 2 (email, once eleoshope.org exists)
/// plugs in here without touching the handlers. Never include exact
/// locations or identifying data of the person affected.
/// </summary>
public interface INotificationChannel
{
    Task NotifyAsync(ActorNotification notification, CancellationToken cancellationToken = default);
}

/// <summary>
/// Inbox implementation: persists the notice (idempotent per source
/// event) and logs it. The log is a record, not the channel.
/// </summary>
public sealed class InboxNotificationChannel(
    INotificationInbox inbox,
    IUnitOfWork unitOfWork,
    ILogger<InboxNotificationChannel> logger) : INotificationChannel
{
    public async Task NotifyAsync(
        ActorNotification notification, CancellationToken cancellationToken = default)
    {
        var added = await inbox.AddAsync(notification, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Notification [{Kind}] for actor {RecipientActorId}: {Summary} (added: {Added})",
            notification.Kind, notification.RecipientActorId, notification.Summary, added);
    }
}
