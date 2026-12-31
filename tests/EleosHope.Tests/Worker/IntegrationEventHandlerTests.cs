using EleosHope.Application.Abstractions;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Notifications.Aggregates;
using EleosHope.Domain.Notifications.Enums;
using EleosHope.Worker;
using EleosHope.Worker.Handlers;
using EleosHope.Worker.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EleosHope.Tests.Worker;

/// <summary>
/// Handler behaviour against a fake <see cref="IInboxStore"/>: the port
/// boundary is what makes this testable without EF or a database.
/// </summary>
public class IntegrationEventHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private sealed class FakeInbox(InboxClaimResult claim) : IInboxStore
    {
        public int Completed;
        public int Released;
        public Task<InboxClaimResult> ClaimAsync(Guid eventId, string eventType,
            DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken = default) =>
            Task.FromResult(claim);
        public Task<bool> CompleteAsync(Guid eventId, DateTimeOffset claimedAt,
            DateTimeOffset completedAt, CancellationToken cancellationToken = default)
        { Completed++; return Task.FromResult(true); }
        public Task ReleaseAsync(Guid eventId, DateTimeOffset claimedAt,
            CancellationToken cancellationToken = default)
        { Released++; return Task.CompletedTask; }
    }

    private sealed class FakeNotifications(bool fail = false) : INotificationChannel
    {
        public int Sent;
        public List<ActorNotification> Notices { get; } = [];
        public Task NotifyAsync(ActorNotification notification, CancellationToken cancellationToken = default)
        {
            Sent++;
            Notices.Add(notification);
            return fail ? Task.FromException(new InvalidOperationException("boom")) : Task.CompletedTask;
        }
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }

    private static readonly Guid CommitmentId = Guid.NewGuid();
    private static readonly Guid CaseId = Guid.NewGuid();
    private static readonly Guid ProviderActorId = Guid.NewGuid();

    private static CommitmentProposed Event() => new(
        Guid.NewGuid(), Now, CommitmentId, CaseId, Guid.NewGuid(),
        ProviderActorId, "Benimàmet", 1, Now.AddMinutes(15),
        [new CommitmentLegEvent(ProviderActorId,
            "Llevar 1 × Food a Benimàmet (llegada estimada, no prometida).",
            Now.AddMinutes(32))],
        Resource: "Food");

    private static Task Handle(IInboxStore inbox, INotificationChannel notifications) =>
        IntegrationEventHandler.HandleAsync(
            Event(), inbox, notifications, new FixedClock(),
            Options.Create(new WorkerOptions()),
            NullLogger<CommitmentProposed>.Instance, CancellationToken.None);

    [Fact]
    public async Task Claimed_RunsWork_AndCompletes()
    {
        var inbox = new FakeInbox(new InboxClaimResult(InboxClaimOutcome.Claimed, Now));
        var notifications = new FakeNotifications();
        await Handle(inbox, notifications);
        Assert.Equal(1, notifications.Sent);
        var notice = Assert.Single(notifications.Notices);
        Assert.Equal(NotificationKind.CommitmentProposed, notice.Kind);
        // The provider notice names case, zone, resource and deadline:
        // everything their agent needs to accept or decline in time.
        Assert.Equal(ProviderActorId, notice.RecipientActorId);
        Assert.Equal(CaseId, notice.CaseId);
        Assert.Equal(CommitmentId, notice.CommitmentId);
        Assert.Equal("Benimàmet", notice.PublicArea);
        Assert.Equal(Now.AddMinutes(15), notice.ExpiresAt);
        Assert.Contains("Benimàmet", notice.Summary);
        Assert.Contains("Food", notice.Summary);
        Assert.Contains("Food", notice.LegsJson);
        Assert.Equal(1, inbox.Completed);
        Assert.Equal(0, inbox.Released);
    }

    [Fact]
    public void TelegramClient_IsNotATypedHttpClientFactory()
    {
        // Real failure 2026-12-30: AddHttpClient<ITelegramBotClient, ...>
        // is an opaque factory; Wolverine (ServiceLocationPolicy
        // .NotAllowed) could not construct this handler at all, so the
        // proposal message dead-lettered and no notice ever reached the
        // provider inbox. The registration and constructor must stay
        // transparently constructible.
        var di = RepoFile("src/EleosHope.Infrastructure/DependencyInjection.cs");
        Assert.DoesNotContain("AddHttpClient<ITelegramBotClient", di);
        Assert.Contains("AddScoped<ITelegramBotClient, TelegramBotClient>()", di);
        var client = RepoFile(
            "src/EleosHope.Infrastructure/Telegram/TelegramBotClient.cs");
        Assert.DoesNotContain("HttpClient http,", client);
    }

    private static string RepoFile(string relativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Dockerfile")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, relativePath));
    }

    [Fact]
    public async Task AlreadyCompleted_SkipsWork()
    {
        var inbox = new FakeInbox(new InboxClaimResult(InboxClaimOutcome.AlreadyCompleted));
        var notifications = new FakeNotifications();
        await Handle(inbox, notifications);
        Assert.Equal(0, notifications.Sent);
        Assert.Equal(0, inbox.Completed);
    }

    [Fact]
    public async Task InProgress_ThrowsForRetry_NeverAcks()
    {
        var inbox = new FakeInbox(new InboxClaimResult(InboxClaimOutcome.InProgress));
        await Assert.ThrowsAsync<InboxClaimInProgressException>(
            () => Handle(inbox, new FakeNotifications()));
    }

    [Fact]
    public async Task WorkFailure_ReleasesClaim_AndPropagates()
    {
        var inbox = new FakeInbox(new InboxClaimResult(InboxClaimOutcome.Claimed, Now));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handle(inbox, new FakeNotifications(fail: true)));
        Assert.Equal(1, inbox.Released);
        Assert.Equal(0, inbox.Completed);
    }
}
