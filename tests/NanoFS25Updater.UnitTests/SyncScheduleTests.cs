using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class SyncScheduleTests
{
    [Fact]
    public void AllowsAutoSyncRespectsGameRunningAndMaintenance()
    {
        var schedule = new SyncScheduleOptions("interval", 4, "everyday", 2, 6);
        var inside = new DateTimeOffset(2026, 3, 1, 3, 0, 0, TimeSpan.Zero);
        Assert.True(SyncScheduleGate.AllowsAutoSync(true, schedule, inside, false, false, false, true));
        Assert.False(SyncScheduleGate.AllowsAutoSync(true, schedule, inside, gameRunning: true, false, false, true));
        var outside = new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);
        Assert.False(SyncScheduleGate.AllowsAutoSync(true, schedule, outside, false, false, false, true));
    }

    [Fact]
    public void WeeklyModeRequiresMatchingDayAndHour()
    {
        var schedule = new SyncScheduleOptions("weekly", 5, "mon,wed", null, null);
        // 2026-03-02 is Monday
        var monday = new DateTimeOffset(2026, 3, 2, 5, 15, 0, TimeSpan.Zero);
        Assert.True(SyncScheduleGate.AllowsAutoSync(true, schedule, monday, false, false, false, true));
        var tuesday = new DateTimeOffset(2026, 3, 3, 5, 15, 0, TimeSpan.Zero);
        Assert.False(SyncScheduleGate.AllowsAutoSync(true, schedule, tuesday, false, false, false, true));
    }

    [Fact]
    public void NextFullCheckForDailyAdvancesPastNow()
    {
        var now = new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);
        var next = SyncScheduleGate.NextFullCheck(new SyncScheduleOptions("daily", 4, "everyday"), now, 900);
        Assert.Equal(new DateTimeOffset(2026, 3, 2, 4, 0, 0, TimeSpan.Zero), next);
    }

    [Fact]
    public void NormalizeClampsInvalidMode()
    {
        var normalized = SyncScheduleOptions.Normalize(new SyncScheduleOptions("nope", 99, "", 1, null));
        Assert.Equal("interval", normalized.Mode);
        Assert.Equal(4, normalized.Hour);
        Assert.Null(normalized.MaintenanceStartHour);
    }
}
