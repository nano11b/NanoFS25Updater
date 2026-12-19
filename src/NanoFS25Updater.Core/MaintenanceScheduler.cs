using System.Text.Json;

namespace NanoFS25Updater.Core;

public sealed record ScheduledJob
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = "Scheduled job";
    public string Kind { get; init; } = "health-check";
    public string Recurrence { get; init; } = "daily";
    public int Hour { get; init; } = 4;
    public int IntervalHours { get; init; } = 6;
    public string Days { get; init; } = "everyday";
    public string? ProfileId { get; init; }
    public int? QuietStartHour { get; init; }
    public int? QuietEndHour { get; init; }
    public int? BandwidthStartHour { get; init; }
    public int? BandwidthEndHour { get; init; }
    public int BandwidthLimitKiB { get; init; }
    public bool Enabled { get; init; }
    public DateTimeOffset? LastRun { get; init; }
    public DateTimeOffset? NextRun { get; init; }
    public string? LastResult { get; init; }
    public bool CatchUpUsed { get; init; }

    public static ScheduledJob Normalize(ScheduledJob? job)
    {
        job ??= new();
        var kind = (job.Kind ?? "").Trim().ToLowerInvariant();
        if (kind is not ("integrity" or "cache" or "health-check" or "sync" or "server-check"))
            kind = "health-check";
        var recurrence = (job.Recurrence ?? "daily").Trim().ToLowerInvariant();
        if (recurrence is not ("daily" or "weekly" or "custom")) recurrence = "daily";
        return job with
        {
            Id = string.IsNullOrWhiteSpace(job.Id) ? Guid.NewGuid().ToString("N") : job.Id.Trim(),
            Name = string.IsNullOrWhiteSpace(job.Name) ? "Scheduled job" : job.Name.Trim()[..Math.Min(job.Name.Trim().Length, 80)],
            Kind = kind,
            Recurrence = recurrence,
            Hour = job.Hour is >= 0 and <= 23 ? job.Hour : 4,
            IntervalHours = Math.Clamp(job.IntervalHours, 1, 168),
            Days = string.IsNullOrWhiteSpace(job.Days) ? "everyday" : job.Days.Trim().ToLowerInvariant(),
            ProfileId = string.IsNullOrWhiteSpace(job.ProfileId) ? null : job.ProfileId.Trim(),
            QuietStartHour = job.QuietStartHour is >= 0 and <= 23 ? job.QuietStartHour : null,
            QuietEndHour = job.QuietEndHour is >= 0 and <= 23 ? job.QuietEndHour : null,
            BandwidthStartHour = job.BandwidthStartHour is >= 0 and <= 23 ? job.BandwidthStartHour : null,
            BandwidthEndHour = job.BandwidthEndHour is >= 0 and <= 23 ? job.BandwidthEndHour : null,
            BandwidthLimitKiB = Math.Clamp(job.BandwidthLimitKiB, 0, 1024 * 1024)
        };
    }
}

public sealed record SchedulerGateContext(
    DateTimeOffset NowLocal,
    bool GameRunning,
    bool Busy,
    bool Offline,
    bool DiskReady,
    bool ProfileReady,
    bool AppStartedThisSession,
    DateTimeOffset SessionStartedAt);

public sealed record SchedulerDecision(
    ScheduledJob Job,
    string Outcome,
    string Reason,
    bool IsCatchUp);

/// <summary>
/// Evaluates due jobs without installing Windows tasks or waking the computer.
/// Missed jobs receive at most one catch-up after startup.
/// </summary>
public static class MaintenanceScheduler
{
    public static DateTimeOffset NextRun(ScheduledJob job, DateTimeOffset nowLocal)
    {
        job = ScheduledJob.Normalize(job);
        return job.Recurrence switch
        {
            "weekly" => NextWeekly(nowLocal, job.Hour, job.Days),
            "custom" => nowLocal.AddHours(job.IntervalHours),
            _ => NextDaily(nowLocal, job.Hour)
        };
    }

    public static SchedulerDecision Evaluate(ScheduledJob job, SchedulerGateContext context)
    {
        job = ScheduledJob.Normalize(job);
        if (!job.Enabled)
            return new(job, "Skipped", "Job is disabled.", false);
        if (InQuietHours(job, context.NowLocal) && job.Kind is not "health-check")
            return new(job, "Skipped", "Quiet hours are active.", false);
        if (job.Kind is "sync" or "integrity" && context.GameRunning)
            return new(job, "Skipped", "Farming Simulator 25 is running.", false);
        if (job.Kind is "sync" && (!context.DiskReady || !context.ProfileReady))
            return new(job, "Skipped", "The selected profile or mods folder is not ready.", false);
        if (job.Kind is "sync" or "server-check" && context.Offline)
            return new(job, "Skipped", "The server is offline.", false);
        if (context.Busy)
            return new(job, "Skipped", "Another job is already running.", false);

        bool due = IsDue(job, context.NowLocal);
        if (!due)
            return new(job, "Upcoming", "Not due yet.", false);

        bool missed = job.LastRun is { } last
            ? context.NowLocal - last.ToLocalTime() > ExpectedGap(job) + TimeSpan.FromHours(1)
            : context.AppStartedThisSession && job.NextRun is { } next && next.ToLocalTime() < context.SessionStartedAt;

        if (missed && job.CatchUpUsed)
            return new(job, "Skipped", "A missed run was already caught up this cycle.", false);

        return new(job, "Due", missed ? "Missed schedule; one catch-up is allowed." : "Schedule is due.", missed);
    }

    public static ScheduledJob AfterRun(ScheduledJob job, DateTimeOffset nowLocal, string result, bool catchUp)
    {
        job = ScheduledJob.Normalize(job);
        return job with
        {
            LastRun = nowLocal,
            NextRun = NextRun(job, nowLocal),
            LastResult = result,
            CatchUpUsed = catchUp
        };
    }

    public static int EffectiveBandwidth(ScheduledJob job, DateTimeOffset nowLocal, int globalLimit)
    {
        job = ScheduledJob.Normalize(job);
        if (job.BandwidthLimitKiB <= 0) return globalLimit;
        if (job.BandwidthStartHour is not { } start || job.BandwidthEndHour is not { } end)
            return job.BandwidthLimitKiB;
        return InsideWindow(nowLocal.Hour, start, end) ? job.BandwidthLimitKiB : globalLimit;
    }

    private static bool IsDue(ScheduledJob job, DateTimeOffset nowLocal)
    {
        if (job.NextRun is { } next) return nowLocal >= next.ToLocalTime();
        return job.Recurrence switch
        {
            "weekly" => nowLocal.Hour == job.Hour && DayAllowed(job.Days, nowLocal.DayOfWeek),
            "custom" => job.LastRun is null || nowLocal - job.LastRun.Value.ToLocalTime() >= TimeSpan.FromHours(job.IntervalHours),
            _ => nowLocal.Hour == job.Hour
        };
    }

    private static TimeSpan ExpectedGap(ScheduledJob job) => job.Recurrence switch
    {
        "weekly" => TimeSpan.FromDays(7),
        "custom" => TimeSpan.FromHours(job.IntervalHours),
        _ => TimeSpan.FromDays(1)
    };

    private static bool InQuietHours(ScheduledJob job, DateTimeOffset nowLocal)
    {
        if (job.QuietStartHour is not { } start || job.QuietEndHour is not { } end) return false;
        return InsideWindow(nowLocal.Hour, start, end);
    }

    public static bool InsideWindow(int hour, int start, int end)
    {
        if (start == end) return false;
        return start < end ? hour >= start && hour < end : hour >= start || hour < end;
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
}

public sealed class ScheduledJobStore
{
    private readonly string _path;

    public ScheduledJobStore(string appDataDirectory)
    {
        var root = Path.Combine(Path.GetFullPath(appDataDirectory), "scheduler");
        Directory.CreateDirectory(root);
        _path = Path.Combine(root, "jobs.json");
    }

    public async Task<IReadOnlyList<ScheduledJob>> LoadAsync(CancellationToken token = default)
    {
        var rows = await JsonFile.ReadAsync<List<ScheduledJob>>(_path, token) ?? [];
        return rows.Select(ScheduledJob.Normalize).ToList();
    }

    public Task SaveAsync(IEnumerable<ScheduledJob> jobs, CancellationToken token = default) =>
        JsonFile.WriteAsync(_path, jobs.Select(ScheduledJob.Normalize).ToList(), token);
}
