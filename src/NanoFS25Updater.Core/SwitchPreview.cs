namespace NanoFS25Updater.Core;

/// <summary>
/// Builds human-readable switch/sync preview summaries without mutating disk state.
/// </summary>
public static class SwitchPreview
{
    public static string Summarize(string profileName, SyncPlan? plan, bool configurationReady, bool offline = false)
    {
        if (!configurationReady)
            return $"Switched to {profileName}. Select a writable FS25 mods folder before synchronizing.";
        if (offline)
            return $"Switched to {profileName}. The server could not be reached; review any cached status before syncing.";
        if (plan is null)
            return $"Switched to {profileName}. Check the server to build a synchronization preview.";
        if (!plan.Server.ManifestAvailable)
            return $"Switched to {profileName}. The server did not provide a complete active mod list.";

        int missing = plan.Mods.Count(m => m.Status == ModStatus.Missing);
        int outdated = plan.Mods.Count(m => m.Status is ModStatus.Outdated or ModStatus.VersionMismatch or ModStatus.ChecksumMismatch);
        int download = plan.Mods.Count(m => m.NeedsDownload);
        int dlc = plan.Mods.Count(m => m.Status == ModStatus.PlatformDlc);
        string size = plan.PendingBytes is { } bytes ? ByteFormatter.Format(bytes) : "unknown size";

        if (plan.Ready && download == 0 && dlc == 0)
            return $"Switched to {profileName}. Local mods match the server ({plan.Compatible} verified). Ready to join.";

        var parts = new List<string>
        {
            $"Switched to {profileName}.",
            $"{download} archive(s) need synchronization ({size})."
        };
        if (missing > 0) parts.Add($"{missing} missing.");
        if (outdated > 0) parts.Add($"{outdated} outdated or mismatched.");
        if (dlc > 0) parts.Add($"{dlc} platform DLC required.");
        parts.Add("Review Mod Manager or Synchronize when ready. gameSettings.xml is not changed automatically.");
        return string.Join(' ', parts);
    }
}
