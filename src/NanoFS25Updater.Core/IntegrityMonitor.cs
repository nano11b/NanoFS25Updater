namespace NanoFS25Updater.Core;

public sealed record IntegrityFinding(
    string FileName,
    string Kind,
    string Detail,
    string RepairOption);

public sealed record IntegrityScanResult(
    DateTimeOffset ScannedAt,
    bool CompleteScan,
    int FilesExamined,
    int FilesRehashed,
    IReadOnlyList<IntegrityFinding> Findings)
{
    public bool Clean => Findings.Count == 0;
}

/// <summary>
/// Detects unexpected archive changes. Filesystem metadata is a performance hint, not proof.
/// </summary>
public static class IntegrityMonitor
{
    public static async Task<IntegrityScanResult> ScanAsync(
        string modsDirectory,
        string hashCachePath,
        IReadOnlyDictionary<string, ManagedMod>? managed,
        IReadOnlySet<string>? requiredFiles,
        bool completeScan,
        CancellationToken token = default)
    {
        FileSafety.RejectLinks(modsDirectory);
        var inventory = new ModInventory();
        var cached = completeScan ? [] : await JsonFile.ReadAsync<List<LocalMod>>(hashCachePath, token) ?? [];
        var cache = cached.GroupBy(m => m.FileName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var files = Directory.Exists(modsDirectory)
            ? Directory.EnumerateFiles(modsDirectory)
                .Where(path => Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
                .Select(path => new FileInfo(path))
                .ToArray()
            : [];

        var findings = new List<IntegrityFinding>();
        int rehashed = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var info in files)
        {
            token.ThrowIfCancellationRequested();
            seen.Add(info.Name);
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                findings.Add(new(info.Name, "unsafe-link", "The archive is a symbolic link or reparse point.",
                    "Move the file out of the mods folder."));
                continue;
            }

            bool metadataMatch = cache.TryGetValue(info.Name, out var previous)
                && previous.Size == info.Length
                && previous.ModifiedTicks == info.LastWriteTimeUtc.Ticks
                && previous.CreatedTicks == info.CreationTimeUtc.Ticks
                && previous.Sha256 is not null;

            LocalMod inspected;
            if (!completeScan && metadataMatch)
            {
                inspected = previous!;
            }
            else
            {
                inspected = await inventory.InspectAsync(info.FullName, info.Name, token);
                rehashed++;
            }

            if (inspected.Fault is { } fault)
            {
                findings.Add(new(info.Name, fault.ToString(), "The ZIP failed structure or CRC checks.",
                    "Redownload the server archive or restore a verified backup."));
                continue;
            }

            if (inspected.Sha256 is { } sha)
            {
                if (hashes.TryGetValue(sha, out var other) && !other.Equals(info.Name, StringComparison.OrdinalIgnoreCase))
                    findings.Add(new(info.Name, "duplicate", $"Same SHA-256 as {other}.",
                        "Keep the server-required copy and archive the extra file if you choose."));
                hashes[sha] = info.Name;
            }

            if (managed is not null && managed.TryGetValue(info.Name, out var record)
                && inspected.Sha256 is { } current
                && !current.Equals(record.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                findings.Add(new(info.Name, "unexpected-change",
                    "The archive bytes changed since the updater last installed or recorded this file.",
                    "Verify against the server, restore a backup, or redownload. Personal edits are not replaced automatically."));
            }
        }

        if (requiredFiles is not null)
        {
            foreach (var required in requiredFiles)
            {
                if (!seen.Contains(required))
                    findings.Add(new(required, "missing", "A required managed archive is not in the mods folder.",
                        "Synchronize the selected server profile."));
            }
        }

        if (managed is not null)
        {
            foreach (var name in managed.Keys)
            {
                if (!seen.Contains(name) && (requiredFiles is null || requiredFiles.Contains(name)))
                    findings.Add(new(name, "missing-managed", "A previously managed archive is missing.",
                        "Synchronize or restore from backups."));
            }
        }

        return new(DateTimeOffset.UtcNow, completeScan, files.Length, rehashed, findings);
    }
}
