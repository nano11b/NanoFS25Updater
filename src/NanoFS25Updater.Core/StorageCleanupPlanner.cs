namespace NanoFS25Updater.Core;

public sealed record StorageCleanupCandidate(string Path, long Bytes, string Reason, bool Protected);

public sealed record StorageCleanupPlan(
    IReadOnlyList<StorageCleanupCandidate> Candidates,
    int RemovableCount,
    long RemovableBytes,
    string Summary);

/// <summary>
/// Reference-aware cleanup preview. Missing index records never authorize deletion.
/// </summary>
public static class StorageCleanupPlanner
{
    public static StorageCleanupPlan Preview(
        string? sharedCacheDirectory,
        TimeSpan olderThan,
        IReadOnlySet<string> referencedHashes,
        IReadOnlySet<string> activeJobFiles,
        bool pendingRecovery,
        bool indexReadable = true)
    {
        if (pendingRecovery)
            return new([], 0, 0, "Cleanup is blocked while an installation recovery journal is pending.");
        if (!indexReadable)
            return new([], 0, 0, "Cleanup is blocked because the shared-cache index could not be read. Missing index records do not authorize deletion.");
        if (string.IsNullOrWhiteSpace(sharedCacheDirectory) || !Directory.Exists(sharedCacheDirectory))
            return new([], 0, 0, "Shared cache folder is empty or missing.");

        var cutoff = DateTime.UtcNow - olderThan;
        var candidates = new List<StorageCleanupCandidate>();
        foreach (var file in Directory.EnumerateFiles(sharedCacheDirectory, "*.zip", SearchOption.AllDirectories))
        {
            try
            {
                FileSafety.RejectLinks(file);
                var info = new FileInfo(file);
                var hash = Path.GetFileNameWithoutExtension(info.Name);
                bool referenced = referencedHashes.Contains(hash);
                bool active = activeJobFiles.Contains(info.FullName);
                bool old = info.LastWriteTimeUtc <= cutoff;
                if (!old && !referenced) continue;
                if (referenced || active)
                    candidates.Add(new(info.FullName, info.Length, referenced ? "Referenced by a profile or collection" : "In use by an active job", true));
                else if (old)
                    candidates.Add(new(info.FullName, info.Length, $"Older than {FormatAge(olderThan)} and not referenced", false));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException) { }
        }

        var removable = candidates.Where(c => !c.Protected).ToArray();
        var summary = removable.Length == 0
            ? "No unreferenced shared-cache objects are eligible for cleanup."
            : $"Would remove {removable.Length} unreferenced object(s) ({ByteFormatter.Format(removable.Sum(c => c.Bytes))}). Protected objects stay.";
        return new(candidates, removable.Length, removable.Sum(c => c.Bytes), summary);
    }

    private static string FormatAge(TimeSpan age) =>
        age.TotalDays >= 1 ? $"{(int)age.TotalDays} day(s)"
        : age.TotalHours >= 1 ? $"{(int)age.TotalHours} hour(s)"
        : $"{Math.Max(1, (int)age.TotalMinutes)} minute(s)";
}
