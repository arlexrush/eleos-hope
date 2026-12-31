using System.ComponentModel;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.Features.Providers;
using EleosHope.Domain.Providers.Enums;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace EleosHope.McpTools.Tools;

/// <summary>Provider and coordination tools. Thin wrappers over Application handlers.</summary>
[McpServerToolType]
public sealed class ProviderTools(
    PublishCapacityHandler publishCapacity,
    PublishTransportHandler publishTransport,
    FindResourcesHandler findResources,
    IProviderRepository providers,
    ICurrentActor current,
    IClock clock)
{
    [McpServerTool(Name = "publish_capacity"), Description(
        "Publish available capacity (beds, showers, food, blankets...) for your person's " +
        "own provider profile, derived from the authenticated account — no provider id " +
        "is needed or accepted from volunteers, and never invent one. Availability window " +
        "and expiry required. Every offer must be located " +
        "on the map to be manageable and trackable: always ask your person for the " +
        "address and coordinates where the resource or service can be disposed of. " +
        "Stale capacity is deprioritised, " +
        "so republish or confirm regularly. Fill the catalogue card (ficha) " +
        "with your person by chat: title, description and a photo of the " +
        "resource only (never people, faces or plates); the card appears " +
        "paginated in the console Recursos page, ordered by distance, " +
        "without the precise address.")]
    public async Task<string> PublishCapacity(
        [Description("Resource: Food, Water, Blanket, Clothing, HygieneKit, Shower, Bed, ShelterPlace, Transport, VolunteerPair, Accompaniment, Healthcare, CoveredSpace, Electricity or Presence.")]
        string resource,
        [Description("Total units available.")] int totalCapacity,
        [Description("Available from (ISO 8601).")] DateTimeOffset availableFrom,
        [Description("Available until (ISO 8601).")] DateTimeOffset availableUntil,
        [Description("When this offer expires if not confirmed again (ISO 8601).")] DateTimeOffset expiresAt,
        [Description("Optional node id when the capacity sits at a specific place.")] Guid? nodeId = null,
        [Description("Textual address where the offer is located; ask your person for it so logistics can place the offer.")] string? address = null,
        [Description("Latitude of the offer's place.")] double? latitude = null,
        [Description("Longitude of the offer's place.")] double? longitude = null,
        [Description("Service radius in km around the offer (default 10).")] double radiusKm = 10,
        [Description("Optional, ignored for volunteers (own profile is derived from the session); only Eleos_Coordinador/Administrator may name a provider.")] Guid? providerId = null,
        [Description("Catalogue card title you filled with your person by chat, e.g. '5 raciones de comida caliente'.")] string? title = null,
        [Description("Catalogue card description: what it is, conditions, schedule. Never people or exact location.")] string? description = null,
        [Description("Image key of the resource photo already stored in Eleos media, if any. Photo of the resource only: no people, faces or plates.")] string? imageKey = null,
        CancellationToken cancellationToken = default)
    {
        var command = new PublishCapacityCommand(
            providerId, nodeId,
            ToolSupport.ParseEnum<ResourceType>(resource, "resource"),
            totalCapacity, availableFrom, availableUntil, expiresAt,
            address, latitude, longitude, radiusKm, title, description, imageKey);
        return ToolSupport.Ok(await publishCapacity.HandleAsync(command, cancellationToken));
    }

    [McpServerTool(Name = "publish_transport"), Description(
        "Publish a transport offer for your person's own provider profile, derived from " +
        "the authenticated account — no provider id is needed or accepted from " +
        "volunteers, and never invent one. Transport mobilises other resources, so " +
        "declare mode, passenger/cargo capacity, wheelchair accessibility, centre and radius.")]
    public async Task<string> PublishTransport(
        [Description("Mode: OnFoot, Bicycle, Scooter, Motorcycle, Car or Van.")] string mode,
        [Description("Passenger capacity.")] int passengerCapacity,
        [Description("Cargo capacity in kg.")] int cargoCapacityKg,
        [Description("Whether it can carry a wheelchair user.")] bool wheelchairAccessible,
        [Description("Centre latitude of the service area.")] double centerLatitude,
        [Description("Centre longitude of the service area.")] double centerLongitude,
        [Description("Service radius in km.")] double radiusKm,
        [Description("Available from (ISO 8601).")] DateTimeOffset availableFrom,
        [Description("Available until (ISO 8601).")] DateTimeOffset availableUntil,
        [Description("Optional, ignored for volunteers (own profile is derived from the session); only Eleos_Coordinador/Administrator may name a provider.")] Guid? providerId = null,
        CancellationToken cancellationToken = default)
    {
        var command = new PublishTransportCommand(
            providerId,
            ToolSupport.ParseEnum<TransportMode>(mode, "mode"),
            passengerCapacity, cargoCapacityKg, wheelchairAccessible,
            centerLatitude, centerLongitude, radiusKm, availableFrom, availableUntil);
        return ToolSupport.Ok(await publishTransport.HandleAsync(command, cancellationToken));
    }

    [McpServerTool(Name = "find_resources"), Description(
        "Find fresh, available capacity of one resource type near a point, nearest first. " +
        "Eleos_Coordinador tool: the coordinating software uses it to build a response for a case.")]
    public async Task<string> FindResources(
        [Description("Resource type to look for.")] string resource,
        [Description("Latitude of the case (exact location stays server-side).")] double latitude,
        [Description("Longitude of the case.")] double longitude,
        [Description("Minimum units needed.")] int minQuantity = 1,
        [Description("Maximum candidates to return.")] int limit = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new FindResourcesQuery(
            ToolSupport.ParseEnum<ResourceType>(resource, "resource"),
            latitude, longitude, minQuantity, limit);
        return ToolSupport.Ok(await findResources.HandleAsync(query, cancellationToken));
    }

    [McpServerTool(Name = "public_situation_summary"), Description(
        "Aggregated public situation: currently available capacity by resource type. " +
        "Contains no case locations or personal data.")]
    public async Task<string> PublicSituationSummary(CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.SituationReadAggregate);
        if (authorized.IsFailure)
            throw new McpException($"{authorized.Error.Code}: {authorized.Error.Message}");

        var now = clock.UtcNow;
        var all = await providers.ListAsync(cancellationToken);
        var byResource = all
            .SelectMany(p => p.CapacityOffers)
            // Only capacity usable right now: availability window covering
            // this instant and offer not expired (future/past windows and
            // stale offers do not count as current public capacity).
            .Where(o => o.ExpiresAt > now
                        && o.Schedule.IsAvailableAt(now)
                        && o.Capacity.Available > 0)
            .GroupBy(o => o.Resource.ToString())
            .Select(g => new
            {
                resource = g.Key,
                available = g.Sum(o => o.Capacity.Available),
                offers = g.Count()
            })
            .OrderByDescending(x => x.available)
            .ToList();

        return ToolSupport.Ok(
            EleosHope.Domain.SharedKernel.Results.Result.Success(),
            new { generatedAt = now, capacityByResource = byResource });
    }
}
