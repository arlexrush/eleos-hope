using EleosHope.Domain.SharedKernel.ValueObjects;
using Xunit;

namespace EleosHope.Tests;

public class SharedKernelTests
{
    [Theory]
    [InlineData(91, 0)]
    [InlineData(0, 181)]
    [InlineData(double.NaN, 0)]
    public void GeoPoint_OutOfRange_IsRejected(double lat, double lon)
    {
        Assert.True(GeoPoint.Create(lat, lon).IsFailure);
    }

    [Fact]
    public void GeoPoint_EqualityByValue()
    {
        Assert.Equal(GeoPoint.Create(39.47, -0.38).Value, GeoPoint.Create(39.47, -0.38).Value);
    }

    [Fact]
    public void TimeWindow_EndBeforeStart_IsRejected()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.True(TimeWindow.Create(now, now.AddHours(-1)).IsFailure);
    }
}
