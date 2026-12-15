using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Domain.Providers.ValueObjects;

public sealed class Capacity : ValueObject
{
    // For EF Core materialisation.
    protected Capacity() { }

    private Capacity(int total, int reserved)
    {
        Total = total;
        Reserved = reserved;
    }

    public int Total { get; private set; }
    public int Reserved { get; private set; }
    public int Available => Total - Reserved;

    public static Result<Capacity> Create(int total, int reserved = 0)
    {
        if (total < 0 || reserved < 0)
            return Result.Failure<Capacity>(new Error("capacity.negative", "Capacity cannot be negative."));
        if (reserved > total)
            return Result.Failure<Capacity>(new Error("capacity.reserved", "Reserved cannot exceed total."));
        return Result.Success(new Capacity(total, reserved));
    }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Total;
        yield return Reserved;
    }
}
