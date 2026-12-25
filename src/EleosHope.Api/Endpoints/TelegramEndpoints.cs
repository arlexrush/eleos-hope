using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Notifications;
using Microsoft.Extensions.Options;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Telegram webhook: POST /telegram/webhook, reached through the
/// Gateway like every other public route. Telegram proves itself with
/// the secret configured in setWebhook, echoed in the
/// X-Telegram-Bot-Api-Secret-Token header; anything else is rejected
/// before the body is even parsed. Updates are processed by
/// <see cref="HandleTelegramUpdateHandler"/> (linking + Acepto/No puedo
/// through the shared accept/decline logic) and always answered 200
/// once authenticated, so Telegram does not retry-storm on a poison
/// update; its at-least-once redeliveries are idempotent downstream.
/// When the channel is off the endpoint answers 404, as if it did not
/// exist.
/// </summary>
public static class TelegramEndpoints
{
    public const string SecretHeader = "X-Telegram-Bot-Api-Secret-Token";

    public static WebApplication MapTelegramEndpoints(this WebApplication app)
    {
        app.MapPost("/telegram/webhook", async (
            HttpContext context,
            IOptions<TelegramOptions> options,
            HandleTelegramUpdateHandler handler,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            var telegram = options.Value;
            if (!telegram.IsConfigured
                || string.IsNullOrWhiteSpace(telegram.WebhookSecret))
                return Results.NotFound();

            var presented = context.Request.Headers[SecretHeader].ToString();
            if (!IsAuthorized(presented, telegram))
                return Results.Unauthorized();

            var logger = loggerFactory.CreateLogger("TelegramWebhook");
            try
            {
                using var doc = await JsonDocument.ParseAsync(
                    context.Request.Body, cancellationToken: cancellationToken);
                var root = doc.RootElement;

                if (root.TryGetProperty("callback_query", out var callback))
                {
                    var callbackId = callback.GetProperty("id").GetString() ?? string.Empty;
                    var chatId = callback.GetProperty("message")
                        .GetProperty("chat").GetProperty("id").GetInt64();
                    var data = callback.TryGetProperty("data", out var dataElement)
                        ? dataElement.GetString() : null;
                    var outcome = await handler.HandleCallbackAsync(
                        chatId, callbackId, data, cancellationToken);
                    logger.LogInformation("Telegram callback outcome: {Outcome}", outcome);
                }
                else if (root.TryGetProperty("message", out var message)
                         && message.TryGetProperty("text", out var textElement))
                {
                    var chatId = message.GetProperty("chat").GetProperty("id").GetInt64();
                    var text = textElement.GetString() ?? string.Empty;
                    if (TryParseStart(text, out var code))
                    {
                        var outcome = await handler.HandleStartAsync(
                            chatId, code, cancellationToken);
                        logger.LogInformation("Telegram /start outcome: {Outcome}", outcome);
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException
                                       or InvalidOperationException or FormatException)
            {
                // Malformed update: acknowledge so Telegram stops
                // redelivering it; nothing was applied.
                logger.LogWarning(ex, "Malformed Telegram update ignored.");
            }
            return Results.Ok(new { ok = true });
        });
        return app;
    }

    /// <summary>"/start", "/start &lt;code&gt;" or "/start@Bot &lt;code&gt;".</summary>
    public static bool TryParseStart(string text, out string? code)
    {
        code = null;
        var parts = text.Trim().Split(' ', 2,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0
            || !(parts[0].Equals("/start", StringComparison.OrdinalIgnoreCase)
                 || parts[0].StartsWith("/start@", StringComparison.OrdinalIgnoreCase)))
            return false;
        code = parts.Length > 1 ? parts[1] : null;
        return true;
    }

    /// <summary>Secret-header gate; invalid or missing secret is rejected.</summary>
    public static bool IsAuthorized(string? presented, TelegramOptions telegram) =>
        telegram.IsConfigured
        && !string.IsNullOrWhiteSpace(telegram.WebhookSecret)
        && !string.IsNullOrEmpty(presented)
        && FixedTimeEquals(presented, telegram.WebhookSecret);

    private static bool FixedTimeEquals(string presented, string expected)
    {
        var a = Encoding.UTF8.GetBytes(presented);
        var b = Encoding.UTF8.GetBytes(expected);
        return a.Length == b.Length
               && CryptographicOperations.FixedTimeEquals(a, b);
    }
}
