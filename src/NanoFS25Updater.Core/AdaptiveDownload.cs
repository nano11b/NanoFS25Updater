namespace NanoFS25Updater.Core;

/// <summary>
/// Chooses download concurrency and retry delays within configured limits.
/// Does not assume HTTP Range support.
/// </summary>
public static class AdaptiveDownload
{
    public static int SuggestConcurrency(
        int configured,
        int min,
        int max,
        double recentBytesPerSecond,
        int consecutiveFailures,
        bool adaptive)
    {
        min = Math.Clamp(min, 1, 6);
        max = Math.Clamp(max, min, 6);
        configured = Math.Clamp(configured, min, max);
        if (!adaptive) return configured;
        if (consecutiveFailures >= 2) return min;
        if (recentBytesPerSecond <= 0) return Math.Min(configured, 2);
        if (recentBytesPerSecond < 512 * 1024) return Math.Max(min, Math.Min(configured, 2));
        if (recentBytesPerSecond > 8L * 1024 * 1024) return Math.Min(max, Math.Max(configured, 3));
        return configured;
    }

    public static TimeSpan RetryDelay(int attempt, int consecutiveFailures)
    {
        attempt = Math.Clamp(attempt, 0, 6);
        consecutiveFailures = Math.Clamp(consecutiveFailures, 0, 8);
        int seconds = Math.Min(30, (1 << attempt) + consecutiveFailures);
        return TimeSpan.FromSeconds(seconds);
    }

    public static int BoundedAttempts(int requested) => Math.Clamp(requested, 1, 4);

    public static bool CanResume(bool? rangesSupported, bool strongETag, bool sameKey) =>
        rangesSupported == true && strongETag && sameKey;
}
