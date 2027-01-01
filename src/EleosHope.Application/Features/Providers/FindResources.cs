using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Entities;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.SharedKernel.Abstractions;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Application.Features.Providers;

public sealed record FindResourcesQuery(
    ResourceType Resource,
    double Latitude,
    double Longitude,
    int MinQuantity = 1,
    int Limit = 10,
    // Layer/territory context (ontology Slice 4): when the search
    // serves an incident, only providers attending its layers and
    // territory are candidates. Without context, plain capacity.
    IncidentEventType? EventType = null,
    IReadOnlyList<IncidentLayer>? AttendingLayers = null,
    string? TerritoryCountry = null,
    string? TerritoryRegion = null,
    string? TerritoryLocality = null,
    string? TerritoryPostalCode = null);

public sealed record ResourceCandidate(
    Guid ProviderId,
    string ProviderName,
    Guid OfferId,
    ResourceType Resource,
    int Available,
    double? DistanceKm,
    DateTimeOffset LastConfirmedAt,
    DateTimeOffset ExpiresAt);

/// <summary>Fresh, available capacity of one resource type.</summary>
internal sealed class AvailableCapacitySpecification(
    ResourceType resource, int minQuantity, DateTimeOffset now) : ISpecification<CapacityOffer>
{
    public bool IsSatisfiedBy(CapacityOffer offer) =>
        offer.Resource == resource
        && offer.Capacity.Available >= minQuantity
        && offer.IsFresh(now)
        && offer.Schedule.IsAvailableAt(now);
}

public sealed class FindResourcesHandler(
    IProviderRepository providers,
    IActorRepository actors,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<IReadOnlyList<ResourceCandidate>>> HandleAsync(
        FindResourcesQuery query, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CoordinationManage,
            ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<IReadOnlyList<ResourceCandidate>>(authorized.Error);

        if (!Enum.IsDefined(query.Resource))
            return Result.Failure<IReadOnlyList<ResourceCandidate>>(
                ApplicationErrors.Validation($"Unknown resource type '{(int)query.Resource}'."));

        var point = GeoPoint.Create(query.Latitude, query.Longitude);
        if (point.IsFailure)
            return Result.Failure<IReadOnlyList<ResourceCandidate>>(point.Error);
        if (query.MinQuantity < 1 || query.Limit < 1)
            return Result.Failure<IReadOnlyList<ResourceCandidate>>(
                ApplicationErrors.Validation("MinQuantity and Limit must be at least 1."));

        var now = clock.UtcNow;
        var territory = Territory.Create(
            query.TerritoryCountry, query.TerritoryRegion,
            query.TerritoryLocality, query.TerritoryPostalCode);
        if (territory.IsFailure)
            return Result.Failure<IReadOnlyList<ResourceCandidate>>(territory.Error);
        var specification = new AvailableCapacitySpecification(query.Resource, query.MinQuantity, now);
        var all = await providers.ListAsync(cancellationToken);

        // Logistics fallback (Arlex, 2026-12-20): an offer without a
        // located node uses the provider's consented on-duty position
        // for distance, so mobile providers still sort by proximity.
        var dutyByActor = (await actors.ListOnDutyAsync(now, cancellationToken))
            .ToDictionary(a => a.Id);

        var candidates = new List<ResourceCandidate>();
        foreach (var provider in all)
        foreach (var offer in provider.CapacityOffers.Where(specification.IsSatisfiedBy))
        {
            var distance = DistanceTo(provider, offer, point.Value)
                ?? DutyDistanceTo(provider, dutyByActor, point.Value);
            // A node with a declared service area only serves inside it;
            // offers without a node have no declared area and stay eligible.
            if (distance is { } km && NodeOf(provider, offer) is { } node && km > node.Area.RadiusKm)
                continue;
            if (query.EventType is { } eventType
                && query.AttendingLayers is { Count: > 0 } attendingLayers
                && !provider.CanAttend(eventType, attendingLayers, territory.Value))
                continue;
            candidates.Add(new ResourceCandidate(
                provider.Id, provider.DisplayName, offer.Id, offer.Resource,
                offer.Capacity.Available, distance, offer.LastConfirmedAt, offer.ExpiresAt));
        }

        // Nearest first (unknown distance last), then freshest confirmation.
        var ordered = candidates
            .OrderBy(c => c.DistanceKm ?? double.MaxValue)
            .ThenByDescending(c => c.LastConfirmedAt)
            .Take(query.Limit)
            .ToList();
        return Result.Success<IReadOnlyList<ResourceCandidate>>(ordered);
    }

    private static ProviderNode? NodeOf(Provider provider, CapacityOffer offer) =>
        offer.NodeId is { } nodeId
            ? provider.Nodes.FirstOrDefault(n => n.Id == nodeId)
            : null;

    private static double? DistanceTo(Provider provider, CapacityOffer offer, GeoPoint point) =>
        NodeOf(provider, offer) is { } node
            ? GeoDistance.KilometresBetween(node.Area.Center, point)
            : null;

    private static double? DutyDistanceTo(
        Provider provider,
        IReadOnlyDictionary<Guid, EleosHope.Domain.Identity.Aggregates.Actor> dutyByActor,
        GeoPoint point) =>
        dutyByActor.TryGetValue(provider.ActorId, out var actor)
        && actor.DutyLatitude is { } lat && actor.DutyLongitude is { } lon
            ? GeoDistance.KilometresBetween(GeoPoint.Create(lat, lon).Value, point)
            : null;
}
