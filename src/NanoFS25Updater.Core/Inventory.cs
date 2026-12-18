using System.Buffers;
using System.Globalization;
using System.IO.Compression;
using System.IO.Hashing;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace NanoFS25Updater.Core;

public sealed class ModInventory
{
    public const long MaxModBytes = 12L << 30;
    public const long MaxExpandedBytes = 40L << 30;
    public const int MaxEntries = 50_000;
    public async Task<IReadOnlyList<LocalMod>> ScanAsync(string directory, string cache, CancellationToken token, bool force = false,
        IProgress<(int Done, int Total, string Name)>? progress = null)
    {
        FileSafety.RejectLinks(directory);
        var old = force ? [] : await JsonFile.ReadAsync<List<LocalMod>>(cache, token) ?? [];
        var entries = old.GroupBy(m => m.FileName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var zips = Directory.EnumerateFiles(directory)
            .Where(path => Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            .Select(path => new FileInfo(path))
            .ToArray();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var info in zips)
        {
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new UpdaterException("A mod ZIP is a symbolic link or reparse point. Move it outside the active mods directory.");
            if (!names.Add(info.Name)) throw new UpdaterException("Two local mod ZIP names differ only by capitalization.");
        }

        var result = new LocalMod[zips.Length];
        int done = 0;
        int degree = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);
        await Parallel.ForEachAsync(Enumerable.Range(0, zips.Length),
            new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = degree },
            async (index, cancellation) =>
            {
                var info = zips[index];
                LocalMod mod;
                if (entries.TryGetValue(info.Name, out var cached) && cached.ModifiedTicks == info.LastWriteTimeUtc.Ticks
                    && cached.CreatedTicks == info.CreationTimeUtc.Ticks && cached.Size == info.Length
                    && (cached.GiantsHash is not null || cached.Fault is not null))
                    mod = cached;
                else
                    mod = await InspectAsync(info.FullName, info.Name, cancellation);
                result[index] = mod;
                var finished = Interlocked.Increment(ref done);
                progress?.Report((finished, zips.Length, info.Name));
            });
        await JsonFile.WriteAsync(cache, result, token);
        return result;
    }

    public async Task<LocalMod> InspectAsync(string path, string name, CancellationToken token)
    {
        FileSafety.RejectLinks(path);
        var info = new FileInfo(path);
        LocalMod Invalid(ModStatus fault) => new(name, null, null, info.Length, info.LastWriteTimeUtc.Ticks,
            info.CreationTimeUtc.Ticks, null, null, fault);

        if (!FileSafety.IsModFile(name) || info.Length is < 22 or > MaxModBytes) return Invalid(ModStatus.InvalidArchive);
        try
        {
            await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            ZipBounds.Validate(input, MaxEntries);
            var sums = await HashAsync(input, Path.GetFileNameWithoutExtension(name), token);
            input.Position = 0;
            using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
            if (archive.Entries.Count is 0 or > MaxEntries) return Invalid(ModStatus.InvalidArchive);
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long expanded = 0;
            ZipArchiveEntry? descriptor = null;
            foreach (var entry in archive.Entries)
            {
                token.ThrowIfCancellationRequested();
                if (!SafeEntry(entry) || !paths.Add(entry.FullName.Replace('\\', '/').TrimEnd('/')))
                    return Invalid(ModStatus.InvalidArchive);
                if (entry.Length > MaxExpandedBytes - expanded || entry.Length > ExpansionLimit(entry.CompressedLength))
                    return Invalid(ModStatus.InvalidArchive);
                expanded += entry.Length;
                if (entry.FullName.Equals("modDesc.xml", StringComparison.OrdinalIgnoreCase)) descriptor = entry;
            }
            if (descriptor is null || descriptor.Length > 4 * 1024 * 1024) return Invalid(ModStatus.InvalidArchive);

            foreach (var entry in archive.Entries)
            {
                if (entry.Length == 0 && entry.FullName.EndsWith('/')) continue;
                await using var payload = entry.Open();
                if (!await ValidatePayloadAsync(payload, entry.Length, entry.Crc32, token)) return Invalid(ModStatus.Corrupted);
            }

            using var xml = FileSafety.Xml(descriptor.Open());
            var root = XDocument.Load(xml).Root;
            if (root?.Name.LocalName != "modDesc" || root.Element("version")?.Value.Trim() is not { Length: > 0 } version)
                return Invalid(ModStatus.InvalidArchive);
            var title = root.Element("title");
            var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            var label = title?.Element(language)?.Value ?? title?.Element("en")?.Value
                ?? title?.Elements().FirstOrDefault()?.Value ?? title?.Value;
            bool multiplayer = !bool.TryParse(root.Element("multiplayer")?.Attribute("supported")?.Value, out var mp) || mp;
            info.Refresh();
            return new(name, label?.Trim(), version, info.Length, info.LastWriteTimeUtc.Ticks, info.CreationTimeUtc.Ticks, sums.Sha, sums.Md5, null, multiplayer, sums.Giants);
        }
        catch (InvalidDataException) { return Invalid(ModStatus.Corrupted); }
        catch (XmlException) { return Invalid(ModStatus.InvalidArchive); }
        catch (NotSupportedException) { return Invalid(ModStatus.InvalidArchive); }
    }

    public static bool SafeEntry(ZipArchiveEntry entry)
    {
        int unixType = (entry.ExternalAttributes >> 16) & 0xf000;
        if (unixType is not (0 or 0x4000 or 0x8000) ||
            (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0) return false;
        var path = entry.FullName.Replace('\\', '/').TrimEnd('/');
        return path.Length is > 0 and <= 1024 && !path.StartsWith('/') && !path.Contains(':')
            && !path.Any(char.IsControl) && path.Split('/').All(s => s is not ("" or "." or "..") && !s.EndsWith('.') && !s.EndsWith(' '));
    }

    public static long ExpansionLimit(long compressed) => compressed > (long.MaxValue - (4 << 20)) / 1200
        ? long.MaxValue : compressed * 1200 + (4 << 20);

    public static async Task<bool> ValidatePayloadAsync(Stream input, long size, uint checksum, CancellationToken token, Stream? output = null)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(128 * 1024);
        var crc = new Crc32();
        try
        {
            long total = 0;
            int read;
            while ((read = await input.ReadAsync(buffer.AsMemory(), token)) != 0)
            {
                total += read;
                if (total > size) return false;
                crc.Append(buffer.AsSpan(0, read));
                if (output is not null) await output.WriteAsync(buffer.AsMemory(0, read), token);
            }
            return total == size && crc.GetCurrentHashAsUInt32() == checksum;
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    private static async Task<(string Sha, string Md5, string Giants)> HashAsync(Stream input, string stem, CancellationToken token)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        var buffer = ArrayPool<byte>.Shared.Rent(128 * 1024);
        try
        {
            int read;
            while ((read = await input.ReadAsync(buffer.AsMemory(), token)) > 0)
            {
                sha.AppendData(buffer, 0, read);
                md5.AppendData(buffer, 0, read);
            }
            // GIANTS = MD5(archive bytes ‖ UTF-8 filename stem). Reuse one MD5 digest stream.
            var plainMd5 = Convert.ToHexString(md5.GetCurrentHash());
            md5.AppendData(Encoding.UTF8.GetBytes(stem));
            return (Convert.ToHexString(sha.GetHashAndReset()), plainMd5, Convert.ToHexString(md5.GetHashAndReset()));
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    public static async Task<string> Sha256Async(string file, CancellationToken token)
    {
        FileSafety.RejectLinks(file);
        await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, token));
    }
}

public static class JsonFile
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public static async Task<T?> ReadAsync<T>(string path, CancellationToken token = default)
    {
        FileSafety.RejectLinks(path);
        try
        {
            await using var file = File.OpenRead(path);
            if (file.Length > 64 * 1024 * 1024) throw new UpdaterException("A local JSON state file exceeded its size limit.");
            return await JsonSerializer.DeserializeAsync<T>(file, Options, token);
        }
        catch (FileNotFoundException) { return default; }
        catch (DirectoryNotFoundException) { return default; }
    }

    public static async Task WriteAsync<T>(string path, T value, CancellationToken token = default)
    {
        FileSafety.RejectLinks(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(file, value, Options, token);
                file.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }
}
