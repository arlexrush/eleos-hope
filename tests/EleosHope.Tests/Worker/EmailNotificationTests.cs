using EleosHope.Application.Abstractions;
using EleosHope.Domain.Notifications.Aggregates;
using EleosHope.Domain.Notifications.Enums;
using EleosHope.Infrastructure.Email;
using EleosHope.Worker.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EleosHope.Tests.Worker;

/// <summary>
/// Slice 2 email on the same channel: inbox first (source of truth,
/// idempotent), then mail; a mail failure is rethrown for Worker
/// retries without ever losing or duplicating the inbox notice.
/// </summary>
public class EmailNotificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 20, 0, 0, TimeSpan.Zero);

    private sealed class FakeInbox : INotificationInbox
    {
        public List<ActorNotification> Store { get; } = [];
        public Task<bool> AddAsync(ActorNotification notification, CancellationToken ct = default)
        {
            if (Store.Any(n => n.SourceEventId == notification.SourceEventId))
                return Task.FromResult(false);
            Store.Add(notification);
            return Task.FromResult(true);
        }
        public Task<bool> ExistsForCommitmentAsync(
            Guid commitmentId, IReadOnlyCollection<NotificationKind> kinds,
            CancellationToken ct = default) =>
            Task.FromResult(Store.Any(
                n => n.CommitmentId == commitmentId && kinds.Contains(n.Kind)));
        public Task<IReadOnlyList<ActorNotification>> ListForActorAsync(
            Guid id, bool includeRead, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ActorNotification>>([]);
        public Task<int> MarkReadAsync(Guid id, IReadOnlyCollection<Guid> ids,
            DateTimeOffset now, CancellationToken ct = default) => Task.FromResult(0);
    }

    private sealed class FakeEmail(bool fail = false) : INotificationEmailSender
    {
        public int Sent;
        public Task<bool> SendAsync(ActorNotification notification, CancellationToken ct = default)
        {
            Sent++;
            return fail
                ? Task.FromException<bool>(new InvalidOperationException("smtp down"))
                : Task.FromResult(true);
        }
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int Saves;
        public Task SaveChangesAsync(CancellationToken ct = default)
        { Saves++; return Task.CompletedTask; }
        public Task<T> ExecuteInTransactionAsync<T>(
            Func<Task<T>> work, CancellationToken ct = default) => work();
    }

    private static ActorNotification Notice() => ActorNotification.Create(
        Guid.NewGuid(), NotificationKind.CommitmentProposed, Guid.NewGuid(),
        Guid.NewGuid(), Guid.NewGuid(), "Benimàmet",
        "Eleos te propone entregar 2 mantas en Benimàmet.",
        """[{"ownerActorId":"00000000-0000-0000-0000-000000000001","description":"Entregar 2 mantas","dueAt":"2026-12-17T22:00:00Z"}]""",
        2, Now, Now.AddHours(3));

    private sealed class FakeTelegram : INotificationTelegramSender
    {
        public Task<bool> SendAsync(ActorNotification notification, CancellationToken ct = default) =>
            Task.FromResult(false);
    }

    private static InboxNotificationChannel Channel(
        FakeInbox inbox, FakeEmail email, FakeUnitOfWork uow) =>
        new(inbox, email, new FakeTelegram(), uow,
            NullLogger<InboxNotificationChannel>.Instance);

    [Fact]
    public async Task Notice_lands_in_inbox_and_email_is_sent()
    {
        var inbox = new FakeInbox(); var email = new FakeEmail(); var uow = new FakeUnitOfWork();
        await Channel(inbox, email, uow).NotifyAsync(Notice());
        Assert.Single(inbox.Store);
        Assert.Equal(1, email.Sent);
        Assert.Equal(1, uow.Saves);
    }

    [Fact]
    public async Task Email_failure_rethrows_but_inbox_notice_survives_and_retry_dedupes()
    {
        var inbox = new FakeInbox(); var uow = new FakeUnitOfWork();
        var notice = Notice();
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Channel(inbox, new FakeEmail(fail: true), uow).NotifyAsync(notice));
        Assert.Single(inbox.Store);
        // Worker redelivery: inbox dedupes, mail retried and lands.
        var email = new FakeEmail();
        await Channel(inbox, email, uow).NotifyAsync(notice);
        Assert.Single(inbox.Store);
        Assert.Equal(1, email.Sent);
    }

    [Fact]
    public void Composer_writes_human_spanish_mail_with_legs_expiry_and_public_link()
    {
        var notice = Notice();
        var subject = EmailComposer.Subject(notice);
        var body = EmailComposer.Body(notice, "María", "https://eleoshope.org/");
        Assert.Contains("Eleos Hope:", subject);
        Assert.Contains("Hola, María:", body);
        Assert.Contains("Zona: Benimàmet", body);
        Assert.Contains("Cantidad reservada: 2", body);
        Assert.Contains("Entregar 2 mantas", body);
        Assert.Contains("Responde antes de:", body);
        Assert.Contains("https://eleoshope.org/unirse", body);
        Assert.Contains("nunca sin tu sí", body);
    }
}
