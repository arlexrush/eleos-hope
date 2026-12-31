using System.Net.Http.Json;
using System.Text.Json;
using EleosHope.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EleosHope.Infrastructure.Telegram;

/// <summary>
/// Telegram Bot API over plain HTTPS (no SDK): sendMessage with inline
/// buttons and answerCallbackQuery. The token travels only in the
/// request URL built from .env configuration and is never logged.
/// Non-2xx or ok:false throws, so callers decide retry vs degrade.
/// </summary>
public sealed class TelegramBotClient(
    IOptions<TelegramOptions> options,
    ILogger<TelegramBotClient> logger) : ITelegramBotClient
{
    // One shared client for the process: a typed-client registration
    // (AddHttpClient<ITelegramBotClient, ...>) is an opaque factory, and
    // Wolverine's ServiceLocationPolicy.NotAllowed then cannot construct
    // any handler whose chain reaches this client — the whole
    // CommitmentProposed handler included, so proposal notices were
    // dead-lettered before ever reaching the provider inbox (real
    // failure 2026-12-30, same class as the AuthDbContext lesson of
    // 2026-12-19). A static client with pooled-connection lifetime
    // keeps this implementation transparently constructible.
    private static readonly HttpClient http = new(
        new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        })
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    public async Task SendMessageAsync(
        long chatId, string text,
        IReadOnlyList<TelegramButton>? buttons = null,
        CancellationToken cancellationToken = default)
    {
        var payload = new Dictionary<string, object?>
        {
            ["chat_id"] = chatId,
            ["text"] = text,
        };
        if (buttons is { Count: > 0 })
        {
            payload["reply_markup"] = new
            {
                inline_keyboard = new[]
                {
                    buttons.Select(b => new
                    {
                        text = b.Text,
                        callback_data = b.CallbackData
                    }).ToArray()
                }
            };
        }
        await PostAsync("sendMessage", payload, cancellationToken);
    }

    public async Task AnswerCallbackAsync(
        string callbackQueryId, string? text = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await PostAsync("answerCallbackQuery", new Dictionary<string, object?>
            {
                ["callback_query_id"] = callbackQueryId,
                ["text"] = text,
            }, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Answering only stops the button spinner; the answer itself
            // is already recorded. Never fail the webhook for this.
            logger.LogWarning(ex, "Telegram answerCallbackQuery failed.");
        }
    }

    private async Task PostAsync(
        string method, object payload, CancellationToken cancellationToken)
    {
        var token = options.Value.BotToken;
        if (string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException(
                "Telegram bot token is not configured (TELEGRAM_BOT_TOKEN).");
        using var response = await http.PostAsJsonAsync(
            $"https://api.telegram.org/bot{token}/{method}",
            payload, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var ok = false;
        try
        {
            using var doc = JsonDocument.Parse(body);
            ok = doc.RootElement.TryGetProperty("ok", out var okElement)
                 && okElement.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            // Non-JSON body: treated as failure below.
        }
        if (!response.IsSuccessStatusCode || !ok)
            throw new InvalidOperationException(
                $"Telegram {method} failed with HTTP {(int)response.StatusCode}.");
    }
}
