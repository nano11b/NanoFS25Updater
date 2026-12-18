namespace NanoFS25Updater.Core;

/// <summary>
/// Opt-in schedule for automatic synchronization beyond the existing interval poll.
/// Interval mode keeps current ManifestSeconds behaviour; Daily/Weekly gate by local clock.
/// </summary>
public sealed record SyncScheduleOptions(
    string Mode = "interval",
    int Hour = 4,
    string Days = "everyday",
    int? MaintenanceStartHour = null,
    int? MaintenanceEndHour = null)
{
    public static SyncScheduleOptions Normalize(SyncScheduleOptions? options)
    {
        options ??= new();
        var mode = (options.Mode ?? "interval").Trim().ToLowerInvariant();
        if (mode is not ("off" or "interval" or "daily" or "weekly")) mode = "interval";
        int hour = options.Hour is >= 0 and <= 23 ? options.Hour : 4;
        var days = string.IsNullOrWhiteSpace(options.Days) ? "everyday" : options.Days.Trim().ToLowerInvariant();
        int? start = options.MaintenanceStartHour is >= 0 and <= 23 ? options.MaintenanceStartHour : null;
        int? end = options.MaintenanceEndHour is >= 0 and <= 23 ? options.MaintenanceEndHour : null;
        if (start is null || end is null) { start = null; end = null; }
        return new(mode, hour, days, start, end);
    }
}

public static class SyncScheduleGate
{
    public static bool AllowsAutoSync(
        bool autoSyncEnabled,
        SyncScheduleOptions schedule,
        DateTimeOffset nowLocal,
        bool gameRunning,
        bool busy,
        bool offline,
        bool diskReady)
    {
        if (!autoSyncEnabled || busy || gameRunning || offline || !diskReady) return false;
        schedule = SyncScheduleOptions.Normalize(schedule);
        if (schedule.Mode == "off") return false;
        if (!InsideMaintenanceWindow(schedule, nowLocal)) return false;
        return schedule.Mode switch
        {
            "interval" => true,
            "daily" => nowLocal.Hour == schedule.Hour,
            "weekly" => nowLocal.Hour == schedule.Hour && DayAllowed(schedule.Days, nowLocal.DayOfWeek),
            _ => true
        };
    }

    public static bool AllowsAutoCheck(SyncScheduleOptions schedule, DateTimeOffset nowLocal)
    {
        schedule = SyncScheduleOptions.Normalize(schedule);
        if (schedule.Mode == "off") return false;
        return InsideMaintenanceWindow(schedule, nowLocal);
    }

    public static DateTimeOffset NextFullCheck(
        SyncScheduleOptions schedule,
        DateTimeOffset nowLocal,
        int intervalSeconds)
    {
        schedule = SyncScheduleOptions.Normalize(schedule);
        return schedule.Mode switch
        {
            "off" => nowLocal.AddYears(10),
            "interval" => nowLocal.AddSeconds(Math.Clamp(intervalSeconds, 60, 86_400)),
            "daily" => NextDaily(nowLocal, schedule.Hour),
            "weekly" => NextWeekly(nowLocal, schedule.Hour, schedule.Days),
            _ => nowLocal.AddSeconds(Math.Clamp(intervalSeconds, 60, 86_400))
        };
    }

    public static string Describe(SyncScheduleOptions schedule)
    {
        schedule = SyncScheduleOptions.Normalize(schedule);
        var window = schedule.MaintenanceStartHour is { } start && schedule.MaintenanceEndHour is { } end
            ? $" · maintenance {start:00}:00–{end:00}:00 local"
            : "";
        return schedule.Mode switch
        {
            "off" => "Automatic sync schedule is off.",
            "interval" => "Automatic sync follows the manifest refresh interval." + window,
            "daily" => $"Automatic sync may run daily at {schedule.Hour:00}:00 local." + window,
            "weekly" => $"Automatic sync may run weekly ({schedule.Days}) at {schedule.Hour:00}:00 local." + window,
            _ => "Automatic sync uses the default interval."
        };
    }

    private static bool InsideMaintenanceWindow(SyncScheduleOptions schedule, DateTimeOffset nowLocal)
    {
        if (schedule.MaintenanceStartHour is not { } start || schedule.MaintenanceEndHour is not { } end)
            return true;
        int hour = nowLocal.Hour;
        if (start == end) return true;
        if (start < end) return hour >= start && hour < end;
        return hour >= start || hour < end; // overnight window
    }

    private static bool DayAllowed(string days, DayOfWeek day)
    {
        if (string.IsNullOrWhiteSpace(days) || days.Equals("everyday", StringComparison.OrdinalIgnoreCase))
            return true;
        var token = day switch
        {
            DayOfWeek.Monday => "mon",
            DayOfWeek.Tuesday => "tue",
            DayOfWeek.Wednesday => "wed",
            DayOfWeek.Thursday => "thu",
            DayOfWeek.Friday => "fri",
            DayOfWeek.Saturday => "sat",
            _ => "sun"
        };
        return days.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(part => part.StartsWith(token, StringComparison.OrdinalIgnoreCase)
                || part.Equals(day.ToString(), StringComparison.OrdinalIgnoreCase));
    }

    private static DateTimeOffset NextDaily(DateTimeOffset now, int hour)
    {
        var candidate = new DateTimeOffset(now.Year, now.Month, now.Day, hour, 0, 0, now.Offset);
        if (candidate <= now) candidate = candidate.AddDays(1);
        return candidate;
    }

    private static DateTimeOffset NextWeekly(DateTimeOffset now, int hour, string days)
    {
        for (int i = 0; i < 8; i++)
        {
            var candidate = now.Date.AddDays(i).AddHours(hour);
            var stamped = new DateTimeOffset(candidate, now.Offset);
            if (stamped <= now) continue;
            if (DayAllowed(days, stamped.DayOfWeek)) return stamped;
        }
        return now.AddDays(7);
    }
}
