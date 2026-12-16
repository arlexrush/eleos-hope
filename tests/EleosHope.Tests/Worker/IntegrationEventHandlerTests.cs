using EleosHope.Application.Abstractions;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Cases.Enums;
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
        public Task NotifyAsync(string kind, string summary, CancellationToken cancellationToken = default)
        {
            Sent++;
            return fail ? Task.FromException(new InvalidOperationException("boom")) : Task.CompletedTask;
        }
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }

    private static CaseReported Event() => new(
        Guid.NewGuid(), Now, Guid.NewGuid(), Guid.NewGuid(),
        "Benimàmet", UrgencyLevel.Medium, 1);

    private static Task Handle(IInboxStore inbox, INotificationChannel notifications) =>
        IntegrationEventHandler.HandleAsync(
            Event(), inbox, notifications, new FixedClock(),
            Options.Create(new WorkerOptions()),
            NullLogger<CaseReported>.Instance, CancellationToken.None);

    [Fact]
    public async Task Claimed_RunsWork_AndCompletes()
    {
        var inbox = new FakeInbox(new InboxClaimResult(InboxClaimOutcome.Claimed, Now));
        var notifications = new FakeNotifications();
        await Handle(inbox, notifications);
        Assert.Equal(1, notifications.Sent);
        Assert.Equal(1, inbox.Completed);
        Assert.Equal(0, inbox.Released);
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
