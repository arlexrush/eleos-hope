using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Identity.Enums;

namespace EleosHope.Application.Abstractions;

public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs <paramref name="work"/> inside one database transaction: every
    /// SaveChanges and conditional update inside commits or rolls back
    /// together. Used where a claim (e.g. expiring a commitment) must be
    /// atomic with its side effects (capacity release, outbox event).
    /// </summary>
    Task<T> ExecuteInTransactionAsync<T>(
        Func<Task<T>> work, CancellationToken cancellationToken = default);
}

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

/// <summary>Publishes integration events (Wolverine/RabbitMQ outbox in Infrastructure).</summary>
public interface IEventPublisher
{
    Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken = default);
}

/// <summary>
/// Email of the Identity account behind a domain actor, by subject id.
/// Only ever read for the authenticated person's own identity header.
/// </summary>
public interface IAccountEmailLookup
{
    Task<string?> GetEmailBySubjectIdAsync(
        string subjectId, CancellationToken cancellationToken = default);
}

/// <summary>The actor behind the current request, resolved from the access token and mandate.</summary>
public interface ICurrentActor
{
    Guid ActorId { get; }
    /// <summary>Combinable attributes: volunteers carry Monitor|Provider.</summary>
    ActorRole Role { get; }
    IReadOnlyCollection<string> Scopes { get; }
    bool HasScope(string scope) => Scopes.Contains(scope);
    bool HasAttribute(ActorRole attribute) => Role.Has(attribute);
}

/// <summary>OAuth scopes granted to agent mandates; one per capability.</summary>
public static class Scopes
{
    public const string CasesReport = "cases:report";
    public const string CasesReadOwn = "cases:read-own";
    public const string CapacityPublish = "capacity:publish";
    public const string CommitmentsRespond = "commitments:respond";
    public const string CoordinationManage = "coordination:manage";
    public const string SituationReadAggregate = "situation:read-aggregate";
}
