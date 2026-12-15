using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Providers.Enums;

namespace EleosHope.Application.IntegrationEvents;

/// <summary>
/// Serializable contracts for other modules/workers. Data-minimal by design:
/// none of them carries an exact location.
/// </summary>
public interface IIntegrationEvent
{
    Guid EventId { get; }
    DateTimeOffset OccurredAt { get; }
}

public sealed record CaseReported(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid CaseId,
    Guid ReportedByActorId,
    string PublicArea,
    UrgencyLevel Urgency,
    int PeopleCount) : IIntegrationEvent;

public sealed record CapacityPublished(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid ProviderId,
    Guid OfferId,
    ResourceType Resource,
    int Available,
    DateTimeOffset ExpiresAt) : IIntegrationEvent;

public sealed record CommitmentAccepted(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid CommitmentId,
    Guid CaseId,
    Guid ProviderId) : IIntegrationEvent;

public sealed record OutcomeRecorded(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid CaseId,
    string Outcome) : IIntegrationEvent;

public sealed record CommitmentExpired(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid CommitmentId,
    Guid CaseId,
    Guid ProviderId) : IIntegrationEvent;
