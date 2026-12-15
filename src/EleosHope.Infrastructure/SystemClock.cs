using EleosHope.Application.Abstractions;

namespace EleosHope.Infrastructure;

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
