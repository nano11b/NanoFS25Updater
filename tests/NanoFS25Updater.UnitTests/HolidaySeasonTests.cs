using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class HolidaySeasonTests
{
    [Theory]
    [InlineData(11, false)]
    [InlineData(12, true)]
    [InlineData(1, false)]
    public void DecemberGateMatchesMonth(int month, bool expected)
    {
        var when = new DateTimeOffset(2026, month, 15, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(expected, HolidaySeason.IsDecember(when));
        Assert.Equal(expected, HolidaySeason.LightsActive(true, when));
        Assert.False(HolidaySeason.LightsActive(false, when));
    }
}
