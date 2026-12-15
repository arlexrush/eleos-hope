using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Providers.Aggregates;

namespace EleosHope.Application.Abstractions;

/// <summary>One repository per aggregate root. Implementations live in Infrastructure.</summary>
public interface ICareCaseRepository
{
    Task<CareCase?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task AddAsync(CareCase careCase, CancellationToken cancellationToken = default);
}

public interface IProviderRepository
{
    Task<Provider?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Provider?> GetByActorIdAsync(Guid actorId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Provider>> ListAsync(CancellationToken cancellationToken = default);
    Task AddAsync(Provider provider, CancellationToken cancellationToken = default);
}

public interface ICommitmentRepository
{
    Task<Commitment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task AddAsync(Commitment commitment, CancellationToken cancellationToken = default);
    /// <summary>Proposed commitments whose deadline passed before <paramref name="now"/> (deadline watcher).</summary>
    Task<IReadOnlyList<Commitment>> ListExpiredProposedAsync(
        DateTimeOffset now, int limit, CancellationToken cancellationToken = default);
}

public interface IActorRepository
{
    Task<Actor?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Actor?> GetBySubjectIdAsync(string subjectId, CancellationToken cancellationToken = default);
    Task AddAsync(Actor actor, CancellationToken cancellationToken = default);
}
