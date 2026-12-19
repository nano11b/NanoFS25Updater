namespace NanoFS25Updater.Core;

public sealed record SyncPlanItem(
    string FileName,
    string Action,
    string Reason,
    long? Size,
    bool RequiresBackup);

public sealed record IntelligentSyncPlan(
    string Fingerprint,
    DateTimeOffset CreatedAt,
    IReadOnlyList<SyncPlanItem> Items,
    long KnownDownloadBytes,
    long EstimatedStagingBytes,
    long? FreeBytes,
    IReadOnlyList<string> Warnings,
    bool GameRunning,
    bool CanInstall)
{
    public int DownloadCount => Items.Count(i => i.Action == "download");
    public int ReuseCount => Items.Count(i => i.Action is "reuse-cache" or "reuse-local");
    public int ReplaceCount => Items.Count(i => i.Action == "replace");
    public int BackupCount => Items.Count(i => i.RequiresBackup);
    public int UntouchedCount => Items.Count(i => i.Action == "leave");
}

/// <summary>
/// Builds a human-readable synchronization plan from an existing comparison.
/// Prefers verified local or shared-cache archives over new downloads.
/// </summary>
public static class SyncPlanner
{
    public static IntelligentSyncPlan Build(
        SyncPlan plan,
        IReadOnlySet<string>? sharedCacheServerHashes,
        IReadOnlySet<string>? verifiedCacheFiles,
        long? freeBytes,
        bool gameRunning,
        bool offline)
    {
        var items = new List<SyncPlanItem>();
        var warnings = new List<string>();
        long download = 0;
        long staging = 0;

        foreach (var row in plan.Mods)
        {
            if (row.Remote is { IsDlc: true } || row.Status == ModStatus.PlatformDlc)
            {
                items.Add(new(row.FileName, "leave", "Platform DLC must be installed through Steam, Xbox, or the Microsoft Store.", row.Size, false));
                warnings.Add($"{row.Name}: install platform DLC outside this updater.");
                continue;
            }
            if (row.Remote is null)
            {
                items.Add(new(row.FileName, "leave",
                    row.Status == ModStatus.Personal
                        ? "Personal archive is left untouched."
                        : "Archive is no longer required and is left in place unless you archive it.",
                    row.Size, false));
                continue;
            }
            if (row.Status == ModStatus.UpToDate)
            {
                items.Add(new(row.FileName, "leave", "Local archive already matches the server.", row.Size, false));
                continue;
            }
            if (!row.NeedsDownload)
            {
                items.Add(new(row.FileName, "leave", row.Detail, row.Size, false));
                continue;
            }

            bool cacheHit = verifiedCacheFiles is not null
                && verifiedCacheFiles.Contains(row.FileName);
            bool sharedHit = row.Remote.ServerHash is { } hash
                && sharedCacheServerHashes is not null
                && sharedCacheServerHashes.Contains(hash);

            if (cacheHit || sharedHit)
            {
                bool replace = row.Local is not null;
                items.Add(new(row.FileName, replace ? "replace" : "reuse-cache",
                    sharedHit ? "Reuse a verified shared-cache archive." : "Reuse a verified profile download-cache archive.",
                    row.Size, replace));
                if (row.Size is { } size) staging += size;
                continue;
            }

            items.Add(new(row.FileName, row.Local is null ? "download" : "replace",
                row.Local is null ? "Download the missing server archive." : "Download and replace the local archive after backup.",
                row.Size, row.Local is not null));
            if (row.Size is { } pending)
            {
                download += pending;
                staging += pending;
            }
            else
                warnings.Add($"{row.FileName}: download size is unknown.");
        }

        if (offline) warnings.Add("The server is offline. Installation requires a live manifest.");
        if (gameRunning) warnings.Add("Close Farming Simulator 25 before installing archives.");
        if (freeBytes is { } free && staging > 0 && free < staging + 64L * 1024 * 1024)
            warnings.Add("Estimated staging space may exceed free disk space.");
        if (plan.Mods.Any(m => m.Status is ModStatus.ChecksumMismatch or ModStatus.Corrupted or ModStatus.InvalidArchive))
            warnings.Add("One or more local archives failed integrity checks.");

        bool canInstall = !offline && !gameRunning && plan.Server.ManifestAvailable
            && (freeBytes is null || staging == 0 || freeBytes >= staging);

        return new(
            plan.Server.Fingerprint,
            DateTimeOffset.UtcNow,
            items,
            download,
            staging,
            freeBytes,
            warnings.Distinct().ToList(),
            gameRunning,
            canInstall);
    }

    public static bool IsStale(IntelligentSyncPlan plan, string currentFingerprint, TimeSpan maxAge, DateTimeOffset now) =>
        !plan.Fingerprint.Equals(currentFingerprint, StringComparison.OrdinalIgnoreCase)
        || now - plan.CreatedAt > maxAge;
}
