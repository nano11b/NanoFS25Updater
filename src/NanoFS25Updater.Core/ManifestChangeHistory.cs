namespace NanoFS25Updater.Core;

public sealed record ManifestModDelta(
    string Id,
    string FileName,
    string Change,
    string? PreviousVersion,
    string? CurrentVersion,
    string? PreviousHash,
    string? CurrentHash,
    bool ObservedOnly);

public sealed record ManifestChangeSnapshot(
    string Id,
    string ProfileId,
    DateTimeOffset ObservedAt,
    string Fingerprint,
    string? GameVersion,
    string? Map,
    IReadOnlyList<RemoteMod> Mods);

public sealed record ManifestComparison(
    int Added,
    int Updated,
    int Removed,
    int ChecksumChanges,
    long? EstimatedDownloadBytes,
    IReadOnlyList<ManifestModDelta> Deltas,
    string Summary);

/// <summary>
/// Records observed manifest snapshots. Does not invent changelogs the server did not publish.
/// </summary>
public sealed class ManifestChangeHistoryStore
{
    private readonly string _root;
    private const int MaxSnapshots = 40;

    public ManifestChangeHistoryStore(string appDataDirectory)
    {
        _root = Path.Combine(Path.GetFullPath(appDataDirectory), "manifest-history");
        Directory.CreateDirectory(_root);
    }

    public string PathFor(string profileId) =>
        Path.Combine(_root, Sanitize(profileId) + ".json");

    public async Task RecordAsync(string profileId, ServerSnapshot snapshot, CancellationToken token = default)
    {
        var path = PathFor(profileId);
        var existing = await ReadAsync(profileId, token);
        if (existing.Count > 0
            && existing[0].Fingerprint.Equals(snapshot.Fingerprint, StringComparison.OrdinalIgnoreCase)
            && string.Equals(existing[0].Map, snapshot.Map, StringComparison.OrdinalIgnoreCase)
            && string.Equals(existing[0].GameVersion, snapshot.Version, StringComparison.OrdinalIgnoreCase))
            return;

        var next = new ManifestChangeSnapshot(
            Guid.NewGuid().ToString("N"),
            profileId,
            snapshot.CheckedAt,
            snapshot.Fingerprint,
            snapshot.Version,
            snapshot.Map,
            snapshot.Mods);
        var rows = existing.Prepend(next).Take(MaxSnapshots).ToList();
        await JsonFile.WriteAsync(path, rows, token);
    }

    public async Task<IReadOnlyList<ManifestChangeSnapshot>> ReadAsync(string profileId, CancellationToken token = default)
    {
        var rows = await JsonFile.ReadAsync<List<ManifestChangeSnapshot>>(PathFor(profileId), token) ?? [];
        return rows.OrderByDescending(r => r.ObservedAt).ToList();
    }

    public static ManifestComparison Compare(ServerSnapshot? previous, ServerSnapshot current, SyncPlan? lastSync = null)
    {
        var before = (previous?.Mods ?? []).ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
        var now = current.Mods.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
        var deltas = new List<ManifestModDelta>();
        foreach (var mod in current.Mods)
        {
            if (!before.TryGetValue(mod.Id, out var old))
            {
                deltas.Add(new(mod.Id, mod.FileName ?? mod.Id, "added", null, mod.Version, null, mod.ServerHash, true));
                continue;
            }
            bool version = !string.Equals(old.Version, mod.Version, StringComparison.OrdinalIgnoreCase);
            bool hash = !string.Equals(old.ServerHash, mod.ServerHash, StringComparison.OrdinalIgnoreCase);
            if (version || hash)
            {
                deltas.Add(new(mod.Id, mod.FileName ?? mod.Id, hash && !version ? "checksum" : "updated",
                    old.Version, mod.Version, old.ServerHash, mod.ServerHash, true));
            }
        }
        foreach (var old in previous?.Mods ?? [])
        {
            if (!now.ContainsKey(old.Id))
                deltas.Add(new(old.Id, old.FileName ?? old.Id, "removed", old.Version, null, old.ServerHash, null, true));
        }

        if (lastSync is not null)
        {
            deltas = deltas.Select(delta =>
            {
                var local = lastSync.Mods.FirstOrDefault(m =>
                    m.FileName.Equals(delta.FileName, StringComparison.OrdinalIgnoreCase));
                bool verified = local is { Status: ModStatus.UpToDate, Local.Sha256: not null };
                return delta with { ObservedOnly = !verified };
            }).ToList();
        }

        int added = deltas.Count(d => d.Change == "added");
        int updated = deltas.Count(d => d.Change == "updated");
        int removed = deltas.Count(d => d.Change == "removed");
        int checksums = deltas.Count(d => d.Change is "checksum" or "updated" && d.PreviousHash != d.CurrentHash);
        long? bytes = current.Mods
            .Where(m => deltas.Any(d => d.Id.Equals(m.Id, StringComparison.OrdinalIgnoreCase) && d.Change is "added" or "updated" or "checksum"))
            .All(m => m.Size.HasValue)
            ? current.Mods.Where(m => deltas.Any(d => d.Id.Equals(m.Id, StringComparison.OrdinalIgnoreCase) && d.Change is "added" or "updated" or "checksum"))
                .Sum(m => m.Size!.Value)
            : null;

        var summary = previous is null
            ? "No previous snapshot is available."
            : $"{added} added · {updated} updated · {removed} removed · {checksums} checksum change(s). Observed from the server list; archive verification is separate.";
        if (previous is not null && !string.Equals(previous.Map, current.Map, StringComparison.OrdinalIgnoreCase))
            summary += $" Map {previous.Map ?? "?"} → {current.Map ?? "?"}.";
        if (previous is not null && !string.Equals(previous.Version, current.Version, StringComparison.OrdinalIgnoreCase))
            summary += $" Game version {previous.Version ?? "?"} → {current.Version ?? "?"}.";
        return new(added, updated, removed, checksums, bytes, deltas, summary);
    }

    public static ManifestComparison CompareServers(ServerSnapshot left, ServerSnapshot right) =>
        Compare(left, right);

    private static string Sanitize(string profileId)
    {
        var chars = profileId.Trim().Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray();
        var text = new string(chars);
        return string.IsNullOrWhiteSpace(text) ? "profile" : text[..Math.Min(text.Length, 64)];
    }
}
