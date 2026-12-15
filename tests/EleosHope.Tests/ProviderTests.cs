using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Xunit;

namespace EleosHope.Tests;

public class ProviderTests
{
    private static (Provider Provider, Guid OfferId) ProviderWithOffer(int total)
    {
        var provider = Provider.Register(Guid.NewGuid(), ProviderKind.Church, "Iglesia de barrio").Value;
        var now = DateTimeOffset.UtcNow;
        var window = TimeWindow.Create(now, now.AddHours(8)).Value;
        var offer = provider.PublishCapacity(
            nodeId: null, ResourceType.Bed, Capacity.Create(total).Value,
            new Schedule(window), now, now.AddHours(8));
        return (provider, offer.Id);
    }

    [Fact]
    public void Reserve_MoreThanAvailable_Fails()
    {
        var (provider, offerId) = ProviderWithOffer(total: 3);
        Assert.True(provider.ReserveCapacity(offerId, 4).IsFailure);
        Assert.Equal(3, provider.CapacityOffers.First().Capacity.Available);
    }

    [Fact]
    public void Reserve_WithinAvailable_SucceedsAndReleaseRestores()
    {
        var (provider, offerId) = ProviderWithOffer(total: 3);
        Assert.True(provider.ReserveCapacity(offerId, 2).IsSuccess);
        Assert.Equal(1, provider.CapacityOffers.First().Capacity.Available);
        Assert.True(provider.ReleaseCapacity(offerId, 2).IsSuccess);
        Assert.Equal(3, provider.CapacityOffers.First().Capacity.Available);
    }

    [Fact]
    public void Capacity_ReservedAboveTotal_IsRejected()
    {
        Assert.True(Capacity.Create(total: 2, reserved: 3).IsFailure);
    }
}
