using EleosHope.Application.Abstractions;
using EleosHope.Domain.Notifications.Aggregates;

namespace EleosHope.Worker.Services;

/// <summary>
/// Delivers a structured notice to its recipient actor. Slice 1 writes it
/// to the actor's inbox in Eleos, where their personal agent collects it
/// via <c>list_my_notifications</c> (Eleos cannot start a chat inside
/// another person's agent). Slice 2 adds email on the same channel:
/// develop sends from a test account with tunnel links, production from
/// @eleoshope.org, switched only by .env. Never include exact locations
/// or identifying data of the person affected.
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
    INotificationEmailSender email,
    IUnitOfWork unitOfWork,
    ILogger<InboxNotificationChannel> logger) : INotificationChannel
{
    public async Task NotifyAsync(
        ActorNotification notification, CancellationToken cancellationToken = default)
    {
        // Inbox first: it is the source of truth and idempotent per
        // source event, so an email failure can never lose the notice
        // and a Worker retry never duplicates it.
        var added = await inbox.AddAsync(notification, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Notification [{Kind}] for actor {RecipientActorId}: {Summary} (added: {Added})",
            notification.Kind, notification.RecipientActorId, notification.Summary, added);

        try
        {
            await email.SendAsync(notification, cancellationToken);
        }
        catch (Exception ex)
        {
            // Logged, then rethrown: Wolverine cooldown retries redeliver
            // the event, the inbox dedupes, and the mail is retried until
            // it lands or the message dead-letters.
            logger.LogError(ex,
                "Notification email [{Kind}] for actor {RecipientActorId} failed; Worker will retry.",
                notification.Kind, notification.RecipientActorId);
            throw;
        }
    }
}
