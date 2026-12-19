namespace NanoFS25Updater.Core;

public sealed record MonitoringEvent(
    DateTimeOffset At,
    string ProfileId,
    string Kind,
    string Summary);

public sealed record AvailabilityHistory(
    int Samples,
    int Online,
    int Offline,
    double SuccessRate,
    int? AverageLatencyMs,
    int UnknownGaps,
    string HonestyNote);

public static class ServerMonitoring
{
    public static int AdaptiveIntervalSeconds(int configured, int consecutiveFailures, bool online)
    {
        configured = Math.Clamp(configured, 30, 3600);
        if (online && consecutiveFailures == 0) return configured;
        int factor = Math.Min(8, 1 << Math.Min(3, consecutiveFailures));
        return Math.Clamp(configured * factor, configured, 3600);
    }

    public static AvailabilityHistory Summarize(IReadOnlyList<ServerObservation> observations, TimeSpan gapThreshold)
    {
        var ordered = observations.OrderBy(o => o.At).ToList();
        int online = ordered.Count(o => o.Online);
        int offline = ordered.Count - online;
        var latencies = ordered.Where(o => o.Online && o.LatencyMs is > 0).Select(o => o.LatencyMs!.Value).ToList();
        int gaps = 0;
        for (int i = 1; i < ordered.Count; i++)
        {
            if (ordered[i].At - ordered[i - 1].At > gapThreshold) gaps++;
        }
        double rate = ordered.Count == 0 ? 0 : (double)online / ordered.Count;
        return new(
            ordered.Count,
            online,
            offline,
            rate,
            latencies.Count == 0 ? null : (int)Math.Round(latencies.Average()),
            gaps,
            "Observed while NanoFS25Updater was running. This is not guaranteed server uptime, and feed latency is not in-game ping.");
    }

    public static IReadOnlyList<MonitoringEvent> DetectSignificantChanges(
        IReadOnlyList<ServerObservation> observations,
        string profileId,
        long? largeDownloadBytes = 512L * 1024 * 1024)
    {
        var ordered = observations.OrderBy(o => o.At).ToList();
        var events = new List<MonitoringEvent>();
        int consecutiveOffline = 0;
        for (int i = 0; i < ordered.Count; i++)
        {
            var row = ordered[i];
            if (!row.Online)
            {
                consecutiveOffline++;
                if (consecutiveOffline == 3)
                    events.Add(new(row.At, profileId, "repeated-failures", "Repeated connection failures were observed."));
                if (consecutiveOffline >= 6)
                    events.Add(new(row.At, profileId, "extended-unavailable", "The server stayed unavailable across several checks."));
            }
            else consecutiveOffline = 0;

            if (i == 0) continue;
            var previous = ordered[i - 1];
            if (row.Online && previous.Online
                && !string.Equals(previous.Fingerprint, row.Fingerprint, StringComparison.OrdinalIgnoreCase)
                && previous.Fingerprint is not null && row.Fingerprint is not null)
                events.Add(new(row.At, profileId, "manifest", "The server manifest fingerprint changed."));
            if (row.Online && previous.Online
                && !string.Equals(previous.Map, row.Map, StringComparison.OrdinalIgnoreCase))
                events.Add(new(row.At, profileId, "map", $"Map changed from {previous.Map ?? "?"} to {row.Map ?? "?"}."));
            if (row.Online && previous.Online
                && !string.Equals(previous.Version, row.Version, StringComparison.OrdinalIgnoreCase))
                events.Add(new(row.At, profileId, "game-version",
                    $"Server game version changed from {previous.Version ?? "?"} to {row.Version ?? "?"}."));
        }
        _ = largeDownloadBytes;
        return events;
    }
}
