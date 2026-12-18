using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class SharedModCacheTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "nanofs25-shared-cache-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
        catch (IOException) { }
    }

    [Fact]
    public async Task PutAndResolveBySha256CopiesVerifiedBytes()
    {
        var cache = new SharedModCache(Path.Combine(_root, "objects"));
        var source = Path.Combine(_root, "source.zip");
        Directory.CreateDirectory(_root);
        await File.WriteAllBytesAsync(source, [1, 2, 3, 4, 5, 6, 7, 8]);
        var sha = await ModInventory.Sha256Async(source, CancellationToken.None);
        await cache.PutAsync(source, sha, "demo.zip", "ABC", "MD5");

        var hit = await cache.TryResolveAsync(sha, null, null);
        Assert.NotNull(hit);
        Assert.Equal(sha, hit!.Sha256);

        var destination = Path.Combine(_root, "out.zip");
        await cache.CopyToAsync(sha, destination);
        Assert.Equal(await File.ReadAllBytesAsync(source), await File.ReadAllBytesAsync(destination));
        Assert.Equal(1, cache.Stats().ObjectCount);
    }

    [Fact]
    public async Task ResolveByServerHashUsesSecondaryIndex()
    {
        var cache = new SharedModCache(Path.Combine(_root, "objects"));
        Directory.CreateDirectory(_root);
        var source = Path.Combine(_root, "mod.zip");
        await File.WriteAllBytesAsync(source, Enumerable.Range(0, 64).Select(i => (byte)i).ToArray());
        var sha = await ModInventory.Sha256Async(source, CancellationToken.None);
        await cache.PutAsync(source, sha, "mod.zip", "deadbeef", "GIANTS-MD5");

        var hit = await cache.TryResolveAsync(null, "deadbeef", "GIANTS-MD5");
        Assert.NotNull(hit);
        Assert.Equal(sha, hit!.Sha256);
    }

    [Fact]
    public async Task CorruptObjectIsRejectedOnResolve()
    {
        var cache = new SharedModCache(Path.Combine(_root, "objects"));
        Directory.CreateDirectory(_root);
        var source = Path.Combine(_root, "good.zip");
        await File.WriteAllBytesAsync(source, [9, 9, 9, 9]);
        var sha = await ModInventory.Sha256Async(source, CancellationToken.None);
        await cache.PutAsync(source, sha, "good.zip");
        await File.WriteAllBytesAsync(cache.ObjectPath(sha), [0, 0, 0, 0]);

        Assert.Null(await cache.TryResolveAsync(sha, null, null));
        Assert.False(File.Exists(cache.ObjectPath(sha)));
    }

    [Fact]
    public void NormalizeShaRejectsShortDigests()
    {
        Assert.Throws<UpdaterException>(() => SharedModCache.NormalizeSha("abc"));
    }
}
