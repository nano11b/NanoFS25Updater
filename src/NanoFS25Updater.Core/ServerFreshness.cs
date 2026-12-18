namespace NanoFS25Updater.Core;

/// <summary>
/// Labels how fresh a server snapshot is so the UI never presents stale feed data as live.
/// </summary>
public static class ServerFreshness
{
    public static string Label(DateTimeOffset checkedAt, DateTimeOffset? now = null, bool offline = false)
    {
        if (offline) return "Cached · not live";
        var age = (now ?? DateTimeOffset.UtcNow) - checkedAt;
        if (age < TimeSpan.Zero) age = TimeSpan.Zero;
        if (age < TimeSpan.FromMinutes(2)) return "Live";
        if (age < TimeSpan.FromMinutes(15)) return $"Fresh · {Format(age)} ago";
        if (age < TimeSpan.FromHours(2)) return $"Stale · {Format(age)} ago";
        return $"Outdated · {Format(age)} ago";
    }

    public static bool IsStale(DateTimeOffset checkedAt, DateTimeOffset? now = null) =>
        (now ?? DateTimeOffset.UtcNow) - checkedAt >= TimeSpan.FromMinutes(15);

    public static string FormatLatency(TimeSpan elapsed) =>
        elapsed.TotalMilliseconds < 1 ? "<1 ms"
        : elapsed.TotalSeconds < 1 ? $"{elapsed.TotalMilliseconds:0} ms"
        : $"{elapsed.TotalSeconds:0.0} s";

    private static string Format(TimeSpan age) =>
        age.TotalHours >= 1 ? $"{age.TotalHours:0}h"
        : age.TotalMinutes >= 1 ? $"{age.TotalMinutes:0}m"
        : $"{Math.Max(1, (int)age.TotalSeconds)}s";
}
