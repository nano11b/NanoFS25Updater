namespace NanoFS25Updater.Core;

public sealed record StorageBucket(string Name, string FolderPath, long Bytes, int FileCount, string Note)
{
    public string SizeLabel => ByteFormatter.Format(Bytes);
}

public sealed record StorageOverviewResult(
    IReadOnlyList<StorageBucket> Buckets,
    long TotalBytes,
    long? FreeBytes,
    string FreeLabel)
{
    public string TotalLabel => ByteFormatter.Format(TotalBytes);
}

/// <summary>
/// Measures on-disk usage for mods, caches, backups, and shared library objects.
/// Cleanup is preview-only from this type — callers decide what to delete.
/// </summary>
public static class StorageOverview
{
    public static StorageOverviewResult Measure(
        string? modsDirectory,
        string? profileCacheDirectory,
        string? backupsDirectory,
        string? sharedCacheDirectory,
        string? freeSpaceProbeDirectory = null)
    {
        var buckets = new List<StorageBucket>
        {
            MeasureBucket("Active mods", modsDirectory, "ZIPs in the active FS25 mods folder"),
            MeasureBucket("Profile download cache", profileCacheDirectory, "Per-profile verified downloads"),
            MeasureBucket("Shared library cache", sharedCacheDirectory, "SHA-256 content-addressed objects"),
            MeasureBucket("Backups", backupsDirectory, "Recoverable replaced archives")
        };
        long total = buckets.Sum(b => b.Bytes);
        var probe = freeSpaceProbeDirectory
            ?? modsDirectory
            ?? profileCacheDirectory
            ?? sharedCacheDirectory
            ?? backupsDirectory;
        long? free = string.IsNullOrWhiteSpace(probe) ? null : FileSafety.FreeSpace(probe);
        return new(buckets, total, free, free is null ? "Unknown" : ByteFormatter.Format(free));
    }

    public static StorageCleanupPreview PreviewSharedCacheCleanup(string? sharedCacheDirectory, TimeSpan olderThan)
    {
        if (string.IsNullOrWhiteSpace(sharedCacheDirectory) || !Directory.Exists(sharedCacheDirectory))
            return new(0, 0, "Shared cache folder is empty or missing.");

        var cutoff = DateTime.UtcNow - olderThan;
        long bytes = 0;
        int count = 0;
        foreach (var file in Directory.EnumerateFiles(sharedCacheDirectory, "*.zip", SearchOption.AllDirectories))
        {
            try
            {
                var info = new FileInfo(file);
                if (info.LastWriteTimeUtc <= cutoff)
                {
                    bytes += info.Length;
                    count++;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return new(count, bytes,
            count == 0
                ? $"No shared-cache objects older than {FormatAge(olderThan)}."
                : $"Would remove {count} object(s) older than {FormatAge(olderThan)} ({ByteFormatter.Format(bytes)}).");
    }

    private static StorageBucket MeasureBucket(string name, string? directory, string note)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            return new(name, directory ?? "—", 0, 0, note + " · not present");
        long bytes = 0;
        int files = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                try
                {
                    bytes += new FileInfo(file).Length;
                    files++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(name, directory, 0, 0, note + " · unreadable");
        }
        return new(name, directory, bytes, files, note);
    }

    private static string FormatAge(TimeSpan age) =>
        age.TotalDays >= 1 ? $"{(int)age.TotalDays} day(s)"
        : age.TotalHours >= 1 ? $"{(int)age.TotalHours} hour(s)"
        : $"{Math.Max(1, (int)age.TotalMinutes)} minute(s)";
}

public sealed record StorageCleanupPreview(int FileCount, long Bytes, string Summary)
{
    public string SizeLabel => ByteFormatter.Format(Bytes);
}
