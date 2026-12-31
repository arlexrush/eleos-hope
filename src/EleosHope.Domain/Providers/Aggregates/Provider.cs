using EleosHope.Domain.Providers.Entities;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.Events;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Domain.Providers.Aggregates;

/// <summary>Any person or organisation can be a provider, including the monitor.</summary>
public sealed class Provider : AggregateRoot<Guid>
{
    private readonly List<ProviderNode> _nodes = [];
    private readonly List<CapacityOffer> _capacityOffers = [];
    private readonly List<TransportOffer> _transportOffers = [];

    // For EF Core materialisation.
    private Provider() { }

    private Provider(Guid id, Guid actorId, ProviderKind kind, string displayName) : base(id)
    {
        ActorId = actorId;
        Kind = kind;
        DisplayName = displayName;
    }

    public Guid ActorId { get; private set; }
    public ProviderKind Kind { get; private set; }
    public string DisplayName { get; private set; } = null!;

    public IReadOnlyCollection<ProviderNode> Nodes => _nodes.AsReadOnly();
    public IReadOnlyCollection<CapacityOffer> CapacityOffers => _capacityOffers.AsReadOnly();
    public IReadOnlyCollection<TransportOffer> TransportOffers => _transportOffers.AsReadOnly();

    public static Result<Provider> Register(Guid actorId, ProviderKind kind, string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return Result.Failure<Provider>(new Error("provider.name", "Display name is required."));
        if (!Enum.IsDefined(kind))
            return Result.Failure<Provider>(new Error("provider.kind", "Unknown provider kind."));
        return Result.Success(new Provider(Guid.NewGuid(), actorId, kind, displayName.Trim()));
    }

    public ProviderNode AddNode(string name, ServiceArea area, string? address = null)
    {
        var node = new ProviderNode(Guid.NewGuid(), name, area, address);
        _nodes.Add(node);
        return node;
    }

    public CapacityOffer PublishCapacity(
        Guid? nodeId, ResourceType resource, Capacity capacity,
        Schedule schedule, DateTimeOffset now, DateTimeOffset expiresAt,
        string? title = null, string? description = null, string? imageKey = null)
    {
        var offer = new CapacityOffer(Guid.NewGuid(), nodeId, resource, capacity, schedule, now, expiresAt,
            title, description, imageKey);
        _capacityOffers.Add(offer);
        Raise(new CapacityPublished(Id, offer.Id, resource, capacity.Available));
        return offer;
    }

    public TransportOffer PublishTransport(
        TransportMode mode, int passengerCapacity, int cargoCapacityKg,
        bool wheelchairAccessible, ServiceArea area, Schedule schedule)
    {
        var offer = new TransportOffer(
            Guid.NewGuid(), mode, passengerCapacity, cargoCapacityKg, wheelchairAccessible, area, schedule);
        _transportOffers.Add(offer);
        return offer;
    }

    public Result ReserveCapacity(Guid offerId, int quantity)
    {
        var offer = _capacityOffers.FirstOrDefault(o => o.Id == offerId);
        return offer is null
            ? Result.Failure(new Error("provider.offer_not_found", "Capacity offer not found."))
            : offer.Reserve(quantity);
    }

    public Result ReleaseCapacity(Guid offerId, int quantity)
    {
        var offer = _capacityOffers.FirstOrDefault(o => o.Id == offerId);
        return offer is null
            ? Result.Failure(new Error("provider.offer_not_found", "Capacity offer not found."))
            : offer.Release(quantity);
    }
}
