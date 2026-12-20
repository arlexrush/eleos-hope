using System.Security.Cryptography;
using System.Text;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;
using Microsoft.Extensions.Options;

namespace EleosHope.Application.Features.Notifications;

public sealed record LinkTelegramResponse(
    bool TelegramEnabled,
    bool AlreadyLinked,
    string? LinkUrl,
    string? LinkCode,
    DateTimeOffset? CodeExpiresAt,
    string Instructions);

/// <summary>
/// Issues the one-time code that links the actor's own Telegram chat.
/// The person opens the t.me deep link (or sends /start &lt;code&gt; to
/// the bot); the webhook then stores their chat id. Only the code hash
/// is persisted, the code expires in 30 minutes and works once. When
/// the channel is off the handler says so plainly instead of failing:
/// inbox and email keep working exactly as before.
/// </summary>
public sealed class LinkTelegramHandler(
    IActorRepository actors,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentActor current,
    IOptions<TelegramOptions> options)
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(30);

    public async Task<Result<LinkTelegramResponse>> HandleAsync(
        CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CommitmentsRespond,
            ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<LinkTelegramResponse>(authorized.Error);

        var telegram = options.Value;
        if (!telegram.IsConfigured)
            return Result.Success(new LinkTelegramResponse(
                TelegramEnabled: false, AlreadyLinked: false,
                LinkUrl: null, LinkCode: null, CodeExpiresAt: null,
                "Telegram notifications are not enabled yet; your notices " +
                "keep arriving in your Eleos inbox and by email."));

        var actor = await actors.GetByIdAsync(current.ActorId, cancellationToken);
        if (actor is null)
            return Result.Failure<LinkTelegramResponse>(ApplicationErrors.NotFound("Actor"));

        var code = NewLinkCode();
        var expiresAt = clock.UtcNow + CodeLifetime;
        var issued = actor.IssueTelegramLinkCode(HashCode(code), expiresAt);
        if (issued.IsFailure)
            return Result.Failure<LinkTelegramResponse>(issued.Error);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var bot = telegram.BotUsername!.Trim().TrimStart('@');
        return Result.Success(new LinkTelegramResponse(
            TelegramEnabled: true,
            AlreadyLinked: actor.HasTelegramLinked,
            LinkUrl: $"https://t.me/{bot}?start={code}",
            LinkCode: code,
            CodeExpiresAt: expiresAt,
            $"Open the link and press Start in Telegram (or send /start {code} " +
            $"to @{bot}) within 30 minutes. From then on Eleos notices also " +
            "arrive in that chat, and you can answer Acepto/No puedo there."));
    }

    /// <summary>URL-safe code, fits Telegram's 64-char start parameter.</summary>
    internal static string NewLinkCode() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(24))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    internal static string HashCode(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code.Trim())));
}
