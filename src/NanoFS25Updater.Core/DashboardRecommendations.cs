namespace NanoFS25Updater.Core;

public sealed record DashboardRecommendation(
    string Id,
    string Title,
    string Detail,
    string Page,
    string Severity);

public static class DashboardRecommendations
{
    public static IReadOnlyList<DashboardRecommendation> Build(
        bool needsDownload,
        bool unexpectedArchiveChange,
        bool profileInvalid,
        bool lowDisk,
        bool gameVersionMismatch,
        bool missingDlc,
        bool pendingRecovery,
        bool serverChanged,
        bool healthCritical)
    {
        var items = new List<DashboardRecommendation>();
        if (pendingRecovery)
            items.Add(new("recover", "Recover an interrupted synchronization",
                "A pending installation journal was found. Recover it before changing mods.", "Health Center", "Critical"));
        if (healthCritical)
            items.Add(new("health", "Review application health",
                "Health Center reported a critical issue.", "Health Center", "Critical"));
        if (profileInvalid)
            items.Add(new("profile", "Repair an invalid server profile",
                "The selected profile is missing required connection details.", "Settings", "Requires Attention"));
        if (unexpectedArchiveChange)
            items.Add(new("integrity", "Verify an unexpectedly modified archive",
                "A managed ZIP changed since it was last recorded.", "Health Center", "Requires Attention"));
        if (serverChanged && needsDownload)
            items.Add(new("sync", "Synchronize recently updated server mods",
                "The server list changed and local archives need attention.", "Dashboard", "Warning"));
        else if (needsDownload)
            items.Add(new("sync", "Synchronize required server mods",
                "One or more required archives are missing or outdated.", "Mod Manager", "Warning"));
        if (lowDisk)
            items.Add(new("disk", "Free storage before downloading a large mod pack",
                "Free space is limited for staging and backups.", "Storage", "Warning"));
        if (gameVersionMismatch)
            items.Add(new("game-version", "Update Farming Simulator 25",
                "The installed game version differs from the version reported by the server.", "Settings", "Warning"));
        if (missingDlc)
            items.Add(new("dlc", "Review missing DLC",
                "The server lists platform DLC that must be installed through Steam, Xbox, or the Microsoft Store.",
                "Mod Manager", "Warning"));
        return items;
    }
}
