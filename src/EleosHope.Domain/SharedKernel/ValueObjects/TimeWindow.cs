using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Domain.SharedKernel.ValueObjects;

public sealed class TimeWindow : ValueObject
{
    // For EF Core materialisation.
    protected TimeWindow() { }

    private TimeWindow(DateTimeOffset startsAt, DateTimeOffset endsAt)
    {
        StartsAt = startsAt;
        EndsAt = endsAt;
    }

    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }

    public static Result<TimeWindow> Create(DateTimeOffset startsAt, DateTimeOffset endsAt) =>
        endsAt > startsAt
            ? Result.Success(new TimeWindow(startsAt, endsAt))
            : Result.Failure<TimeWindow>(new Error("time_window.order", "End must be after start."));

    public bool Contains(DateTimeOffset instant) => instant >= StartsAt && instant <= EndsAt;

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return StartsAt;
        yield return EndsAt;
    }
}
