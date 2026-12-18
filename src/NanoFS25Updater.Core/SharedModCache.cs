using System.Text.Json;

namespace NanoFS25Updater.Core;

/// <summary>
/// SHA-256 content-addressed shared archive cache under app data.
/// Prefer safe copies over hard links. Validate before every reuse.
/// </summary>
public sealed class SharedModCache
{
    private readonly string _root;
    private readonly string _indexPath;

    public SharedModCache(string rootDirectory)
    {
        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDirectory));
        _indexPath = Path.Combine(_root, "index.json");
        Directory.CreateDirectory(_root);
    }

    public static SharedModCache UnderAppData(string appDataDirectory) =>
        new(Path.Combine(appDataDirectory, "library", "objects"));

    public string Root => _root;

    public string ObjectPath(string sha256)
    {
        var hex = NormalizeSha(sha256);
        return Path.Combine(_root, hex[..2], hex + ".zip");
    }

    public string MetaPath(string sha256)
    {
        var hex = NormalizeSha(sha256);
        return Path.Combine(_root, hex[..2], hex + ".json");
    }

    public async Task PutAsync(
        string sourceFile,
        string sha256,
        string? preferredFileName = null,
        string? serverHash = null,
        string? algorithm = null,
        CancellationToken token = default)
    {
        FileSafety.RejectLinks(sourceFile);
        var hex = NormalizeSha(sha256);
        var actual = await ModInventory.Sha256Async(sourceFile, token);
        if (!actual.Equals(hex, StringComparison.OrdinalIgnoreCase))
            throw new UpdaterException("Shared cache refused an archive whose SHA-256 did not match.");

        var destination = ObjectPath(hex);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        if (File.Exists(destination))
        {
            var existing = await ModInventory.Sha256Async(destination, token);
            if (!existing.Equals(hex, StringComparison.OrdinalIgnoreCase))
            {
                FileSafety.RejectLinks(destination);
                File.Delete(destination);
            }
            else
            {
                await TouchMetaAsync(hex, preferredFileName, serverHash, algorithm, incrementRef: true, token);
                return;
            }
        }

        var info = new FileInfo(sourceFile);
        FileSafety.RequireSpace(_root, info.Length);
        var stage = destination + ".part";
        FileSafety.RejectLinks(stage);
        File.Delete(stage);
        await using (var input = new FileStream(sourceFile, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, true))
        await using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, true))
            await input.CopyToAsync(output, token);
        if (await ModInventory.Sha256Async(stage, token) != hex)
        {
            File.Delete(stage);
            throw new UpdaterException("Shared cache staging failed SHA-256 verification.");
        }
        File.Move(stage, destination, overwrite: true);
        await TouchMetaAsync(hex, preferredFileName, serverHash, algorithm, incrementRef: false, token);
    }

    /// <summary>
    /// Resolves a cached object by content SHA-256 or by remote server hash + algorithm.
    /// Returns null when missing or when the on-disk object fails verification.
    /// </summary>
    public async Task<SharedCacheObject?> TryResolveAsync(
        string? sha256,
        string? serverHash,
        string? algorithm,
        CancellationToken token = default)
    {
        if (!string.IsNullOrWhiteSpace(sha256))
        {
            var bySha = await TryReadAsync(sha256, token);
            if (bySha is not null) return bySha;
        }

        if (IsSha256Algorithm(algorithm) && !string.IsNullOrWhiteSpace(serverHash))
        {
            var byRemote = await TryReadAsync(serverHash, token);
            if (byRemote is not null) return byRemote;
        }

        if (string.IsNullOrWhiteSpace(serverHash) || string.IsNullOrWhiteSpace(algorithm))
            return null;

        var index = await ReadIndexAsync(token);
        var key = IndexKey(algorithm, serverHash);
        if (!index.TryGetValue(key, out var mapped)) return null;
        return await TryReadAsync(mapped, token);
    }

    public async Task CopyToAsync(string sha256, string destination, CancellationToken token = default)
    {
        var obj = await TryReadAsync(sha256, token)
            ?? throw new UpdaterException("The shared cache object is missing or failed verification.");
        FileSafety.RejectLinks(destination);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        FileSafety.RequireSpace(Path.GetDirectoryName(destination)!, obj.Size);
        var stage = destination + ".shared-copy";
        File.Delete(stage);
        await using (var input = new FileStream(ObjectPath(obj.Sha256), FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, true))
        await using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, true))
            await input.CopyToAsync(output, token);
        if (await ModInventory.Sha256Async(stage, token) != obj.Sha256)
        {
            File.Delete(stage);
            throw new UpdaterException("Shared cache copy failed SHA-256 verification.");
        }
        File.Move(stage, destination, overwrite: true);
    }

    public SharedCacheStats Stats()
    {
        long bytes = 0;
        int count = 0;
        foreach (var file in EnumerateObjectFiles())
        {
            try
            {
                bytes += new FileInfo(file).Length;
                count++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return new(count, bytes);
    }

    public async Task<IReadOnlyList<SharedCacheObject>> ListAsync(CancellationToken token = default)
    {
        var list = new List<SharedCacheObject>();
        foreach (var file in EnumerateObjectFiles())
        {
            token.ThrowIfCancellationRequested();
            var name = Path.GetFileNameWithoutExtension(file);
            if (name.Length != 64) continue;
            var obj = await TryReadAsync(name, token);
            if (obj is not null) list.Add(obj);
        }
        return list.OrderByDescending(o => o.StoredAt).ToList();
    }

    private async Task<SharedCacheObject?> TryReadAsync(string sha256, CancellationToken token)
    {
        string hex;
        try { hex = NormalizeSha(sha256); }
        catch (UpdaterException) { return null; }
        var path = ObjectPath(hex);
        if (!File.Exists(path)) return null;
        try
        {
            FileSafety.RejectLinks(path);
            var actual = await ModInventory.Sha256Async(path, token);
            if (!actual.Equals(hex, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(path);
                return null;
            }
            var meta = await JsonFile.ReadAsync<SharedCacheObject>(MetaPath(hex), token);
            var info = new FileInfo(path);
            return (meta ?? new SharedCacheObject(hex, info.Length, null, null, null, 1, DateTimeOffset.UtcNow))
                with { Sha256 = hex, Size = info.Length };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or UpdaterException)
        {
            return null;
        }
    }

    private async Task TouchMetaAsync(
        string hex,
        string? preferredFileName,
        string? serverHash,
        string? algorithm,
        bool incrementRef,
        CancellationToken token)
    {
        var path = ObjectPath(hex);
        var info = new FileInfo(path);
        var previous = await JsonFile.ReadAsync<SharedCacheObject>(MetaPath(hex), token);
        int refs = previous is null ? 1 : previous.RefCount + (incrementRef ? 1 : 0);
        if (refs < 1) refs = 1;
        var meta = new SharedCacheObject(
            hex,
            info.Length,
            preferredFileName ?? previous?.PreferredFileName,
            serverHash ?? previous?.ServerHash,
            algorithm ?? previous?.Algorithm,
            refs,
            previous?.StoredAt ?? DateTimeOffset.UtcNow);
        await JsonFile.WriteAsync(MetaPath(hex), meta, token);

        if (!string.IsNullOrWhiteSpace(serverHash) && !string.IsNullOrWhiteSpace(algorithm))
        {
            var index = await ReadIndexAsync(token);
            index[IndexKey(algorithm, serverHash)] = hex;
            await WriteIndexAsync(index, token);
        }
    }

    private async Task<Dictionary<string, string>> ReadIndexAsync(CancellationToken token)
    {
        try
        {
            return await JsonFile.ReadAsync<Dictionary<string, string>>(_indexPath, token)
                ?? new(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UpdaterException)
        {
            return new(StringComparer.OrdinalIgnoreCase);
        }
    }

    private Task WriteIndexAsync(Dictionary<string, string> index, CancellationToken token) =>
        JsonFile.WriteAsync(_indexPath, index, token);

    private IEnumerable<string> EnumerateObjectFiles()
    {
        if (!Directory.Exists(_root)) yield break;
        foreach (var file in Directory.EnumerateFiles(_root, "*.zip", SearchOption.AllDirectories))
            yield return file;
    }

    public static string NormalizeSha(string sha256)
    {
        var hex = (sha256 ?? "").Trim();
        if (hex.Length != 64 || hex.Any(c => !Uri.IsHexDigit(c)))
            throw new UpdaterException("Shared cache requires a 64-character SHA-256 hex digest.");
        return hex.ToUpperInvariant();
    }

    public static bool IsSha256Algorithm(string? algorithm) =>
        algorithm is "SHA256" or "SHA-256";

    public static string IndexKey(string algorithm, string serverHash) =>
        algorithm.Trim().ToUpperInvariant() + "\n" + serverHash.Trim().ToUpperInvariant();
}

public sealed record SharedCacheObject(
    string Sha256,
    long Size,
    string? PreferredFileName,
    string? ServerHash,
    string? Algorithm,
    int RefCount,
    DateTimeOffset StoredAt);

public sealed record SharedCacheStats(int ObjectCount, long TotalBytes)
{
    public string SizeLabel => ByteFormatter.Format(TotalBytes);
}
