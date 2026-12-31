using System.ComponentModel;
using EleosHope.Application.Features.Notifications;
using ModelContextProtocol.Server;

namespace EleosHope.McpTools.Tools;

/// <summary>
/// The actor's notification inbox. Eleos cannot start a chat inside a
/// person's agent, so notices wait here and the agent collects them:
/// check on connect and periodically during the session, then present
/// proposals/confirmations in human language.
/// </summary>
[McpServerToolType]
public sealed class NotificationTools(
    ListMyNotificationsHandler listMyNotifications,
    MarkNotificationsReadHandler markNotificationsRead,
    LinkTelegramHandler linkTelegram)
{
    [McpServerTool(Name = "list_my_notifications"), Description(
        "List your pending Eleos notices, newest first: commitment proposals " +
        "for providers (with the commitmentId and logistics legs needed to " +
        "accept_commitment or decline_invitation before the deadline) and " +
        "logistics confirmations for monitors. Check on connect and " +
        "periodically during the session; relay each notice to your person " +
        "in human language, then mark it read. Proposal notices whose " +
        "commitment already expired, was declined, accepted or withdrawn " +
        "are not shown as actionable (includeRead shows them as history " +
        "with commitmentStatus). Public area only, never an exact " +
        "location: the exact meeting point arrives with accept_commitment.")]
    public async Task<string> ListMyNotifications(
        [Description("Include already-read notices too.")] bool includeRead = false,
        [Description("Maximum notices to return (1-50).")] int limit = 20,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await listMyNotifications.HandleAsync(
            new ListMyNotificationsQuery(includeRead, limit), cancellationToken));

    [McpServerTool(Name = "mark_notifications_read"), Description(
        "Mark your own notices as read after relaying them to your person.")]
    public async Task<string> MarkNotificationsRead(
        [Description("Notification ids to mark read.")] Guid[] notificationIds,
        CancellationToken cancellationToken = default)
    {
        var result = await markNotificationsRead.HandleAsync(
            new MarkNotificationsReadCommand(notificationIds), cancellationToken);
        return ToolSupport.Ok(result, new { markedRead = result.IsSuccess ? result.Value : 0 });
    }

    [McpServerTool(Name = "link_telegram"), Description(
        "Link your person's Telegram chat so Eleos notices also arrive " +
        "there, with Acepto/No puedo buttons on commitment proposals. " +
        "Returns a one-time https://t.me link (valid 30 minutes): give " +
        "it to your person to open and press Start. The button answer " +
        "in Telegram is their own explicit yes/no. If Telegram is not " +
        "enabled yet, say so plainly; inbox and email keep working.")]
    public async Task<string> LinkTelegram(CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await linkTelegram.HandleAsync(cancellationToken));
}
