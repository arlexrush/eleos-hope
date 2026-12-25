using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Coordination;
using EleosHope.Application.Features.Notifications;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Notifications.Aggregates;
using EleosHope.Domain.Notifications.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Api.Endpoints;
using EleosHope.Infrastructure.Telegram;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Telegram channel (Arlex, 2026-12-20): one-time link code, Acepto/No
/// puedo through the shared accept/decline logic, idempotent retries,
/// and a disabled channel that breaks nothing.
/// </summary>
public class TelegramTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 15, 0, 0, TimeSpan.Zero);
    private const long ChatId = 123456789;

    private sealed class FakeBot : ITelegramBotClient
    {
        public List<(long ChatId, string Text, IReadOnlyList<TelegramButton>? Buttons)> Sent { get; } = [];
        public List<string?> Answers { get; } = [];
        public Task SendMessageAsync(long chatId, string text,
            IReadOnlyList<TelegramButton>? buttons = null, CancellationToken ct = default)
        {
            Sent.Add((chatId, text, buttons));
            return Task.CompletedTask;
        }
        public Task AnswerCallbackAsync(string callbackQueryId, string? text = null,
            CancellationToken ct = default)
        {
            Answers.Add(text);
            return Task.CompletedTask;
        }
    }

    private static TelegramOptions EnabledOptions() => new()
    {
        Enabled = true,
        BotToken = "test-token",
        BotUsername = "EleosHopeBot",
        WebhookSecret = "test-secret",
        PublicBaseUrl = "https://eleoshope.org"
    };

    private sealed class World
    {
        public FakeActorRepository Actors { get; } = new();
        public FakeProviderRepository Providers { get; } = new();
        public FakeCommitmentRepository Commitments { get; } = new();
        public FakeCareCaseRepository Cases { get; } = new();
        public FakeBot Bot { get; } = new();
        public Actor Actor { get; }
        public Provider Provider { get; }
        public Commitment Commitment { get; }

        public World()
        {
            Actor = Actor.RegisterVolunteer(
                Guid.NewGuid().ToString(), "María", null, "Benimàmet", Now).Value;
            Actors.Store[Actor.Id] = Actor;
            Provider = Provider.Register(Actor.Id, ProviderKind.Person, "María").Value;
            Providers.Store[Provider.Id] = Provider;
            Commitment = Commitment.Propose(
                Guid.NewGuid(), Provider.Id, Guid.NewGuid(), 2, Now.AddHours(3));
            Commitments.Store[Commitment.Id] = Commitment;
        }

        public LinkTelegramHandler Linker(TelegramOptions options) => new(
            Actors, new FakeUnitOfWork(), new FakeClock(Now),
            new FakeCurrentActor(Actor.Id, ActorRole.Volunteer, Scopes.CommitmentsRespond),
            Options.Create(options));

        public HandleTelegramUpdateHandler Webhook()
        {
            var current = new FakeCurrentActor(
                Guid.NewGuid(), ActorRole.Volunteer, Scopes.CommitmentsRespond);
            var accept = new AcceptCommitmentHandler(
                Cases, Commitments, Providers, new FakeUnitOfWork(),
                new FakeEventPublisher(), new FakeClock(Now), current);
            var decline = new DeclineInvitationHandler(
                Cases, Commitments, Providers, new FakeUnitOfWork(),
                new FakeEventPublisher(), new FakeClock(Now), current);
            return new HandleTelegramUpdateHandler(
                Actors, Commitments, accept, decline, Bot,
                new FakeUnitOfWork(), new FakeClock(Now));
        }

        public async Task<string> LinkAsync()
        {
            var result = await Linker(EnabledOptions()).HandleAsync();
            Assert.True(result.IsSuccess);
            var outcome = await Webhook().HandleStartAsync(ChatId, result.Value.LinkCode);
            Assert.Equal(TelegramUpdateOutcome.Linked, outcome);
            return result.Value.LinkCode!;
        }
    }

    [Fact]
    public async Task Link_code_links_chat_once_and_replay_is_rejected()
    {
        var world = new World();
        var code = await world.LinkAsync();

        Assert.Equal(ChatId, world.Actor.TelegramChatId);
        Assert.Null(world.Actor.TelegramLinkCodeHash);
        Assert.Contains(world.Bot.Sent, m => m.Text.Contains("vinculado"));

        // Telegram redelivers /start: code already consumed.
        var replay = await world.Webhook().HandleStartAsync(ChatId, code);
        Assert.Equal(TelegramUpdateOutcome.LinkRejected, replay);
        Assert.Equal(ChatId, world.Actor.TelegramChatId);
    }

    [Fact]
    public async Task Link_disabled_channel_says_so_without_failing()
    {
        var world = new World();
        var result = await world.Linker(new TelegramOptions()).HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.TelegramEnabled);
        Assert.Null(result.Value.LinkUrl);
        Assert.Null(world.Actor.TelegramLinkCodeHash);
    }

    [Fact]
    public async Task Callback_accept_answers_commitment_and_retry_is_idempotent()
    {
        var world = new World();
        await world.LinkAsync();
        var data = TelegramCallbackData.For(
            TelegramCallbackData.Accept, world.Commitment.Id);

        var outcome = await world.Webhook().HandleCallbackAsync(ChatId, "cb1", data);
        Assert.Equal(TelegramUpdateOutcome.Accepted, outcome);
        Assert.Equal(CommitmentStatus.Accepted, world.Commitment.Status);

        var retry = await world.Webhook().HandleCallbackAsync(ChatId, "cb1", data);
        Assert.Equal(TelegramUpdateOutcome.AlreadyAnswered, retry);
        Assert.Equal(CommitmentStatus.Accepted, world.Commitment.Status);
    }

    [Fact]
    public async Task Callback_decline_releases_commitment()
    {
        var world = new World();
        await world.LinkAsync();
        var data = TelegramCallbackData.For(
            TelegramCallbackData.Decline, world.Commitment.Id);

        var outcome = await world.Webhook().HandleCallbackAsync(ChatId, "cb2", data);

        Assert.Equal(TelegramUpdateOutcome.Declined, outcome);
        Assert.Equal(CommitmentStatus.Declined, world.Commitment.Status);
    }

    [Fact]
    public async Task Callback_from_unlinked_chat_is_rejected()
    {
        var world = new World();
        var data = TelegramCallbackData.For(
            TelegramCallbackData.Accept, world.Commitment.Id);

        var outcome = await world.Webhook().HandleCallbackAsync(999, "cb3", data);

        Assert.Equal(TelegramUpdateOutcome.Rejected, outcome);
        Assert.Equal(CommitmentStatus.Proposed, world.Commitment.Status);
    }

    [Fact]
    public async Task Sender_disabled_or_unlinked_returns_false_without_sending()
    {
        var world = new World();
        var notice = ActorNotification.Create(
            world.Actor.Id, NotificationKind.CommitmentProposed, Guid.NewGuid(),
            Guid.NewGuid(), world.Commitment.Id, "Benimàmet",
            "Eleos te propone entregar 2 mantas en Benimàmet.",
            null, 2, Now, Now.AddHours(3));

        var disabled = new TelegramNotificationSender(
            world.Actors, world.Bot, Options.Create(new TelegramOptions()),
            NullLogger<TelegramNotificationSender>.Instance);
        Assert.False(await disabled.SendAsync(notice));

        var unlinked = new TelegramNotificationSender(
            world.Actors, world.Bot, Options.Create(EnabledOptions()),
            NullLogger<TelegramNotificationSender>.Instance);
        Assert.False(await unlinked.SendAsync(notice));
        Assert.Empty(world.Bot.Sent);
    }

    [Fact]
    public async Task Sender_linked_chat_gets_human_text_and_buttons_without_exact_location()
    {
        var world = new World();
        await world.LinkAsync();
        world.Bot.Sent.Clear();
        var notice = ActorNotification.Create(
            world.Actor.Id, NotificationKind.CommitmentProposed, Guid.NewGuid(),
            Guid.NewGuid(), world.Commitment.Id, "Benimàmet",
            "Eleos te propone entregar 2 mantas en Benimàmet.",
            null, 2, Now, Now.AddHours(3));
        var sender = new TelegramNotificationSender(
            world.Actors, world.Bot, Options.Create(EnabledOptions()),
            NullLogger<TelegramNotificationSender>.Instance);

        Assert.True(await sender.SendAsync(notice));

        var sent = Assert.Single(world.Bot.Sent);
        Assert.Equal(ChatId, sent.ChatId);
        Assert.Contains("Zona: Benimàmet", sent.Text);
        Assert.Contains("Nunca sin tu sí", sent.Text);
        Assert.NotNull(sent.Buttons);
        Assert.Equal(["Acepto", "No puedo"], sent.Buttons!.Select(b => b.Text));
    }

    [Fact]
    public void Webhook_secret_gate_rejects_invalid_or_missing_secret()
    {
        var options = EnabledOptions();
        Assert.True(TelegramEndpoints.IsAuthorized("test-secret", options));
        Assert.False(TelegramEndpoints.IsAuthorized("wrong", options));
        Assert.False(TelegramEndpoints.IsAuthorized("", options));
        Assert.False(TelegramEndpoints.IsAuthorized(null, options));
        Assert.False(TelegramEndpoints.IsAuthorized(
            "test-secret", new TelegramOptions()));
    }

    [Fact]
    public void Start_parsing_accepts_deep_link_forms_only()
    {
        Assert.True(TelegramEndpoints.TryParseStart("/start abc123", out var code));
        Assert.Equal("abc123", code);
        Assert.True(TelegramEndpoints.TryParseStart("/start@EleosHopeBot abc123", out code));
        Assert.Equal("abc123", code);
        Assert.False(TelegramEndpoints.TryParseStart("hola", out _));
        Assert.False(TelegramEndpoints.TryParseStart("/startx abc", out _));
    }
}
