using EleosHope.Domain.Notifications.Aggregates;

namespace EleosHope.Application.Abstractions;

/// <summary>
/// Telegram settings, bound from the "Telegram" configuration section,
/// which every environment supplies from its .env file (TELEGRAM_*):
/// develop uses a test bot with the tunnel public base, production the
/// Eleos Hope bot with eleoshope.org. Switching environment is changing
/// .env values, never code. The bot token and webhook secret live only
/// in the real .env file, never in the repository or the chat.
/// </summary>
public sealed class TelegramOptions
{
    public bool Enabled { get; set; }
    /// <summary>BotFather token. Secret: .env only.</summary>
    public string? BotToken { get; set; }
    /// <summary>Bot username without @, for https://t.me/&lt;bot&gt; links.</summary>
    public string? BotUsername { get; set; }
    /// <summary>Secret Telegram echoes in X-Telegram-Bot-Api-Secret-Token.</summary>
    public string? WebhookSecret { get; set; }
    /// <summary>Public base for links (tunnel in develop, domain in production).</summary>
    public string PublicBaseUrl { get; set; } = string.Empty;

    /// <summary>Channel usable only when enabled and fully configured.</summary>
    public bool IsConfigured =>
        Enabled
        && !string.IsNullOrWhiteSpace(BotToken)
        && !string.IsNullOrWhiteSpace(BotUsername);
}

/// <summary>One inline button under a Telegram message.</summary>
public sealed record TelegramButton(string Text, string CallbackData);

/// <summary>
/// Minimal Telegram Bot API port: send a message with optional inline
/// buttons and answer a button callback. Implementations live in
/// Infrastructure; handlers and the Worker depend only on this port.
/// </summary>
public interface ITelegramBotClient
{
    Task SendMessageAsync(
        long chatId, string text,
        IReadOnlyList<TelegramButton>? buttons = null,
        CancellationToken cancellationToken = default);

    Task AnswerCallbackAsync(
        string callbackQueryId, string? text = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Sends one inbox notice also by Telegram to the recipient actor's
/// linked chat, with Acepto/No puedo buttons on commitment proposals.
/// The inbox stays the source of truth, exactly as with email: Telegram
/// is an out-of-agent wake-up channel, never a replacement.
/// </summary>
public interface INotificationTelegramSender
{
    /// <summary>
    /// Returns true when a message was sent, false when Telegram is
    /// disabled/unconfigured or the actor has no linked chat. Throws on
    /// Bot API failure so the Worker retry policy can redeliver (the
    /// inbox write is idempotent, so a retry never duplicates it).
    /// </summary>
    Task<bool> SendAsync(ActorNotification notification, CancellationToken cancellationToken = default);
}
