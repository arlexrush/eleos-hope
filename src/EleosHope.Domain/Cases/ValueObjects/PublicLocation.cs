using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Domain.Cases.ValueObjects;

/// <summary>
/// Aggregated location safe for public views (neighbourhood/area name only).
/// By construction it cannot carry coordinates or a street address.
/// </summary>
public sealed class PublicLocation : ValueObject
{
    // For EF Core materialisation.
    protected PublicLocation() { }

    private PublicLocation(string area) => Area = area;

    public string Area { get; private set; } = null!;

    public static Result<PublicLocation> Create(string area) =>
        string.IsNullOrWhiteSpace(area)
            ? Result.Failure<PublicLocation>(new Error("public_location.area", "Area is required."))
            : Result.Success(new PublicLocation(area.Trim()));

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Area;
    }
}
