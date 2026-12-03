using Pantry.Api.Common;

namespace Pantry.Api.Tests.Common;

public class ClockTests
{
    [Fact]
    public void Ljubljana_0030_on_Dec3_maps_to_Dec3()
    {
        var clock = new LjubljanaClock(TimeProvider.System);
        var utc = new DateTimeOffset(2026, 12, 2, 23, 30, 0, TimeSpan.Zero);
        Assert.Equal(new DateOnly(2026, 12, 3), clock.ToLocalDate(utc));
    }
}
