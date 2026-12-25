using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Coordination;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Notifications;

/// <summary>What one Telegram update turned into, for logging/tests.</summary>
public enum TelegramUpdateOutcome
{
    Ignored,
    Linked,
    LinkRejected,
    Accepted,
    Declined,
    AlreadyAnswered,
    Rejected
}

/// <summary>
/// Processes Telegram updates for Eleos: /start &lt;code&gt; links the
/// chat to the actor who issued the code, and Acepto/No puedo button
/// callbacks answer the commitment through the very same accept/decline
/// handlers the agent uses — the button press is the provider's own
/// explicit yes/no, never an agent decision, and channel rules are
/// never duplicated. Telegram retries updates at-least-once, so every
/// path is idempotent: a replayed /start finds the code consumed, a
/// replayed callback finds the commitment already answered.
/// </summary>
public sealed class HandleTelegramUpdateHandler(
    IActorRepository actors,
    ICommitmentRepository commitments,
    AcceptCommitmentHandler accept,
    DeclineInvitationHandler decline,
    ITelegramBotClient bot,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public async Task<TelegramUpdateOutcome> HandleStartAsync(
        long chatId, string? code, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            await bot.SendMessageAsync(chatId,
                "Hola, soy Eleos Hope. Para vincular este chat, pide a tu " +
                "agente el enlace de vinculación de Telegram y ábrelo.",
                cancellationToken: cancellationToken);
            return TelegramUpdateOutcome.Ignored;
        }

        var actor = await actors.GetByTelegramLinkCodeHashAsync(
            LinkTelegramHandler.HashCode(code), cancellationToken);
        if (actor is null)
        {
            await bot.SendMessageAsync(chatId,
                "Ese código no es válido o ya se usó. Pide a tu agente un " +
                "enlace de vinculación nuevo.",
                cancellationToken: cancellationToken);
            return TelegramUpdateOutcome.LinkRejected;
        }

        // One chat, one actor: if this chat was linked to someone else,
        // the newest explicit link wins and the old one is dropped.
        var previous = await actors.GetByTelegramChatIdAsync(chatId, cancellationToken);
        if (previous is not null && previous.Id != actor.Id)
            previous.UnlinkTelegram();

        var linked = actor.LinkTelegram(chatId, clock.UtcNow);
        if (linked.IsFailure)
        {
            await bot.SendMessageAsync(chatId,
                "El código caducó. Pide a tu agente un enlace de " +
                "vinculación nuevo y ábrelo enseguida.",
                cancellationToken: cancellationToken);
            return TelegramUpdateOutcome.LinkRejected;
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await bot.SendMessageAsync(chatId,
            $"Listo, {actor.DisplayName}: este chat quedó vinculado a " +
            "Eleos Hope. Aquí recibirás los avisos y podrás responder " +
            "Acepto o No puedo.",
            cancellationToken: cancellationToken);
        return TelegramUpdateOutcome.Linked;
    }

    public async Task<TelegramUpdateOutcome> HandleCallbackAsync(
        long chatId, string callbackQueryId, string? data,
        CancellationToken cancellationToken = default)
    {
        if (!TelegramCallbackData.TryParse(data, out var action, out var commitmentId))
        {
            await bot.AnswerCallbackAsync(callbackQueryId,
                "No reconocí ese botón.", cancellationToken);
            return TelegramUpdateOutcome.Ignored;
        }

        var actor = await actors.GetByTelegramChatIdAsync(chatId, cancellationToken);
        if (actor is null || !actor.IsApproved)
        {
            await bot.AnswerCallbackAsync(callbackQueryId,
                "Este chat no está vinculado a Eleos Hope.", cancellationToken);
            return TelegramUpdateOutcome.Rejected;
        }

        // Idempotency: Telegram may redeliver the callback; an already
        // answered commitment is confirmed, never answered twice.
        var commitment = await commitments.GetByIdAsync(commitmentId, cancellationToken);
        if (commitment is not null && commitment.Status != CommitmentStatus.Proposed)
        {
            await bot.AnswerCallbackAsync(callbackQueryId,
                commitment.Status == CommitmentStatus.Accepted
                    ? "Ya estaba aceptado. Gracias por cuidar."
                    : "Ese compromiso ya quedó cerrado.",
                cancellationToken);
            return TelegramUpdateOutcome.AlreadyAnswered;
        }

        var responder = new TelegramResponder(actor);
        var result = action == TelegramCallbackData.Accept
            ? await accept.HandleForActorAsync(
                new AcceptCommitmentCommand(commitmentId), responder, cancellationToken)
            : await decline.HandleForActorAsync(
                new DeclineInvitationCommand(commitmentId), responder, cancellationToken);

        if (result.IsFailure)
        {
            await bot.AnswerCallbackAsync(callbackQueryId,
                "No se pudo registrar tu respuesta; revisa tu bandeja de Eleos.",
                cancellationToken);
            return TelegramUpdateOutcome.Rejected;
        }

        await bot.AnswerCallbackAsync(callbackQueryId,
            action == TelegramCallbackData.Accept
                ? "Aceptado. Eleos coordina la entrega; gracias por cuidar."
                : "Registrado: no puedes esta vez. Eleos buscará otro recurso.",
            cancellationToken);
        return action == TelegramCallbackData.Accept
            ? TelegramUpdateOutcome.Accepted
            : TelegramUpdateOutcome.Declined;
    }

    /// <summary>
    /// The provider themselves, authenticated by their linked chat.
    /// Scope is exactly commitments:respond; ownership is still checked
    /// by the shared responder gate inside accept/decline.
    /// </summary>
    private sealed class TelegramResponder(Actor actor) : ICurrentActor
    {
        public Guid ActorId => actor.Id;
        public ActorRole Role => actor.Role;
        public IReadOnlyCollection<string> Scopes { get; } =
            [Abstractions.Scopes.CommitmentsRespond];
    }
}

/// <summary>Callback payloads: short, opaque, commitment id only.</summary>
public static class TelegramCallbackData
{
    public const string Accept = "accept";
    public const string Decline = "decline";

    public static string For(string action, Guid commitmentId) =>
        $"{action}:{commitmentId:N}";

    public static bool TryParse(string? data, out string action, out Guid commitmentId)
    {
        action = string.Empty;
        commitmentId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(data))
            return false;
        var parts = data.Split(':', 2);
        if (parts.Length != 2 || parts[0] is not (Accept or Decline))
            return false;
        if (!Guid.TryParseExact(parts[1], "N", out commitmentId))
            return false;
        action = parts[0];
        return true;
    }
}
