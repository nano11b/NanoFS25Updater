namespace NanoFS25Updater.Core;

public sealed record CacheAnalytics(
    int ObjectCount,
    long ObjectBytes,
    int Hits,
    int Misses,
    long BandwidthSavedBytes)
{
    public double HitRate => Hits + Misses == 0 ? 0 : (double)Hits / (Hits + Misses);
    public string HitRateLabel => Hits + Misses == 0 ? "No reuse recorded yet" : $"{HitRate:P0} cache hits";
}

public sealed record DuplicateArchive(string Sha256, IReadOnlyList<string> Paths, long Size);

public sealed record CleanupTarget(string Path, long Bytes, string Reason);

public sealed record SafeCleanupPreview(
    IReadOnlyList<CleanupTarget> Targets,
    long Bytes,
    string Summary);

/// <summary>
/// Storage analytics and cleanup planning. Deletion happens only after the caller revalidates targets.
/// </summary>
public static class StorageAnalytics
{
    public static CacheAnalytics SummarizeCache(int objectCount, long objectBytes, int hits, int misses, long saved) =>
        new(objectCount, objectBytes, Math.Max(0, hits), Math.Max(0, misses), Math.Max(0, saved));

    public static IReadOnlyList<DuplicateArchive> FindDuplicates(IEnumerable<(string Path, string Sha256, long Size)> files)
    {
        return files
            .Where(f => !string.IsNullOrWhiteSpace(f.Sha256))
            .GroupBy(f => f.Sha256, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => new DuplicateArchive(g.Key, g.Select(x => x.Path).ToList(), g.First().Size))
            .ToList();
    }

    public static SafeCleanupPreview Preview(
        IEnumerable<string> candidateFiles,
        IReadOnlySet<string> protectedPaths,
        DateTimeOffset olderThan,
        Func<string, (bool Exists, long Bytes, DateTimeOffset LastWrite, bool Link)> inspect)
    {
        var targets = new List<CleanupTarget>();
        foreach (var path in candidateFiles)
        {
            if (protectedPaths.Contains(path)) continue;
            var info = inspect(path);
            if (!info.Exists || info.Link) continue;
            if (info.LastWrite > olderThan) continue;
            targets.Add(new(path, info.Bytes, "Unreferenced cache object older than the retention window."));
        }
        long bytes = targets.Sum(t => t.Bytes);
        return new(targets, bytes, targets.Count == 0
            ? "No unprotected cache objects match this cleanup preview."
            : $"Preview: {targets.Count} file(s), {ByteFormatter.Format(bytes)}. Nothing is deleted until you confirm and targets are revalidated.");
    }

    public static IReadOnlyList<CleanupTarget> Revalidate(
        IEnumerable<CleanupTarget> preview,
        IReadOnlySet<string> protectedPaths,
        Func<string, (bool Exists, long Bytes, bool Link)> inspect)
    {
        var ready = new List<CleanupTarget>();
        foreach (var target in preview)
        {
            if (protectedPaths.Contains(target.Path)) continue;
            var info = inspect(target.Path);
            if (!info.Exists || info.Link) continue;
            if (info.Bytes != target.Bytes) continue;
            ready.Add(target);
        }
        return ready;
    }
}

public sealed class CacheHitStore
{
    private readonly string _path;

    public CacheHitStore(string appDataDirectory)
    {
        var root = Path.Combine(Path.GetFullPath(appDataDirectory), "library");
        Directory.CreateDirectory(root);
        _path = Path.Combine(root, "cache-stats.json");
    }

    public async Task<CacheAnalytics> ReadAsync(CancellationToken token = default) =>
        await JsonFile.ReadAsync<CacheAnalytics>(_path, token) ?? new(0, 0, 0, 0, 0);

    public async Task RecordAsync(bool hit, long savedBytes, CancellationToken token = default)
    {
        var current = await ReadAsync(token);
        var next = hit
            ? current with { Hits = current.Hits + 1, BandwidthSavedBytes = current.BandwidthSavedBytes + Math.Max(0, savedBytes) }
            : current with { Misses = current.Misses + 1 };
        await JsonFile.WriteAsync(_path, next, token);
    }
}
