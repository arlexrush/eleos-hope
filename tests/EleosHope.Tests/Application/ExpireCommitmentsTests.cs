using EleosHope.Application.Features.Coordination;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Xunit;

namespace EleosHope.Tests.Application;

public class ExpireCommitmentsTests
{
    [Fact]
    public async Task ExpiresOnlyDueProposed_ReleasesCapacityAndPublishesEvent()
    {
        var now = DateTimeOffset.UtcNow;
        var provider = Provider.Register(Guid.NewGuid(), ProviderKind.Church, "Iglesia").Value;
        var offer = provider.PublishCapacity(null, ResourceType.Bed, Capacity.Create(3).Value,
            new Schedule(TimeWindow.Create(now.AddHours(-2), now.AddHours(6)).Value),
            now.AddHours(-2), now.AddHours(6));
        Assert.True(provider.ReserveCapacity(offer.Id, 2).IsSuccess);

        var due = Commitment.Propose(Guid.NewGuid(), provider.Id, offer.Id, 2, now.AddMinutes(-1));
        var notDue = Commitment.Propose(Guid.NewGuid(), provider.Id, offer.Id, 1, now.AddHours(1));
        var accepted = Commitment.Propose(Guid.NewGuid(), provider.Id, offer.Id, 1, now.AddMinutes(-5));
        Assert.True(accepted.Accept(now.AddMinutes(-10)).IsSuccess);

        var commitments = new FakeCommitmentRepository();
        commitments.Store[due.Id] = due;
        commitments.Store[notDue.Id] = notDue;
        commitments.Store[accepted.Id] = accepted;
        var providers = new FakeProviderRepository();
        providers.Store[provider.Id] = provider;
        var events = new FakeEventPublisher();
        var handler = new ExpireCommitmentsHandler(
            commitments, providers, new FakeUnitOfWork(), events, new FakeClock(now));

        var result = await handler.HandleAsync(new ExpireCommitmentsCommand());

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.Expired);
        Assert.Equal(CommitmentStatus.Expired, due.Status);
        Assert.Equal(CommitmentStatus.Proposed, notDue.Status);
        Assert.Equal(CommitmentStatus.Accepted, accepted.Status);
        Assert.Equal(3, provider.CapacityOffers.First().Capacity.Available);
        var published = Assert.Single(events.Published);
        Assert.IsType<CommitmentExpired>(published);
    }

    [Fact]
    public async Task SecondWatcher_LosesClaim_DoesNotReleaseOrPublishAgain()
    {
        var now = DateTimeOffset.UtcNow;
        var provider = Provider.Register(Guid.NewGuid(), ProviderKind.Church, "Iglesia").Value;
        var offer = provider.PublishCapacity(null, ResourceType.Bed, Capacity.Create(3).Value,
            new Schedule(TimeWindow.Create(now.AddHours(-2), now.AddHours(6)).Value),
            now.AddHours(-2), now.AddHours(6));
        Assert.True(provider.ReserveCapacity(offer.Id, 2).IsSuccess);
        var due = Commitment.Propose(Guid.NewGuid(), provider.Id, offer.Id, 2, now.AddMinutes(-1));

        var commitments = new FakeCommitmentRepository();
        commitments.Store[due.Id] = due;
        // Both watchers listed the same row before either claimed it.
        commitments.ListSnapshot = [due];
        var providers = new FakeProviderRepository();
        providers.Store[provider.Id] = provider;
        var events = new FakeEventPublisher();
        ExpireCommitmentsHandler Watcher() => new(
            commitments, providers, new FakeUnitOfWork(), events, new FakeClock(now));

        var first = await Watcher().HandleAsync(new ExpireCommitmentsCommand());
        var second = await Watcher().HandleAsync(new ExpireCommitmentsCommand());

        Assert.Equal(1, first.Value.Expired);
        Assert.Equal(0, second.Value.Expired);
        // Capacity released exactly once (3 available, not 5) and one event.
        Assert.Equal(3, provider.CapacityOffers.First().Capacity.Available);
        Assert.Single(events.Published);
    }

    [Fact]
    public void Expire_BeforeDeadline_Fails()
    {
        var now = DateTimeOffset.UtcNow;
        var commitment = Commitment.Propose(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, now.AddHours(1));
        Assert.True(commitment.Expire(now).IsFailure);
        Assert.Equal(CommitmentStatus.Proposed, commitment.Status);
    }
}
