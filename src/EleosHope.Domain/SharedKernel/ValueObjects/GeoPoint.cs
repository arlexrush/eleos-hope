using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Domain.SharedKernel.ValueObjects;

/// <summary>Exact geographic point. Sensitive for cases: never expose in public views.</summary>
public sealed class GeoPoint : ValueObject
{
    // For EF Core materialisation.
    protected GeoPoint() { }

    private GeoPoint(double latitude, double longitude)
    {
        Latitude = latitude;
        Longitude = longitude;
    }

    public double Latitude { get; private set; }
    public double Longitude { get; private set; }

    public static Result<GeoPoint> Create(double latitude, double longitude)
    {
        if (latitude is < -90 or > 90 || double.IsNaN(latitude))
            return Result.Failure<GeoPoint>(new Error("geo.latitude", "Latitude must be between -90 and 90."));
        if (longitude is < -180 or > 180 || double.IsNaN(longitude))
            return Result.Failure<GeoPoint>(new Error("geo.longitude", "Longitude must be between -180 and 180."));
        return Result.Success(new GeoPoint(latitude, longitude));
    }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Latitude;
        yield return Longitude;
    }
}
