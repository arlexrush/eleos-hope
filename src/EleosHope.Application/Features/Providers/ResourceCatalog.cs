using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Application.Features.Providers;

public sealed record ResourceCatalogQuery(
    int Page = 1,
    int PageSize = 12,
    double? Latitude = null,
    double? Longitude = null,
    ResourceType? Resource = null);

/// <summary>One catalogue card. Privacy (Arlex, 2026-12-31): the card
/// shows the resource, its image, provider name, availability and
/// distance — never the precise address or coordinates of the offer;
/// those arrive only after the provider accepts a commitment.</summary>
public sealed record ResourceCatalogItem(
    Guid OfferId,
    string ProviderName,
    ResourceType Resource,
    string? Title,
    string? Description,
    string? ImageKey,
    int Available,
    double? DistanceKm,
    DateTimeOffset ExpiresAt,
    bool IsMine);

public sealed record ResourceCatalogResponse(
    int Page,
    int PageSize,
    int Total,
    int TotalPages,
    bool OrderedByDistance,
    IReadOnlyList<ResourceCatalogItem> Items);

/// <summary>
/// Paginated catalogue of available resources, ecommerce-style, in
/// the Eleos-served console (Arlex, 2026-12-31): the monitor browses
/// offer cards ordered by distance when a point is known — the
/// coordinates the console sends with the person's consent, or the
/// person's consented on-duty position — and by freshest
/// confirmation otherwise, saying so. Only fresh, currently
/// available offers; expired or exhausted cards never appear.
/// </summary>
public sealed class ResourceCatalogHandler(
    IProviderRepository providers,
    IActorRepository actors,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<ResourceCatalogResponse>> HandleAsync(
        ResourceCatalogQuery query, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CasesReadOwn,
            ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<ResourceCatalogResponse>(authorized.Error);
        if (query.Resource is { } resource && !Enum.IsDefined(resource))
            return Result.Failure<ResourceCatalogResponse>(
                ApplicationErrors.Validation("Unknown resource type."));

        var now = clock.UtcNow;
        GeoPoint? point = null;
        if (query.Latitude is { } lat && query.Longitude is { } lon)
        {
            var created = GeoPoint.Create(lat, lon);
            if (created.IsFailure)
                return Result.Failure<ResourceCatalogResponse>(created.Error);
            point = created.Value;
        }
        else
        {
            // Consented on-duty position of the browsing person, if any.
            var me = (await actors.ListOnDutyAsync(now, cancellationToken))
                .FirstOrDefault(a => a.Id == current.ActorId);
            if (me?.DutyLatitude is { } dLat && me.DutyLongitude is { } dLon)
                point = GeoPoint.Create(dLat, dLon).Value;
        }

        var items = new List<(ResourceCatalogItem Item, DateTimeOffset Confirmed)>();
        foreach (var provider in await providers.ListAsync(cancellationToken))
        foreach (var offer in provider.CapacityOffers)
        {
            if (offer.Capacity.Available < 1 || !offer.IsFresh(now)
                || !offer.Schedule.IsAvailableAt(now))
                continue;
            if (query.Resource is { } wanted && offer.Resource != wanted)
                continue;
            double? distance = null;
            if (point is not null && offer.NodeId is { } nodeId
                && provider.Nodes.FirstOrDefault(n => n.Id == nodeId) is { } node)
                distance = Math.Round(
                    GeoDistance.KilometresBetween(node.Area.Center, point), 1);
            items.Add((new ResourceCatalogItem(
                offer.Id, provider.DisplayName, offer.Resource,
                offer.Title, offer.Description, offer.ImageKey,
                offer.Capacity.Available, distance, offer.ExpiresAt,
                provider.ActorId == current.ActorId), offer.LastConfirmedAt));
        }

        var ordered = items
            .OrderBy(x => x.Item.DistanceKm ?? double.MaxValue)
            .ThenByDescending(x => x.Confirmed)
            .Select(x => x.Item)
            .ToList();
        var pageSize = Math.Clamp(query.PageSize, 1, 24);
        var totalPages = Math.Max(1, (int)Math.Ceiling(ordered.Count / (double)pageSize));
        var page = Math.Clamp(query.Page, 1, totalPages);
        return Result.Success(new ResourceCatalogResponse(
            page, pageSize, ordered.Count, totalPages,
            point is not null,
            ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList()));
    }
}
