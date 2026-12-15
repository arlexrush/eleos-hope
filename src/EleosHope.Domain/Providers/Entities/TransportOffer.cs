using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Providers.Entities;

/// <summary>Transport is essential: it mobilises every other resource.</summary>
public sealed class TransportOffer : Entity<Guid>
{
    // For EF Core materialisation.
    protected TransportOffer() { }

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

    public TransportMode Mode { get; private set; }
    public int PassengerCapacity { get; private set; }
    public int CargoCapacityKg { get; private set; }
    public bool WheelchairAccessible { get; private set; }
    public ServiceArea Area { get; private set; } = null!;
    public Schedule Schedule { get; private set; } = null!;
}
