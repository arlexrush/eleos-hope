using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Notifications;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Notifications.Aggregates;
using EleosHope.Domain.Notifications.Enums;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>Slice 1 notification inbox: own notices only, read marking.</summary>
public class NotificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _providerActorId = Guid.NewGuid();

    private FakeCurrentActor Provider() =>
        new(_providerActorId, ActorRole.Provider, Scopes.CommitmentsRespond);

    private readonly FakeCommitmentRepository _commitments = new();

    private async Task<FakeNotificationInbox> SeedAsync()
    {
        var inbox = new FakeNotificationInbox();
        var commitment = Commitment.Propose(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, Now.AddHours(3));
        _commitments.Store[commitment.Id] = commitment;
        await inbox.AddAsync(ActorNotification.Create(
            _providerActorId, NotificationKind.CommitmentProposed, Guid.NewGuid(),
            commitment.CaseId, commitment.Id, "Campanar",
            "Eleos te propone un compromiso en Campanar.",
            """[{"ownerActorId":"00000000-0000-0000-0000-000000000001","description":"Deliver food","dueAt":"2026-12-17T14:00:00+00:00"}]""",
            1, Now, Now.AddHours(3)));
        // Someone else's notice must never leak into my list.
        await inbox.AddAsync(ActorNotification.Create(
            Guid.NewGuid(), NotificationKind.CommitmentAccepted, Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), "Benimaclet", "Confirmado.",
            null, null, Now, null));
        return inbox;
    }

    [Fact]
    public async Task ListMyNotifications_ReturnsOnlyOwn_WithLegs()
    {
        var inbox = await SeedAsync();
        var handler = new ListMyNotificationsHandler(inbox, _commitments, new FakeClock(Now), Provider());

        var result = await handler.HandleAsync(new ListMyNotificationsQuery());

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.UnreadCount);
        var item = Assert.Single(result.Value.Notifications);
        Assert.Equal(NotificationKind.CommitmentProposed, item.Kind);
        Assert.Equal("Deliver food", item.Legs[0].Description);
    }

    [Fact]
    public async Task MarkRead_ThenUnreadListIsEmpty()
    {
        var inbox = await SeedAsync();
        var list = new ListMyNotificationsHandler(inbox, _commitments, new FakeClock(Now), Provider());
        var item = (await list.HandleAsync(new ListMyNotificationsQuery()))
            .Value.Notifications[0];

        var mark = new MarkNotificationsReadHandler(
            inbox, new FakeUnitOfWork(), new FakeClock(Now), Provider());
        var changed = await mark.HandleAsync(
            new MarkNotificationsReadCommand([item.NotificationId]));

        Assert.True(changed.IsSuccess);
        Assert.Equal(1, changed.Value);
        var after = await list.HandleAsync(new ListMyNotificationsQuery());
        Assert.Empty(after.Value.Notifications);
        var withRead = await list.HandleAsync(new ListMyNotificationsQuery(IncludeRead: true));
        Assert.Single(withRead.Value.Notifications);
    }

    [Fact]
    public async Task ListMyNotifications_WithoutScope_IsForbidden()
    {
        var handler = new ListMyNotificationsHandler(
            new FakeNotificationInbox(), _commitments, new FakeClock(Now),
            new FakeCurrentActor(_providerActorId, ActorRole.Provider));

        var result = await handler.HandleAsync(new ListMyNotificationsQuery());

        Assert.True(result.IsFailure);
        Assert.Equal("auth.forbidden", result.Error.Code);
    }
}
