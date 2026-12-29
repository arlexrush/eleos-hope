using System.Text;
using System.Text.Json;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Notifications;
using EleosHope.Domain.Notifications.Aggregates;
using EleosHope.Domain.Notifications.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EleosHope.Infrastructure.Telegram;

/// <summary>
/// Telegram implementation of <see cref="INotificationTelegramSender"/>.
/// Same data-minimal human summary as inbox/email: public area only,
/// never an exact location, never identifying data of the person
/// affected. Commitment proposals carry Acepto/No puedo buttons; the
/// exact place reaches the provider only after accepting, through the
/// existing logistics channels. Disabled/unconfigured or unlinked
/// actor returns false and breaks nothing, exactly like email.
/// </summary>
public sealed class TelegramNotificationSender(
    IActorRepository actors,
    ITelegramBotClient bot,
    IOptions<TelegramOptions> options,
    ILogger<TelegramNotificationSender> logger) : INotificationTelegramSender
{
    public async Task<bool> SendAsync(
        ActorNotification notification, CancellationToken cancellationToken = default)
    {
        if (!options.Value.IsConfigured)
            return false;

        var actor = await actors.GetByIdAsync(notification.RecipientActorId, cancellationToken);
        if (actor?.TelegramChatId is not { } chatId)
        {
            logger.LogInformation(
                "Actor {RecipientActorId} has no linked Telegram chat; notice stays inbox/email.",
                notification.RecipientActorId);
            return false;
        }

        await bot.SendMessageAsync(
            chatId,
            TelegramComposer.Text(notification, actor.DisplayName),
            TelegramComposer.Buttons(notification),
            cancellationToken);
        logger.LogInformation(
            "Notification Telegram [{Kind}] sent for actor {RecipientActorId}.",
            notification.Kind, notification.RecipientActorId);
        return true;
    }
}

/// <summary>Human Spanish Telegram text/buttons for a notice; pure and testable.</summary>
public static class TelegramComposer
{
    public static string Text(ActorNotification notification, string displayName)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Hola, {displayName}:");
        sb.AppendLine(notification.Summary);
        if (!string.IsNullOrWhiteSpace(notification.PublicArea))
            sb.AppendLine($"Zona: {notification.PublicArea}");
        if (notification.ReservedQuantity is { } quantity)
            sb.AppendLine($"Cantidad reservada: {quantity}");
        foreach (var leg in Legs(notification.LegsJson))
            sb.AppendLine($"- {leg}");
        if (notification.ExpiresAt is { } expires)
            sb.AppendLine($"Responde antes de: {expires:yyyy-MM-dd HH:mm} UTC");
        if (notification.Kind is NotificationKind.CommitmentProposed
                or NotificationKind.ReporterOwnOfferProposed)
            sb.AppendLine(
                "Pulsa Acepto si puedes asumirlo o No puedo si no. " +
                "Nunca sin tu sí.");
        return sb.ToString().TrimEnd();
    }

    public static IReadOnlyList<TelegramButton>? Buttons(ActorNotification notification) =>
        notification.Kind is NotificationKind.CommitmentProposed
            or NotificationKind.ReporterOwnOfferProposed
        && notification.CommitmentId is { } commitmentId
            ?
            [
                new TelegramButton("Acepto",
                    TelegramCallbackData.For(TelegramCallbackData.Accept, commitmentId)),
                new TelegramButton("No puedo",
                    TelegramCallbackData.For(TelegramCallbackData.Decline, commitmentId)),
            ]
            : null;

    private static IEnumerable<string> Legs(string? legsJson)
    {
        if (string.IsNullOrWhiteSpace(legsJson))
            yield break;
        JsonDocument? doc = null;
        try { doc = JsonDocument.Parse(legsJson); }
        catch (JsonException) { yield break; }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                yield break;
            foreach (var leg in doc.RootElement.EnumerateArray())
            {
                var description = leg.TryGetProperty("description", out var d)
                    ? d.GetString() : null;
                if (string.IsNullOrWhiteSpace(description))
                    continue;
                var due = leg.TryGetProperty("dueAt", out var dueAt)
                    ? dueAt.GetString() : null;
                yield return string.IsNullOrWhiteSpace(due)
                    ? description
                    : $"{description} (antes de {due})";
            }
        }
    }
}
