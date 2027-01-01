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

/// <summary>One logistics leg carried by a commitment event (no locations).</summary>
public sealed record CommitmentLegEvent(
    Guid OwnerActorId,
    string Description,
    DateTimeOffset DueAt);

/// <summary>
/// A commitment was proposed to a provider: the Worker turns this into a
/// notice in the provider actor's inbox, with the commitment id and legs
/// their agent needs to accept or decline. Public area only.
/// </summary>
public sealed record CommitmentProposed(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid CommitmentId,
    Guid CaseId,
    Guid ProviderId,
    Guid ProviderActorId,
    string PublicArea,
    int ReservedQuantity,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<CommitmentLegEvent> Legs,
    // True when the provider is the monitor who reported the case:
    // Eleos asks expressly whether they want to use their own
    // published resource in their incident (Arlex, 2026-12-26).
    // Optional so older outbox rows still deserialize.
    bool ReporterOwnOffer = false,
    // Resource proposed (e.g. Food), named in the provider notice.
    // Optional so older outbox rows still deserialize.
    string Resource = "") : IIntegrationEvent;

public sealed record CommitmentAccepted(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid CommitmentId,
    Guid CaseId,
    Guid ProviderId,
    // Monitor who reported the case, notified of the confirmation.
    // Optional so outbox rows written before this field still deserialize.
    Guid ReportedByActorId = default,
    string PublicArea = "",
    Guid ProviderActorId = default) : IIntegrationEvent;

/// <summary>The invited provider declined; the monitor is notified so
/// coordination can mobilise another provider.</summary>
public sealed record CommitmentDeclined(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid CommitmentId,
    Guid CaseId,
    Guid ProviderId,
    Guid ReportedByActorId,
    string PublicArea,
    Guid ProviderActorId = default) : IIntegrationEvent;

/// <summary>
/// An accepted resource entered the nearby radius of the case (or its
/// ETA dropped under the threshold): the monitor at the scene is
/// alerted once per commitment. Carries the estimated minutes and the
/// public area only — never the provider's exact position.
/// </summary>
public sealed record ResourceNearby(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid CommitmentId,
    Guid CaseId,
    Guid ProviderId,
    Guid ReportedByActorId,
    string PublicArea,
    int EtaMinutes) : IIntegrationEvent;

/// <summary>Provider confirmed through their agent that the resource
/// left; the reporting monitor is notified (Arlex, 2026-12-29).</summary>
public sealed record ResourceDepartureConfirmed(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid CommitmentId,
    Guid CaseId,
    Guid ProviderId,
    Guid ReportedByActorId,
    string PublicArea,
    Guid ProviderActorId = default) : IIntegrationEvent;

/// <summary>Reporting monitor confirmed through their agent that the
/// resource arrived; the provider is notified.</summary>
public sealed record ResourceArrivalConfirmed(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid CommitmentId,
    Guid CaseId,
    Guid ProviderId,
    Guid ReportedByActorId,
    string PublicArea,
    Guid ProviderActorId = default) : IIntegrationEvent;

public sealed record OutcomeRecorded(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid CaseId,
    string Outcome) : IIntegrationEvent;

/// <summary>
/// A declared second household member reported the same event the
/// family already reported: their requirements were summed with no
/// access, and the first household reporter must be asked through
/// their agent whether that person is of their house (Arlex,
/// 2027-01-01, option 2). Carries the minimum to recognise them —
/// their name — and the contribution id to answer with. Never the
/// exact point or household variables.
/// </summary>
public sealed record FamilyMemberVerificationRequested(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid CaseId,
    Guid ContributionId,
    Guid FirstReporterActorId,
    Guid PendingActorId,
    string PendingDisplayName,
    string PublicArea) : IIntegrationEvent;

/// <summary>
/// The first household reporter answered. The second member is
/// notified of the outcome for their own report: confirmed means
/// they are now a verified reporter of the household report;
/// rejected means they stay external and learn only their own
/// outcome, nothing about the family.
/// </summary>
public sealed record FamilyMemberVerificationDecided(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid CaseId,
    Guid ContributionId,
    Guid PendingActorId,
    bool Confirmed,
    string PublicArea) : IIntegrationEvent;

/// <summary>
/// The first household reporter did not answer within half an
/// hour, so the second member's report was annulled entirely,
/// summed requirements included (Arlex, 2027-01-01). The second
/// member is notified of the outcome for their own report only;
/// no case id travels, because no access was ever granted.
/// </summary>
public sealed record FamilyMemberVerificationAnnulled(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid CaseId,
    Guid ContributionId,
    Guid PendingActorId,
    string PublicArea) : IIntegrationEvent;

public sealed record CommitmentExpired(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid CommitmentId,
    Guid CaseId,
    Guid ProviderId) : IIntegrationEvent;
