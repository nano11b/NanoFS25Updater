using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class StorageOverviewTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "nanofs25-storage-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
        catch (IOException) { }
    }

    [Fact]
    public void MeasureSumsPresentBuckets()
    {
        var mods = Directory.CreateDirectory(Path.Combine(_root, "mods")).FullName;
        var cache = Directory.CreateDirectory(Path.Combine(_root, "cache")).FullName;
        File.WriteAllBytes(Path.Combine(mods, "a.zip"), new byte[100]);
        File.WriteAllBytes(Path.Combine(cache, "b.zip"), new byte[50]);
        var overview = StorageOverview.Measure(mods, cache, null, null, mods);
        Assert.Equal(150, overview.TotalBytes);
        Assert.Contains(overview.Buckets, b => b.Name == "Active mods" && b.FileCount == 1);
        Assert.Contains(overview.Buckets, b => b.Name == "Profile download cache" && b.Bytes == 50);
    }

    [Fact]
    public void CleanupPreviewCountsOldSharedObjects()
    {
        var shared = Directory.CreateDirectory(Path.Combine(_root, "shared")).FullName;
        var oldFile = Path.Combine(shared, "old.zip");
        File.WriteAllBytes(oldFile, new byte[20]);
        File.SetLastWriteTimeUtc(oldFile, DateTime.UtcNow.AddDays(-40));
        var fresh = Path.Combine(shared, "new.zip");
        File.WriteAllBytes(fresh, new byte[10]);
        File.SetLastWriteTimeUtc(fresh, DateTime.UtcNow);
        var preview = StorageOverview.PreviewSharedCacheCleanup(shared, TimeSpan.FromDays(30));
        Assert.Equal(1, preview.FileCount);
        Assert.Equal(20, preview.Bytes);
        Assert.Contains("Would remove", preview.Summary);
    }
}
