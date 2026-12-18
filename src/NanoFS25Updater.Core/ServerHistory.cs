using System.Text;
using System.Text.Json;

namespace NanoFS25Updater.Core;

/// <summary>
/// One observed server sample. Gaps while the app is closed are not invented as uptime.
/// </summary>
public sealed record ServerObservation(
    DateTimeOffset At,
    string ProfileId,
    bool Online,
    int? LatencyMs,
    int? Players,
    int? Slots,
    string? Map,
    string? Version,
    string? Fingerprint,
    string? Note);

public sealed record ServerHistoryWindowSummary(
    string WindowLabel,
    int Samples,
    int OnlineSamples,
    int OfflineSamples,
    int? AverageLatencyMs,
    int FingerprintChanges,
    string HonestyNote)
{
    public string OnlineLabel => Samples == 0 ? "No samples" : $"{OnlineSamples}/{Samples} online observations";
    public string LatencyLabel => AverageLatencyMs is { } ms ? $"{ms} ms avg (app-measured)" : "Latency not measured";
}

public sealed record ServerChangeEvent(
    DateTimeOffset At,
    string ProfileId,
    string Summary,
    string? PreviousFingerprint,
    string? NextFingerprint);

/// <summary>
/// Append-only JSONL history under app-data/history/{profileId}.jsonl.
/// Prefer this over SQLite while volumes stay low.
/// </summary>
public sealed class ServerHistoryStore
{
    private readonly string _root;
    private const int MaxLinesPerProfile = 5_000;

    public ServerHistoryStore(string appDataDirectory)
    {
        _root = Path.Combine(Path.GetFullPath(appDataDirectory), "history");
        Directory.CreateDirectory(_root);
    }

    public string PathFor(string profileId)
    {
        var safe = Sanitize(profileId);
        return Path.Combine(_root, safe + ".jsonl");
    }

    public async Task AppendAsync(ServerObservation observation, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(observation.ProfileId)) return;
        var path = PathFor(observation.ProfileId);
        FileSafety.RejectLinks(path);
        Directory.CreateDirectory(_root);
        var line = JsonSerializer.Serialize(observation) + "\n";
        await File.AppendAllTextAsync(path, line, Encoding.UTF8, token);
        await TrimIfNeededAsync(path, token);
    }

    public async Task<IReadOnlyList<ServerObservation>> ReadAsync(
        string profileId,
        DateTimeOffset? since = null,
        int limit = 500,
        CancellationToken token = default)
    {
        var path = PathFor(profileId);
        if (!File.Exists(path)) return [];
        FileSafety.RejectLinks(path);
        var lines = await File.ReadAllLinesAsync(path, token);
        var list = new List<ServerObservation>();
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                var row = JsonSerializer.Deserialize<ServerObservation>(line);
                if (row is null) continue;
                if (since is { } start && row.At < start) continue;
                list.Add(row);
            }
            catch (JsonException) { }
        }
        return list
            .OrderByDescending(o => o.At)
            .Take(Math.Clamp(limit, 1, MaxLinesPerProfile))
            .ToList();
    }

    public static ServerHistoryWindowSummary Summarize(
        IEnumerable<ServerObservation> observations,
        string windowLabel,
        DateTimeOffset now,
        TimeSpan window)
    {
        var since = now - window;
        var slice = observations.Where(o => o.At >= since).ToList();
        int online = slice.Count(o => o.Online);
        int offline = slice.Count - online;
        var latencies = slice.Where(o => o.LatencyMs is > 0).Select(o => o.LatencyMs!.Value).ToList();
        int changes = CountFingerprintChanges(slice.OrderBy(o => o.At));
        return new(
            windowLabel,
            slice.Count,
            online,
            offline,
            latencies.Count == 0 ? null : (int)Math.Round(latencies.Average()),
            changes,
            "Counts only while NanoFS25Updater was running and checked this server — not true uptime or in-game ping.");
    }

    public static IReadOnlyList<ServerChangeEvent> DetectChanges(IEnumerable<ServerObservation> observations)
    {
        var ordered = observations
            .Where(o => o.Online && !string.IsNullOrWhiteSpace(o.Fingerprint))
            .OrderBy(o => o.At)
            .ToList();
        var changes = new List<ServerChangeEvent>();
        for (int i = 1; i < ordered.Count; i++)
        {
            var previous = ordered[i - 1];
            var next = ordered[i];
            if (string.Equals(previous.Fingerprint, next.Fingerprint, StringComparison.OrdinalIgnoreCase))
                continue;
            var parts = new List<string>();
            if (!string.Equals(previous.Map, next.Map, StringComparison.OrdinalIgnoreCase))
                parts.Add($"map {previous.Map ?? "?"} → {next.Map ?? "?"}");
            if (!string.Equals(previous.Version, next.Version, StringComparison.OrdinalIgnoreCase))
                parts.Add($"version {previous.Version ?? "?"} → {next.Version ?? "?"}");
            parts.Add("manifest fingerprint changed");
            changes.Add(new(next.At, next.ProfileId, string.Join(" · ", parts), previous.Fingerprint, next.Fingerprint));
        }
        return changes.OrderByDescending(c => c.At).ToList();
    }

    private static int CountFingerprintChanges(IEnumerable<ServerObservation> ordered)
    {
        string? previous = null;
        int changes = 0;
        foreach (var row in ordered)
        {
            if (string.IsNullOrWhiteSpace(row.Fingerprint)) continue;
            if (previous is not null
                && !previous.Equals(row.Fingerprint, StringComparison.OrdinalIgnoreCase))
                changes++;
            previous = row.Fingerprint;
        }
        return changes;
    }

    private async Task TrimIfNeededAsync(string path, CancellationToken token)
    {
        var lines = await File.ReadAllLinesAsync(path, token);
        if (lines.Length <= MaxLinesPerProfile) return;
        var keep = lines.Skip(lines.Length - MaxLinesPerProfile).ToArray();
        await File.WriteAllLinesAsync(path, keep, token);
    }

    private static string Sanitize(string profileId)
    {
        var chars = profileId.Trim().Select(c =>
            char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray();
        var text = new string(chars);
        return string.IsNullOrWhiteSpace(text) ? "profile" : text[..Math.Min(text.Length, 64)];
    }
}

/// <summary>
/// Actionable readiness checklist rows for the Dashboard.
/// </summary>
public sealed record ReadinessCheckItem(string Label, string State, string Detail, string Tone)
{
    public static IReadOnlyList<ReadinessCheckItem> Build(
        ReadinessState overall,
        bool configurationReady,
        bool feedAccess,
        bool offline,
        bool manifestCurrent,
        bool planReady,
        bool needsDownload,
        bool dlcRequired,
        bool gameRunning)
    {
        return
        [
            Item("Game / mods folder", configurationReady, "Verified", "Configuration required",
                configurationReady ? "Writable mods folder selected." : "Select FS25 and a writable mods folder in Settings."),
            Item("Server feed", feedAccess && !offline, feedAccess ? "Verified" : "Failed",
                offline ? "Warning" : "Failed",
                !feedAccess ? "Enter the feed access code or use a community feed."
                    : offline ? "Using cached data — live feed unreachable."
                    : "Feed responded."),
            Item("Manifest", manifestCurrent, "Verified", "Warning",
                manifestCurrent ? "Local comparison matches the current fingerprint."
                    : "Check the server to refresh the active mod list."),
            Item("Synchronization", planReady && !needsDownload && !dlcRequired, "Verified",
                dlcRequired || needsDownload ? "Warning" : "Unknown",
                dlcRequired ? "Platform DLC is required."
                    : needsDownload ? "Archives need download or verification."
                    : planReady ? "Local mods match the server."
                    : "Run Check to build a sync plan."),
            Item("Play readiness", overall == ReadinessState.ReadyToPlay, "Verified",
                gameRunning ? "Info" : "Warning",
                overall == ReadinessState.ReadyToPlay ? "Ready to join."
                    : gameRunning ? "Close the game before synchronizing."
                    : ReadinessLogic.Label(overall) + ".")
        ];
    }

    private static ReadinessCheckItem Item(
        string label, bool ok, string okState, string badState, string detail) =>
        new(label, ok ? okState : badState, detail, ok ? "Verified" : badState);
}
