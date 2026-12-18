using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class CachedServerOverviewTests
{
    [Fact]
    public void FromSnapshotMarksCachedStatusAndMap()
    {
        var remote = new RemoteMod("a", "A", "1.0", "abc", "SHA256", "a.zip", 10);
        var snapshot = new ServerSnapshot(
            "Impulse", null, "1.14", "Riverbend", 3, 16, null,
            [remote], true, DateTimeOffset.UtcNow.AddMinutes(-1));
        var overview = CachedServerOverview.FromSnapshot(snapshot);
        Assert.StartsWith("Cached ·", overview.Status);
        Assert.Equal("Riverbend", overview.Map);
        Assert.Equal("3 / 16", overview.Players);
        Assert.Equal("1", overview.RequiredMods);
        Assert.Contains("cached", overview.LastCheck, StringComparison.OrdinalIgnoreCase);
        Assert.False(overview.Stale);
    }

    [Fact]
    public void NeverCheckedUsesAccessTimestamp()
    {
        var accessed = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
        var overview = CachedServerOverview.NeverChecked(accessed);
        Assert.Contains("never checked", overview.Status, StringComparison.OrdinalIgnoreCase);
        Assert.True(overview.Stale);
        Assert.Contains("2026", overview.LastCheck);
    }
}
