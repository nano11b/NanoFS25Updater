namespace NanoFS25Updater.Core;

/// <summary>
/// Durable-ish catalog row for the Mod Library (local archives + known remotes).
/// Does not mutate disk; shared CAS cache is a later Phase 3 slice.
/// </summary>
public sealed record ModLibraryEntry(
    string Key,
    string Name,
    string? Version,
    string? FileName,
    string Source,
    string Integrity,
    string Association,
    string SizeLabel,
    string? Sha256);

/// <summary>
/// Builds a searchable Mod Library index from local scans and remote manifests.
/// </summary>
public static class ModLibraryIndex
{
    public static IReadOnlyList<ModLibraryEntry> Build(
        IEnumerable<LocalMod>? local,
        IEnumerable<RemoteMod>? remotes,
        string? serverLabel = null)
    {
        var association = string.IsNullOrWhiteSpace(serverLabel) ? "Active server" : serverLabel.Trim();
        var byFile = new Dictionary<string, ModLibraryEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var remote in remotes ?? [])
        {
            var file = remote.FileName ?? remote.Id;
            if (string.IsNullOrWhiteSpace(file)) continue;
            byFile[file] = new(
                remote.Id,
                remote.Title ?? file,
                remote.Version,
                remote.FileName,
                remote.IsDlc ? "Server DLC" : "Server",
                remote.IsDlc ? "Platform DLC" : "Remote listing",
                association,
                ByteFormatter.Format(remote.Size),
                remote.ServerHash);
        }

        foreach (var mod in local ?? [])
        {
            if (string.IsNullOrWhiteSpace(mod.FileName)) continue;
            if (byFile.TryGetValue(mod.FileName, out var existing))
            {
                byFile[mod.FileName] = existing with
                {
                    Name = mod.Title ?? existing.Name,
                    Version = mod.Version ?? existing.Version,
                    Source = existing.Source.StartsWith("Server", StringComparison.Ordinal) ? "Both" : existing.Source,
                    Integrity = IntegrityLabel(mod),
                    SizeLabel = ByteFormatter.Format(mod.Size),
                    Sha256 = mod.Sha256 ?? existing.Sha256
                };
            }
            else
            {
                byFile[mod.FileName] = new(
                    mod.FileName,
                    mod.Title ?? mod.FileName,
                    mod.Version,
                    mod.FileName,
                    "Local",
                    IntegrityLabel(mod),
                    "Personal / not on active list",
                    ByteFormatter.Format(mod.Size),
                    mod.Sha256);
            }
        }

        return byFile.Values
            .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.FileName ?? e.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static IReadOnlyList<ModLibraryEntry> Filter(
        IEnumerable<ModLibraryEntry> entries,
        string? search,
        string? filter)
    {
        IEnumerable<ModLibraryEntry> query = entries;
        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Where(e =>
                e.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                || (e.FileName?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
                || e.Key.Contains(search, StringComparison.OrdinalIgnoreCase)
                || (e.Version?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        query = filter switch
        {
            "Local only" => query.Where(e => e.Source == "Local"),
            "Server only" => query.Where(e => e.Source is "Server" or "Server DLC"),
            "Both" => query.Where(e => e.Source == "Both"),
            "Needs attention" => query.Where(e =>
                e.Integrity is "Corrupted" or "Invalid archive" or "Faulted"),
            "Verified" => query.Where(e => e.Integrity == "Verified"),
            _ => query
        };
        return query.ToList();
    }

    private static string IntegrityLabel(LocalMod mod) => mod.Fault switch
    {
        ModStatus.Corrupted => "Corrupted",
        ModStatus.InvalidArchive => "Invalid archive",
        not null => "Faulted",
        null when mod.Sha256 is { Length: > 0 } || mod.GiantsHash is { Length: > 0 } => "Verified",
        _ => "Unknown"
    };
}
