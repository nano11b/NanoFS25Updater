using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace NanoFS25Updater.Core;

public sealed record BackupRecord(string Id, string FileName, string Hash, DateTimeOffset CreatedAt, string Reason, long? Size = null,
    string Integrity = "Unchecked")
{
    public string SizeLabel => ByteFormatter.Format(Size);
    public string CreatedAtLocal => CreatedAt.ToLocalTime().ToString("g");
}
public sealed record SyncPaths(string Mods, string Root)
{
    public static SyncPaths Create(string mods, string root, ServerProfile profile)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(mods));
        if (Path.GetDirectoryName(path) is null) throw new UpdaterException("Select a mods folder rather than a drive root.");
        var identifier = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            (OperatingSystem.IsWindows() ? path.ToUpperInvariant() : path) + "\n" + profile.Id + "\n" + profile.BaseUrl.GetLeftPart(UriPartial.Authority))))[..24];
        return new(path, Path.Combine(root, "profiles", identifier));
    }
    public string Backups => Path.Combine(Root, "backups");
    public string Cache => Path.Combine(Root, "downloads");
    public string Managed => Path.Combine(Root, "managed.json");
    public string Hashes => Path.Combine(Root, "hashes.json");
    public string Transaction => Path.Combine(Root, "pending.json");
    public string LastSync => Path.Combine(Root, "last-sync.json");
}

public sealed class Synchronizer(IServerProvider server, TransferClient transfers, ModInventory inventory,
    SyncPaths paths, Func<bool> isGameRunning, Action<string, string>? log = null,
    Func<IReadOnlyDictionary<string, PlatformMod>>? platform = null, SharedModCache? sharedCache = null)
{
    private sealed record CacheEntry(string Fingerprint, string Sha256);
    private sealed record Transaction(string Name, string Stage, string? Backup, string? OldHash, string NewHash, ManagedMod? Managed = null);
    public SyncPaths Paths => paths;
    public const long MaxPackBytes = 100L << 30;

    public async Task<SyncPlan> CheckAsync(CancellationToken token, bool force = false)
    {
        using var guard = Lock();
        return await BuildPlanAsync(await server.GetSnapshotAsync(token), token, force);
    }

    public async Task<SyncPlan> CompareSnapshotAsync(ServerSnapshot snapshot, CancellationToken token, bool force = false)
    {
        using var guard = Lock();
        return await BuildPlanAsync(snapshot, token, force);
    }

    private async Task<SyncPlan> BuildPlanAsync(ServerSnapshot snapshot, CancellationToken token, bool force = false)
    {
        var mods = await inventory.ScanAsync(paths.Mods, paths.Hashes, token, force);
        var managed = await ReadManagedAsync(token);
        return Comparison.Build(snapshot, mods, managed, platform?.Invoke());
    }

    public async Task<SyncResult> SyncAsync(
        DownloadOptions options,
        IProgress<TransferProgress>? progress,
        CancellationToken token,
        bool allowReplacement = true,
        PackFallbackMode packFallback = PackFallbackMode.Allow,
        Func<int, long?, CancellationToken, Task<bool>>? confirmPackFallback = null)
    {
        using var guard = Lock();
        RequireIdle();
        await RecoverAsync(token);
        var first = await server.GetSnapshotAsync(token);
        if (!first.ManifestAvailable) throw new UpdaterException("The server did not provide a complete active mod list.");
        var plan = await BuildPlanAsync(first, token);
        RemoveAbandonedStaging();
        var pending = plan.Mods.Where(m => m.NeedsDownload).ToArray();
        if (pending.Length == 0) return new(plan, 0, false);
        if (!allowReplacement && pending.Any(row => row.Local is not null))
            throw new UpdaterException("This synchronization requires replacing files. Run without --no-backup to back up and replace them.");
        var catalog = await server.GetDownloadsAsync(token);
        Directory.CreateDirectory(paths.Cache);
        var downloads = new System.Collections.Concurrent.ConcurrentDictionary<string, (string Path, LocalMod Mod)>(StringComparer.OrdinalIgnoreCase);
        var failures = new System.Collections.Concurrent.ConcurrentBag<(string File, string Reason)>();
        int done = 0;
        int concurrency = AdaptiveDownload.SuggestConcurrency(
            options.Concurrency,
            options.MinConcurrency,
            options.MaxConcurrency,
            recentBytesPerSecond: 0,
            consecutiveFailures: 0,
            options.AdaptiveConcurrency);
        if (options.LimitKiBPerSecond > 0) concurrency = Math.Min(concurrency, Math.Max(1, options.LimitKiBPerSecond));
        // Shared token bucket keeps the global KiB/s cap accurate across concurrent workers.
        var bandwidth = options.LimitKiBPerSecond > 0 ? new BandwidthGate(options.LimitKiBPerSecond) : null;
        var ranges = new RangeCapability();
        var downloadOptions = options with { LimitKiBPerSecond = 0 };
        foreach (var row in pending) progress?.Report(new(row.FileName, "Queued", Count: pending.Length));
        await Parallel.ForEachAsync(pending, new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = concurrency },
            async (row, cancellation) =>
        {
            var destination = FileSafety.Child(paths.Cache, row.FileName);
            if (row.Remote!.Algorithm is "GIANTS-MD5" or "MD5" or "SHA256" or "SHA-256" && File.Exists(destination))
            {
                try
                {
                    downloads[row.FileName] = (destination, await ValidateAsync(destination, row.Remote, cancellation));
                    progress?.Report(new(row.FileName, "Reused verified download", Finished: Interlocked.Increment(ref done), Count: pending.Length));
                    await RememberSharedAsync(destination, downloads[row.FileName].Mod, row.Remote, cancellation);
                    return;
                }
                catch (UpdaterException) { FileSafety.RejectLinks(destination); File.Delete(destination); }
            }
            if (sharedCache is not null
                && await TryReuseSharedAsync(row.Remote, destination, cancellation) is { } shared)
            {
                downloads[row.FileName] = shared;
                progress?.Report(new(row.FileName, "Reused shared cache", Finished: Interlocked.Increment(ref done), Count: pending.Length));
                log?.Invoke("download", $"Reused shared cache for {row.FileName}.");
                return;
            }
            if (!catalog.Individuals.TryGetValue(row.FileName, out var uri) || !server.Profile.SameOrigin(uri))
            {
                failures.Add((row.FileName, "No individual download URL is published for this archive."));
                progress?.Report(new(row.FileName, "Individual download unavailable"));
                return;
            }
            try
            {
                log?.Invoke("download", $"Downloading {row.FileName}.");
                var resumeKey = TransferKeys.ForArchive(uri, row.Remote!.ServerHash, row.Remote.Size);
                await transfers.DownloadAsync(uri, destination, resumeKey, ModInventory.MaxModBytes,
                    downloadOptions, progress, row.FileName, cancellation, bandwidth: bandwidth, ranges: ranges);
                var verified = await ValidateAsync(destination, row.Remote!, cancellation);
                downloads[row.FileName] = (destination, verified);
                progress?.Report(new(row.FileName, "Verified archive", Finished: Interlocked.Increment(ref done), Count: pending.Length));
                await RememberSharedAsync(destination, verified, row.Remote, cancellation);
            }
            catch (Exception ex) when (ex is IOException or UpdaterException)
            {
                failures.Add((row.FileName, ex.Message));
                progress?.Report(new(row.FileName, "Individual download failed"));
                log?.Invoke("warning", $"Individual download failed for {row.FileName}: {ex.Message}");
            }
        });
        if (ranges.Supported == false)
            log?.Invoke("download", "This origin does not support safe HTTP Range resume. Pause drains transfers; resume restarts incomplete archives.");

        var remaining = pending.Where(row => !downloads.ContainsKey(row.FileName)).ToArray();
        bool usedPack = false;
        if (remaining.Length > 0)
        {
            if (catalog.Pack is null || !server.Profile.SameOrigin(catalog.Pack))
                throw new UpdaterException(DescribeUnavailable(remaining, failures));
            long? remainingBytes = remaining.All(r => r.Remote?.Size is not null)
                ? remaining.Sum(r => r.Remote!.Size!.Value) : null;
            bool allowPack = packFallback switch
            {
                PackFallbackMode.Deny => false,
                PackFallbackMode.Allow => true,
                PackFallbackMode.Confirm => confirmPackFallback is null
                    || await confirmPackFallback(remaining.Length, remainingBytes, token),
                _ => true
            };
            if (!allowPack)
                throw new UpdaterException(DescribeUnavailable(remaining, failures)
                    + " The complete pack fallback was not used.");
            log?.Invoke("download", $"Falling back to the complete pack for {remaining.Length} archive(s).");
            await FromPackAsync(first, catalog.Pack, remaining, options, downloads, progress, token);
            usedPack = true;
        }

        // Check again before changing local state. Avoid installing files from a superseded snapshot.
        var beforeInstall = await server.GetSnapshotAsync(token);
        if (!beforeInstall.ManifestAvailable || beforeInstall.Fingerprint != first.Fingerprint)
            return new(await BuildPlanAsync(beforeInstall, token), 0, true);

        int installed = 0;
        foreach (var row in pending)
        {
            token.ThrowIfCancellationRequested();
            RequireIdle();
            var candidate = downloads[row.FileName];
            progress?.Report(new(row.FileName, "Installing", Finished: installed, Count: pending.Length));
            var receipt = new ManagedMod(candidate.Mod.Sha256!, row.Remote!.ServerHash, row.Remote.Version,
                Comparison.Compare(row.Remote, candidate.Mod) == ModStatus.UpToDate, DateTimeOffset.UtcNow);
            if (await InstallAsync(row.FileName, candidate.Path, candidate.Mod.Sha256!, row.Local?.Sha256, token,
                receipt, expectedToExist: row.Local is not null))
            {
                installed++;
                log?.Invoke("install", $"Installed {row.FileName}.");
            }

            File.Delete(candidate.Path);
            progress?.Report(new(row.FileName, "Installed", Finished: installed, Count: pending.Length));
        }

        var latest = await server.GetSnapshotAsync(token);
        var final = await BuildPlanAsync(latest, token);
        var changed = !latest.ManifestAvailable || latest.Fingerprint != first.Fingerprint;
        if (!changed) await JsonFile.WriteAsync(paths.LastSync, DateTimeOffset.UtcNow, token);
        var failedNames = failures.Select(f => f.File).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return new(final, installed, changed, failedNames.Length == 0 ? null : failedNames, usedPack);
    }

    private static string DescribeUnavailable(
        ModComparison[] remaining,
        System.Collections.Concurrent.ConcurrentBag<(string File, string Reason)> failures)
    {
        var reasons = failures
            .Where(f => remaining.Any(r => r.FileName.Equals(f.File, StringComparison.OrdinalIgnoreCase)))
            .GroupBy(f => f.File, StringComparer.OrdinalIgnoreCase)
            .Select(g => $"{g.Key}: {g.First().Reason}")
            .Take(8)
            .ToArray();
        var detail = reasons.Length == 0
            ? $"{remaining.Length} required archive(s) could not be downloaded individually."
            : string.Join(" ", reasons);
        return "Some required archives are unavailable through the configured public download methods. " + detail;
    }

    private async Task FromPackAsync(ServerSnapshot snapshot, Uri uri, ModComparison[] remaining, DownloadOptions options,
        System.Collections.Concurrent.ConcurrentDictionary<string, (string Path, LocalMod Mod)> downloads,
        IProgress<TransferProgress>? progress, CancellationToken token)
    {
        string pack = Path.Combine(paths.Cache, "server-pack.zip");
        string stamp = pack + ".json";
        CacheEntry? cached;
        try { cached = await JsonFile.ReadAsync<CacheEntry>(stamp, token); }
        catch (System.Text.Json.JsonException) { cached = null; }
        var independentlyVerifiable = remaining.All(m => m.Remote?.Algorithm is "GIANTS-MD5" or "MD5" or "SHA256" or "SHA-256");
        var reuse = options.CachePack && independentlyVerifiable && cached?.Fingerprint == snapshot.Fingerprint && File.Exists(pack)
            && cached.Sha256 == await ModInventory.Sha256Async(pack, token);
        try
        {
            if (!reuse)
            {
                progress?.Report(new("Complete mod pack", "Downloading full pack because individual files are unavailable"));
                log?.Invoke("download", "Downloading the complete pack fallback.");
                File.Delete(stamp);
                var packBandwidth = options.LimitKiBPerSecond > 0 ? new BandwidthGate(options.LimitKiBPerSecond) : null;
                await transfers.DownloadAsync(uri, pack, snapshot.Fingerprint, MaxPackBytes,
                    options with { LimitKiBPerSecond = 0 }, progress, "Complete mod pack", token, bandwidth: packBandwidth);
            }

            await using (var stream = new FileStream(pack, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, true))
            {
                ZipBounds.Validate(stream, ModInventory.MaxEntries);
                using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
                var entries = IndexPack(archive);
                foreach (var row in remaining)
                {
                    token.ThrowIfCancellationRequested();
                    if (!entries.TryGetValue(row.FileName, out var entry))
                        throw new UpdaterException($"The complete mod pack does not include {row.FileName}.");
                    progress?.Report(new(row.FileName, "Checking archive from complete pack"));
                    var target = FileSafety.Child(paths.Cache, row.FileName);
                    FileSafety.RejectLinks(target);
                    FileSafety.RequireSpace(paths.Cache, entry.Length);
                    await using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, true))
                    await using (var content = entry.Open())
                    {
                        if (!await ModInventory.ValidatePayloadAsync(content, entry.Length, entry.Crc32, token, output))
                            throw new UpdaterException("A file in the complete mod pack failed its ZIP integrity check.");
                    }
                    var verified = await ValidateAsync(target, row.Remote!, token);
                    downloads[row.FileName] = (target, verified);
                    await RememberSharedAsync(target, verified, row.Remote!, token);
                }
            }

            if (!reuse && options.CachePack && independentlyVerifiable)
                await JsonFile.WriteAsync(stamp, new CacheEntry(snapshot.Fingerprint, await ModInventory.Sha256Async(pack, token)), token);
        }
        catch (InvalidDataException)
        {
            File.Delete(stamp);
            throw new UpdaterException("The complete mod pack is not a valid ZIP archive.");
        }
        catch (UpdaterException)
        {
            File.Delete(stamp);
            throw;
        }
        finally
        {
            if (!options.CachePack || !independentlyVerifiable) File.Delete(pack);
        }
    }

    public static IReadOnlyDictionary<string, ZipArchiveEntry> IndexPack(ZipArchive archive)
    {
        if (archive.Entries.Count is 0 or > ModInventory.MaxEntries) throw new UpdaterException("The mod pack contains an invalid number of entries.");
        var found = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        var all = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long expanded = 0;
        foreach (var entry in archive.Entries)
        {
            if (!ModInventory.SafeEntry(entry) || !all.Add(entry.FullName.Replace('\\', '/').TrimEnd('/')))
                throw new UpdaterException("The mod pack contains an unsafe or duplicate entry.");
            if (entry.Length > MaxPackBytes - expanded || entry.Length > ModInventory.ExpansionLimit(entry.CompressedLength))
                throw new UpdaterException("The mod pack exceeds safe expansion limits.");
            expanded += entry.Length;
            if (!entry.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
            if (!FileSafety.IsModFile(entry.Name) || entry.Length is < 22 or > ModInventory.MaxModBytes || !found.TryAdd(entry.Name, entry))
                throw new UpdaterException("The mod pack contains an invalid or duplicate mod ZIP.");
        }
        return found;
    }

    private async Task<LocalMod> ValidateAsync(string file, RemoteMod mod, CancellationToken token)
    {
        var inspected = await inventory.InspectAsync(file, mod.FileName!, token);
        var outcome = Comparison.Compare(mod, inspected);
        if (outcome is not (ModStatus.UpToDate or ModStatus.UnableToVerify))
            throw new UpdaterException($"{mod.FileName} failed archive, version, or checksum verification.");
        return inspected;
    }

    private async Task<(string Path, LocalMod Mod)?> TryReuseSharedAsync(RemoteMod remote, string destination, CancellationToken token)
    {
        if (sharedCache is null || remote.FileName is null) return null;
        try
        {
            var hit = await sharedCache.TryResolveAsync(null, remote.ServerHash, remote.Algorithm, token);
            if (hit is null) return null;
            await sharedCache.CopyToAsync(hit.Sha256, destination, token);
            return (destination, await ValidateAsync(destination, remote, token));
        }
        catch (Exception ex) when (ex is IOException or UpdaterException)
        {
            log?.Invoke("warning", $"Shared cache reuse failed for {remote.FileName}: {ex.Message}");
            return null;
        }
    }

    private async Task RememberSharedAsync(string file, LocalMod mod, RemoteMod remote, CancellationToken token)
    {
        if (sharedCache is null || mod.Sha256 is null) return;
        try
        {
            await sharedCache.PutAsync(file, mod.Sha256, remote.FileName ?? mod.FileName, remote.ServerHash, remote.Algorithm, token);
        }
        catch (Exception ex) when (ex is IOException or UpdaterException)
        {
            log?.Invoke("warning", $"Shared cache store failed for {mod.FileName}: {ex.Message}");
        }
    }

    public async Task<IReadOnlyList<BackupRecord>> BackupsAsync(CancellationToken token)
    {
        FileSafety.RejectLinks(paths.Backups);
        if (!Directory.Exists(paths.Backups)) return [];
        var result = new List<BackupRecord>();
        foreach (var file in Directory.EnumerateFiles(paths.Backups, "*.json"))
        {
            var record = await JsonFile.ReadAsync<BackupRecord>(file, token);
            if (record is not null && FileSafety.IsModFile(record.FileName) && Guid.TryParseExact(record.Id, "N", out _))
                result.Add(record);
        }
        return result.OrderByDescending(m => m.CreatedAt).ToArray();
    }

    public async Task ArchiveAsync(string name, CancellationToken token)
    {
        using var guard = Lock();
        RequireIdle();
        await RecoverAsync(token);
        if (!FileSafety.IsModFile(name)) throw new UpdaterException("Select a valid ZIP to archive.");
        var from = FileSafety.Child(paths.Mods, name);
        var hash = await ModInventory.Sha256Async(from, token);
        await BackupAsync(name, from, hash, "Archived", token);
        RequireIdle();
        if (await ModInventory.Sha256Async(from, token) != hash)
            throw new UpdaterException("The archive changed while it was being backed up.");
        File.Delete(from);
        log?.Invoke("archive", $"Archived {name}.");
    }

    public async Task RestoreAsync(BackupRecord record, CancellationToken token)
    {
        using var guard = Lock();
        RequireIdle();
        await RecoverAsync(token);
        if (!Guid.TryParseExact(record.Id, "N", out _) || !FileSafety.IsModFile(record.FileName))
            throw new UpdaterException("The selected backup is invalid.");
        await InstallAsync(record.FileName, Path.Combine(paths.Backups, record.Id + ".zip"), record.Hash, null, token);
        log?.Invoke("restore", $"Restored {record.FileName}.");
    }

    /// <summary>
    /// Optionally remove backups older than the retention window. Retention days of 0 or less keeps everything.
    /// Never deletes the newest backup for a given file name.
    /// </summary>
    public async Task<int> PruneBackupsAsync(int retentionDays, CancellationToken token)
    {
        if (retentionDays <= 0) return 0;
        using var guard = Lock();
        var records = await BackupsAsync(token);
        var cutoff = DateTimeOffset.UtcNow.AddDays(-retentionDays);
        var newestByFile = records
            .GroupBy(r => r.FileName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.CreatedAt).First().Id, StringComparer.OrdinalIgnoreCase);
        int removed = 0;
        foreach (var record in records)
        {
            token.ThrowIfCancellationRequested();
            if (record.CreatedAt >= cutoff) continue;
            if (newestByFile.TryGetValue(record.FileName, out var keep) && keep == record.Id) continue;
            var zip = Path.Combine(paths.Backups, record.Id + ".zip");
            var meta = Path.Combine(paths.Backups, record.Id + ".json");
            FileSafety.RejectLinks(zip);
            FileSafety.RejectLinks(meta);
            File.Delete(zip);
            File.Delete(meta);
            removed++;
            log?.Invoke("archive", $"Pruned backup {record.FileName} ({record.Id}).");
        }
        return removed;
    }

    public async Task<string> VerifyBackupAsync(BackupRecord record, CancellationToken token)
    {
        if (!Guid.TryParseExact(record.Id, "N", out _) || !FileSafety.IsModFile(record.FileName))
            return "Invalid";
        var zip = Path.Combine(paths.Backups, record.Id + ".zip");
        FileSafety.RejectLinks(zip);
        if (!File.Exists(zip)) return "Missing";
        try
        {
            return await ModInventory.Sha256Async(zip, token) == record.Hash ? "Verified" : "Checksum mismatch";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException)
        {
            return "Unreadable";
        }
    }

    private async Task<bool> InstallAsync(string name, string source, string sha, string? expectedInstalled, CancellationToken token,
        ManagedMod? managed = null, bool? expectedToExist = null)
    {
        var destination = FileSafety.Child(paths.Mods, name);
        FileSafety.RejectLinks(destination);
        var oldHash = File.Exists(destination) ? await ModInventory.Sha256Async(destination, token) : null;
        if ((expectedToExist.HasValue && expectedToExist.Value != (oldHash is not null)) ||
            (expectedInstalled is not null && oldHash != expectedInstalled))
            throw new UpdaterException("A local mod changed during synchronization. Check for updates again.");
        if (oldHash == sha)
        {
            await RememberAsync(name, managed, token);
            return false;
        }
        var stageName = ".nano-" + Guid.NewGuid().ToString("N") + ".tmp";
        var stage = Path.Combine(paths.Mods, stageName);
        string? backup = null;
        try
        {
            await CopyAsync(source, stage, token);
            if (await ModInventory.Sha256Async(stage, token) != sha) throw new UpdaterException("A staged file failed SHA-256 verification.");
            if (oldHash is not null) backup = await BackupAsync(name, destination, oldHash, "Replaced", token);
            RequireIdle();
            if ((File.Exists(destination) ? await ModInventory.Sha256Async(destination, token) : null) != oldHash)
                throw new UpdaterException("A local mod changed just before replacement.");
            await JsonFile.WriteAsync(paths.Transaction, new Transaction(name, stageName, backup, oldHash, sha, managed), token);
            RequireIdle();
            File.Move(stage, destination, overwrite: oldHash is not null);
            if (await ModInventory.Sha256Async(destination, CancellationToken.None) != sha)
                throw new UpdaterException("An installed file failed SHA-256 verification.");
            await RememberAsync(name, managed, CancellationToken.None);
            File.Delete(paths.Transaction);
            return true;
        }
        catch
        {
            if (File.Exists(paths.Transaction)) await RecoverAsync(CancellationToken.None, rollBack: true);
            throw;
        }
        finally
        {
            if (!File.Exists(paths.Transaction)) File.Delete(stage);
        }
    }

    private async Task<string> BackupAsync(string name, string source, string hash, string reason, CancellationToken token)
    {
        FileSafety.RejectLinks(paths.Backups);
        Directory.CreateDirectory(paths.Backups);
        var id = Guid.NewGuid().ToString("N");
        var backup = Path.Combine(paths.Backups, id + ".zip");
        try
        {
            await CopyAsync(source, backup, token);
            if (await ModInventory.Sha256Async(backup, token) != hash) throw new UpdaterException("A backup failed SHA-256 verification.");
            await JsonFile.WriteAsync(Path.Combine(paths.Backups, id + ".json"),
                new BackupRecord(id, name, hash, DateTimeOffset.UtcNow, reason), token);
            return id;
        }
        catch
        {
            File.Delete(backup);
            throw;
        }
    }

    private static async Task CopyAsync(string from, string to, CancellationToken token)
    {
        FileSafety.RejectLinks(from);
        FileSafety.RejectLinks(to);
        await using var input = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, true);
        FileSafety.RequireSpace(Path.GetDirectoryName(to)!, input.Length);
        await using var output = new FileStream(to, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, true);
        await input.CopyToAsync(output, token);
        output.Flush(flushToDisk: true);
    }

    private async Task RecoverAsync(CancellationToken token, bool rollBack = false)
    {
        var transaction = await JsonFile.ReadAsync<Transaction>(paths.Transaction, token);
        if (transaction is null) return;
        RequireIdle();
        if (!FileSafety.IsModFile(transaction.Name) || transaction.Stage.Length != 42 || !transaction.Stage.StartsWith(".nano-")
            || !transaction.Stage.EndsWith(".tmp") || !Guid.TryParseExact(transaction.Stage[6..^4], "N", out _))
            throw new UpdaterException("The recovery journal contains an invalid path.");
        var destination = FileSafety.Child(paths.Mods, transaction.Name);
        var stage = Path.Combine(paths.Mods, transaction.Stage);
        FileSafety.RejectLinks(destination);
        FileSafety.RejectLinks(stage);
        var liveHash = File.Exists(destination) ? await ModInventory.Sha256Async(destination, token) : null;
        if (liveHash != transaction.OldHash && (liveHash != transaction.NewHash || rollBack))
        {
            if (liveHash is not null && liveHash != transaction.NewHash)
                throw new UpdaterException("Recovery found a locally edited mod. The backup was retained for manual restore.");
            if (transaction.Backup is { } backup && Guid.TryParseExact(backup, "N", out _))
            {
                var source = Path.Combine(paths.Backups, backup + ".zip");
                if (await ModInventory.Sha256Async(source, token) != transaction.OldHash)
                    throw new UpdaterException("The recovery backup failed verification.");
                File.Delete(stage);
                await CopyAsync(source, stage, token);
                File.Move(stage, destination, overwrite: true);
            }
            else if (liveHash == transaction.NewHash && transaction.OldHash is null)
                File.Delete(destination);
            else
                throw new UpdaterException("The backup required to recover a mod is unavailable.");
        }
        if (!rollBack && liveHash == transaction.NewHash)
            await RememberAsync(transaction.Name, transaction.Managed, token);
        File.Delete(stage);
        File.Delete(paths.Transaction);
        log?.Invoke("recovery", "Completed filesystem recovery.");
    }

    private async Task RememberAsync(string name, ManagedMod? mod, CancellationToken token)
    {
        if (mod is null) return;
        var managed = await ReadManagedAsync(token);
        managed[name] = mod;
        await JsonFile.WriteAsync(paths.Managed, managed, token);
    }

    private void RemoveAbandonedStaging()
    {
        foreach (var file in Directory.EnumerateFiles(paths.Mods, ".nano-*.tmp"))
        {
            var name = Path.GetFileName(file);
            if (name.Length != 42 || !Guid.TryParseExact(name[6..^4], "N", out _)
                || File.GetLastWriteTimeUtc(file) > DateTime.UtcNow.AddDays(-1)) continue;
            FileSafety.RejectLinks(file);
            File.Delete(file);
        }
    }

    public void WithModsLock(Action action)
    {
        using var guard = Lock();
        action();
    }

    private FileStream Lock()
    {
        if (!Directory.Exists(paths.Mods)) throw new UpdaterException("The active mods folder is unavailable.");
        FileSafety.RejectLinks(paths.Mods);
        FileSafety.RejectLinks(paths.Root);
        Directory.CreateDirectory(paths.Root);
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(OperatingSystem.IsWindows() ? paths.Mods.ToUpperInvariant() : paths.Mods)));
        var lockRoot = Path.GetDirectoryName(Path.GetDirectoryName(paths.Root)!)!;
        string file = Path.Combine(lockRoot, key + ".lock");
        FileSafety.RejectLinks(file);
        try { return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { throw new UpdaterException("Another updater operation is using this mods folder."); }
    }

    private void RequireIdle()
    {
        if (isGameRunning()) throw new UpdaterException("Close Farming Simulator 25 before changing mods.");
    }

    private async Task<Dictionary<string, ManagedMod>> ReadManagedAsync(CancellationToken token)
    {
        var records = await JsonFile.ReadAsync<Dictionary<string, ManagedMod>>(paths.Managed, token);
        return new Dictionary<string, ManagedMod>(records ?? [], StringComparer.OrdinalIgnoreCase);
    }
}
