using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class ServerFreshnessTests
{
    [Fact]
    public void LiveWithinTwoMinutes()
    {
        var now = DateTimeOffset.Parse("2026-12-18T20:00:00Z");
        Assert.Equal("Live", ServerFreshness.Label(now.AddMinutes(-1), now));
        Assert.False(ServerFreshness.IsStale(now.AddMinutes(-1), now));
    }

    [Fact]
    public void StaleAfterFifteenMinutes()
    {
        var now = DateTimeOffset.Parse("2026-12-18T20:00:00Z");
        Assert.Contains("Stale", ServerFreshness.Label(now.AddMinutes(-20), now));
        Assert.True(ServerFreshness.IsStale(now.AddMinutes(-20), now));
    }

    [Fact]
    public void OfflineIsCached()
    {
        var now = DateTimeOffset.Parse("2026-12-18T20:00:00Z");
        Assert.Equal("Cached · not live", ServerFreshness.Label(now, now, offline: true));
    }

    [Fact]
    public void LatencyFormatting()
    {
        Assert.Equal("42 ms", ServerFreshness.FormatLatency(TimeSpan.FromMilliseconds(42)));
        Assert.Equal("1.5 s", ServerFreshness.FormatLatency(TimeSpan.FromMilliseconds(1500)));
    }
}
