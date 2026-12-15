using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Domain.Providers.ValueObjects;

/// <summary>Availability window of an offer; recurring schedules come later.</summary>
public sealed class Schedule : ValueObject
{
    public Schedule(TimeWindow window) => Window = window;

    public TimeWindow Window { get; }

    public bool IsAvailableAt(DateTimeOffset instant) => Window.Contains(instant);

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Window;
    }
}
