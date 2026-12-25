using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Application.Features.Providers;

public sealed record PublishCapacityCommand(
    Guid ProviderId,
    Guid? NodeId,
    ResourceType Resource,
    int TotalCapacity,
    DateTimeOffset AvailableFrom,
    DateTimeOffset AvailableUntil,
    DateTimeOffset ExpiresAt,
    // Offer location (Arlex, 2026-12-20): every offer must be
    // manageable and trackable on the map — textual address + point
    // so logistics can dispose of the resource and compute distance
    // to the case. Required: either an existing located node or
    // latitude/longitude here (a provider node is then created).
    string? Address = null,
    double? Latitude = null,
    double? Longitude = null,
    double RadiusKm = 10);

public sealed record PublishCapacityResponse(Guid OfferId, int Available, DateTimeOffset ExpiresAt);

public sealed class PublishCapacityHandler(
    IProviderRepository providers,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<PublishCapacityResponse>> HandleAsync(
        PublishCapacityCommand command, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CapacityPublish,
            ActorRole.Provider, ActorRole.Monitor, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<PublishCapacityResponse>(authorized.Error);

        if (!Enum.IsDefined(command.Resource))
            return Result.Failure<PublishCapacityResponse>(
                ApplicationErrors.Validation($"Unknown resource type '{(int)command.Resource}'."));

        var provider = await providers.GetByIdAsync(command.ProviderId, cancellationToken);
        if (provider is null)
            return Result.Failure<PublishCapacityResponse>(ApplicationErrors.NotFound("Provider"));
        if (provider.ActorId != current.ActorId && !Authorization.IsEleosCoordinadorOrAdmin(current))
            return Result.Failure<PublishCapacityResponse>(
                ApplicationErrors.Forbidden("Capacity can only be published for your own provider."));

        var now = clock.UtcNow;
        if (command.ExpiresAt <= now)
            return Result.Failure<PublishCapacityResponse>(
                ApplicationErrors.Validation("Capacity expiry must be in the future."));

        var capacity = Capacity.Create(command.TotalCapacity);
        if (capacity.IsFailure)
            return Result.Failure<PublishCapacityResponse>(capacity.Error);

        var window = TimeWindow.Create(command.AvailableFrom, command.AvailableUntil);
        if (window.IsFailure)
            return Result.Failure<PublishCapacityResponse>(window.Error);

        var nodeId = command.NodeId;
        if (nodeId is { } existingNodeId
            && provider.Nodes.All(n => n.Id != existingNodeId))
            return Result.Failure<PublishCapacityResponse>(
                ApplicationErrors.Validation("The located node does not belong to this provider."));
        if (nodeId is null && (command.Latitude is null || command.Longitude is null))
            return Result.Failure<PublishCapacityResponse>(
                ApplicationErrors.Validation(
                    "Every offer must be located on the map: give its address and coordinates, or a located node."));
        if (nodeId is null && command.Latitude is { } lat && command.Longitude is { } lon)
        {
            var center = GeoPoint.Create(lat, lon);
            if (center.IsFailure)
                return Result.Failure<PublishCapacityResponse>(center.Error);
            var area = ServiceArea.Create(center.Value, command.RadiusKm);
            if (area.IsFailure)
                return Result.Failure<PublishCapacityResponse>(area.Error);
            var address = string.IsNullOrWhiteSpace(command.Address)
                ? null : command.Address.Trim();
            nodeId = provider.AddNode(address ?? provider.DisplayName, area.Value, address).Id;
        }

        var offer = provider.PublishCapacity(
            nodeId, command.Resource, capacity.Value,
            new Schedule(window.Value), now, command.ExpiresAt);

        // Outbox: publish before saving so the event row shares the transaction.
        await events.PublishAsync(new CapacityPublished(
            Guid.NewGuid(), now, provider.Id, offer.Id, command.Resource,
            offer.Capacity.Available, offer.ExpiresAt), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success(new PublishCapacityResponse(offer.Id, offer.Capacity.Available, offer.ExpiresAt));
    }
}
