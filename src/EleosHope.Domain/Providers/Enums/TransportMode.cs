namespace EleosHope.Domain.Providers.Enums;

/// <summary>
/// How a resource travels. The vehicle decides the real map route
/// (Arlex, 2026-12-31): Bicycle and Scooter ride cycleways,
/// Motorcycle, Car and Van ride the carriageway, OnFoot walks.
/// Persisted by name, so adding a value needs no migration.
/// </summary>
public enum TransportMode
{
    OnFoot,
    Bicycle,
    Motorcycle,
    Car,
    Van,
    Scooter
}
