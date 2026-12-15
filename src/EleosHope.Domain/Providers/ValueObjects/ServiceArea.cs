using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Domain.Providers.ValueObjects;

public sealed class ServiceArea : ValueObject
{
    private ServiceArea(GeoPoint center, double radiusKm)
    {
        Center = center;
        RadiusKm = radiusKm;
    }

    public GeoPoint Center { get; }
    public double RadiusKm { get; }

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
