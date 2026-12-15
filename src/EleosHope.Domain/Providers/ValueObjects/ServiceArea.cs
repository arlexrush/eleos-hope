using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Domain.Providers.ValueObjects;

public sealed class ServiceArea : ValueObject
{
    // For EF Core materialisation.
    protected ServiceArea() { }

    private ServiceArea(GeoPoint center, double radiusKm)
    {
        Center = center;
        RadiusKm = radiusKm;
    }

    public GeoPoint Center { get; private set; } = null!;
    public double RadiusKm { get; private set; }

    public static Result<ServiceArea> Create(GeoPoint center, double radiusKm) =>
        radiusKm > 0
            ? Result.Success(new ServiceArea(center, radiusKm))
            : Result.Failure<ServiceArea>(new Error("service_area.radius", "Radius must be positive."));

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Center;
        yield return RadiusKm;
    }
}
