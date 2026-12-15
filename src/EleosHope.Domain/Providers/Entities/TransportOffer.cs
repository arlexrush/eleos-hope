using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Providers.Entities;

/// <summary>Transport is essential: it mobilises every other resource.</summary>
public sealed class TransportOffer : Entity<Guid>
{
    internal TransportOffer(
        Guid id, TransportMode mode, int passengerCapacity, int cargoCapacityKg,
        bool wheelchairAccessible, ServiceArea area, Schedule schedule) : base(id)
    {
        Mode = mode;
        PassengerCapacity = passengerCapacity;
        CargoCapacityKg = cargoCapacityKg;
        WheelchairAccessible = wheelchairAccessible;
        Area = area;
        Schedule = schedule;
    }

    public TransportMode Mode { get; }
    public int PassengerCapacity { get; }
    public int CargoCapacityKg { get; }
    public bool WheelchairAccessible { get; }
    public ServiceArea Area { get; }
    public Schedule Schedule { get; }
}
