using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.ValueObjects;

public sealed class Urgency : ValueObject
{
    // For EF Core materialisation.
    protected Urgency() { }

    private Urgency(UrgencyLevel level, string? reason)
    {
        Level = level;
        Reason = reason;
    }

    public UrgencyLevel Level { get; private set; }
    public string? Reason { get; private set; }

    public static Urgency Of(UrgencyLevel level, string? reason = null) => new(level, reason);

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Level;
        yield return Reason;
    }
}
