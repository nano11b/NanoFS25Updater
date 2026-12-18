namespace NanoFS25Updater.Core;

/// <summary>
/// Formats a previously persisted <see cref="ServerSnapshot"/> for the Servers browser
/// without contacting the network.
/// </summary>
public sealed record CachedServerOverview(
    string Status,
    string Map,
    string Players,
    string GameVersion,
    string RequiredMods,
    string Compatibility,
    string PendingSize,
    string LastCheck,
    bool Stale)
{
    public static CachedServerOverview FromSnapshot(ServerSnapshot snapshot, DateTimeOffset? now = null)
    {
        var checkedAt = snapshot.CheckedAt;
        bool stale = ServerFreshness.IsStale(checkedAt, now);
        string freshness = ServerFreshness.Label(checkedAt, now, offline: true);
        string status = snapshot.ManifestAvailable
            ? $"Cached · {freshness}"
            : "Cached · incomplete manifest";
        string map = string.IsNullOrWhiteSpace(snapshot.Map) ? "—" : TextNormalization.DecodeEntities(snapshot.Map) ?? snapshot.Map;
        string players = snapshot.Players is { } count
            ? $"{count} / {snapshot.Slots?.ToString() ?? "?"}"
            : "—";
        string version = string.IsNullOrWhiteSpace(snapshot.Version) ? "—" : snapshot.Version;
        string required = snapshot.ManifestAvailable ? snapshot.Mods.Count.ToString() : "—";
        string compatibility = snapshot.ManifestAvailable
            ? "Cached list · switch to compare"
            : "Incomplete cache";
        return new(
            status,
            map,
            players,
            version,
            required,
            compatibility,
            "—",
            checkedAt.ToLocalTime().ToString("g") + " (cached)",
            stale);
    }

    public static CachedServerOverview NeverChecked(DateTimeOffset? lastAccessed = null) => new(
        "Unknown · never checked",
        "—",
        "—",
        "—",
        "—",
        "Switch to check",
        "—",
        lastAccessed is { } accessed ? accessed.ToLocalTime().ToString("g") : "Not checked",
        true);
}
