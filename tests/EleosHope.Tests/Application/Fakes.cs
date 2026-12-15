using EleosHope.Application.Abstractions;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;

namespace EleosHope.Tests.Application;

internal sealed class FakeCareCaseRepository : ICareCaseRepository
{
    public Dictionary<Guid, CareCase> Store { get; } = [];
    public Task<CareCase?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.GetValueOrDefault(id));
    public Task AddAsync(CareCase careCase, CancellationToken cancellationToken = default)
    {
        Store[careCase.Id] = careCase;
        return Task.CompletedTask;
    }
}

internal sealed class FakeProviderRepository : IProviderRepository
{
    public Dictionary<Guid, Provider> Store { get; } = [];
    public Task<Provider?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.GetValueOrDefault(id));
    public Task<Provider?> GetByActorIdAsync(Guid actorId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.Values.FirstOrDefault(p => p.ActorId == actorId));
    public Task<IReadOnlyList<Provider>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Provider>>(Store.Values.ToList());
    public Task AddAsync(Provider provider, CancellationToken cancellationToken = default)
    {
        Store[provider.Id] = provider;
        return Task.CompletedTask;
    }
}

internal sealed class FakeCommitmentRepository : ICommitmentRepository
{
    public Dictionary<Guid, Commitment> Store { get; } = [];
    public Task<Commitment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.GetValueOrDefault(id));
    public Task AddAsync(Commitment commitment, CancellationToken cancellationToken = default)
    {
        Store[commitment.Id] = commitment;
        return Task.CompletedTask;
    }
    public Task<IReadOnlyList<Commitment>> ListExpiredProposedAsync(
        DateTimeOffset now, int limit, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Commitment>>(Store.Values
            .Where(c => c.Status == CommitmentStatus.Proposed && c.ExpiresAt < now)
            .OrderBy(c => c.ExpiresAt).Take(limit).ToList());
}

internal sealed class FakeActorRepository : IActorRepository
{
    public Dictionary<Guid, Actor> Store { get; } = [];
    public Task<Actor?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.GetValueOrDefault(id));
    public Task<Actor?> GetBySubjectIdAsync(string subjectId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Store.Values.FirstOrDefault(a => a.SubjectId == subjectId));
    public Task AddAsync(Actor actor, CancellationToken cancellationToken = default)
    {
        Store[actor.Id] = actor;
        return Task.CompletedTask;
    }
}

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Saves { get; private set; }
    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saves++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = now;
}

internal sealed class FakeEventPublisher : IEventPublisher
{
    public List<IIntegrationEvent> Published { get; } = [];
    public Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        Published.Add(integrationEvent);
        return Task.CompletedTask;
    }
}

internal sealed class FakeCurrentActor(Guid actorId, ActorRole role, params string[] scopes) : ICurrentActor
{
    public Guid ActorId { get; } = actorId;
    public ActorRole Role { get; } = role;
    public IReadOnlyCollection<string> Scopes { get; } = scopes;
}
