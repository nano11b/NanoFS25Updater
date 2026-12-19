namespace NanoFS25Updater.Core;

public static class HealthStatuses
{
    public const string Healthy = "Healthy";
    public const string Warning = "Warning";
    public const string RequiresAttention = "Requires Attention";
    public const string Critical = "Critical";
    public const string Unknown = "Unknown";

    public static string Worst(IEnumerable<string> statuses)
    {
        int Rank(string status) => status switch
        {
            Critical => 4,
            RequiresAttention => 3,
            Warning => 2,
            Unknown => 1,
            _ => 0
        };
        return statuses.DefaultIfEmpty(Unknown).OrderByDescending(Rank).First();
    }
}

public sealed record HealthFinding(
    string Id,
    string Component,
    string Status,
    string Description,
    string ProbableCause,
    string RecommendedSolution,
    string? RepairAction);

public sealed record HealthSnapshot(
    bool SettingsReadable,
    bool SettingsMigrated,
    bool GameDetected,
    bool ModsDirectoryReady,
    bool ModsWritable,
    bool ProfileValid,
    bool ServerReachable,
    bool Offline,
    bool CacheReadable,
    bool BackupsReadable,
    bool PendingRecovery,
    long? FreeBytes,
    bool UpdateServerReachable,
    int RecentCriticalErrors,
    bool BackgroundHealthy,
    string? SettingsError,
    string? ModsError,
    bool SafeModeActive = false,
    string? IntegrationStatus = null,
    bool CommunityConfigured = false,
    bool DiscordCredentialPresent = false);

public sealed record HealthReport(
    string Overall,
    IReadOnlyList<HealthFinding> Findings)
{
    public int IssueCount => Findings.Count(f => f.Status is not HealthStatuses.Healthy);
}

public static class HealthCenter
{
    public static HealthReport Evaluate(HealthSnapshot snapshot)
    {
        var findings = new List<HealthFinding>
        {
            Settings(snapshot),
            Game(snapshot),
            Mods(snapshot),
            Permissions(snapshot),
            Profile(snapshot),
            Connectivity(snapshot),
            Cache(snapshot),
            Backups(snapshot),
            Recovery(snapshot),
            Disk(snapshot),
            Updates(snapshot),
            Errors(snapshot),
            Background(snapshot),
            Integrations(snapshot),
            Credentials(snapshot),
            SafeModeFinding(snapshot)
        };
        return new(HealthStatuses.Worst(findings.Select(f => f.Status)), findings);
    }

    public static IReadOnlyList<string> RepairActions { get; } =
    [
        "revalidate-directory",
        "rebuild-inventory",
        "refresh-metadata",
        "reverify-cache",
        "retry-transfers",
        "recover-transaction",
        "restore-defaults"
    ];

    public static bool IsSafeRepair(string? action) =>
        RepairActions.Contains((action ?? "").Trim().ToLowerInvariant());

    private static HealthFinding Settings(HealthSnapshot s)
    {
        if (!s.SettingsReadable)
            return new("settings", "Application configuration", HealthStatuses.Critical,
                "Settings could not be read.", s.SettingsError ?? "The settings file is missing or unreadable.",
                "The updater keeps an .invalid copy. Review settings and save them again.", "restore-defaults");
        if (!s.SettingsMigrated)
            return new("settings", "Application configuration", HealthStatuses.Warning,
                "Settings used an older schema and were migrated in memory.",
                "The application was upgraded from an earlier version.",
                "Save settings once to write the current schema. A backup of the previous file is kept.", null);
        return new("settings", "Application configuration", HealthStatuses.Healthy,
            "Settings loaded successfully.", "Configuration is readable.", "No action needed.", null);
    }

    private static HealthFinding Game(HealthSnapshot s) =>
        s.GameDetected
            ? new("game", "FS25 installation", HealthStatuses.Healthy, "Farming Simulator 25 was detected.",
                "A known install path or custom folder is present.", "No action needed.", null)
            : new("game", "FS25 installation", HealthStatuses.RequiresAttention, "Farming Simulator 25 was not detected.",
                "The game is not installed in a discovered location.",
                "Browse to the installation folder in Settings.", "revalidate-directory");

    private static HealthFinding Mods(HealthSnapshot s) =>
        s.ModsDirectoryReady
            ? new("mods", "Active mods directory", HealthStatuses.Healthy, "The active mods folder is available.",
                "gameSettings.xml or the override points at a usable folder.", "No action needed.", null)
            : new("mods", "Active mods directory", HealthStatuses.RequiresAttention,
                s.ModsError ?? "The active mods folder is unavailable.",
                "The profile or override path is missing.",
                "Select the FS25 profile or mods folder in Settings.", "revalidate-directory");

    private static HealthFinding Permissions(HealthSnapshot s)
    {
        if (!s.ModsDirectoryReady)
            return new("permissions", "Directory permissions", HealthStatuses.Unknown,
                "Permissions were not checked because the mods folder is unavailable.",
                "No folder to probe.", "Select a mods folder first.", "revalidate-directory");
        return s.ModsWritable
            ? new("permissions", "Directory permissions", HealthStatuses.Healthy, "The mods folder is writable.",
                "Write access succeeded.", "No action needed.", null)
            : new("permissions", "Directory permissions", HealthStatuses.RequiresAttention,
                "The mods folder is not writable.", "Windows denied write access.",
                "Choose a folder your account can write to.", "revalidate-directory");
    }

    private static HealthFinding Profile(HealthSnapshot s) =>
        s.ProfileValid
            ? new("profile", "Server profile", HealthStatuses.Healthy, "The selected server profile is valid.",
                "Required identity and endpoint fields are present.", "No action needed.", null)
            : new("profile", "Server profile", HealthStatuses.RequiresAttention, "The selected server profile is invalid.",
                "The address, provider, or display name is incomplete.",
                "Edit the profile in Settings.", null);

    private static HealthFinding Connectivity(HealthSnapshot s)
    {
        if (s.Offline)
            return new("server", "Server connectivity", HealthStatuses.Warning,
                "The last check used a cached manifest.", "The live feed did not respond.",
                "Retry when the server is reachable. Synchronization stays disabled while offline.", "refresh-metadata");
        return s.ServerReachable
            ? new("server", "Server connectivity", HealthStatuses.Healthy, "The server feed responded.",
                "A live status check succeeded.", "No action needed.", null)
            : new("server", "Server connectivity", HealthStatuses.Unknown, "The server has not been checked yet.",
                "No live or cached observation is available.", "Run Check for Updates.", "refresh-metadata");
    }

    private static HealthFinding Cache(HealthSnapshot s) =>
        s.CacheReadable
            ? new("cache", "Download cache", HealthStatuses.Healthy, "The download cache is readable.",
                "Cache folders could be inspected.", "No action needed.", null)
            : new("cache", "Download cache", HealthStatuses.Warning, "The download cache could not be inspected.",
                "The folder is missing or unreadable.", "Reverify cached archives after the folder is available.",
                "reverify-cache");

    private static HealthFinding Backups(HealthSnapshot s) =>
        s.BackupsReadable
            ? new("backups", "Backup integrity", HealthStatuses.Healthy, "Backup records are readable.",
                "The backups folder could be listed.", "No action needed.", null)
            : new("backups", "Backup integrity", HealthStatuses.Warning, "Backup records could not be read.",
                "The backups folder is missing or unreadable.",
                "Open Backups after the folder is available. Backups are not deleted automatically.", null);

    private static HealthFinding Recovery(HealthSnapshot s) =>
        s.PendingRecovery
            ? new("recovery", "Pending recovery", HealthStatuses.RequiresAttention,
                "An interrupted installation transaction is pending.",
                "A previous sync did not finish writing the recovery journal.",
                "Recover the interrupted transaction. Personal files are not replaced unless the journal requires rollback.",
                "recover-transaction")
            : new("recovery", "Pending recovery", HealthStatuses.Healthy, "No interrupted installation is pending.",
                "The recovery journal is empty.", "No action needed.", null);

    private static HealthFinding Disk(HealthSnapshot s)
    {
        if (s.FreeBytes is null)
            return new("disk", "Available disk space", HealthStatuses.Unknown, "Free space could not be measured.",
                "The drive did not report available space.", "Check the mods drive in Windows.", null);
        if (s.FreeBytes < 512L * 1024 * 1024)
            return new("disk", "Available disk space", HealthStatuses.Critical,
                $"Only {ByteFormatter.Format(s.FreeBytes)} is free.",
                "The mods or app-data drive is nearly full.",
                "Free storage before downloading a large mod pack.", null);
        if (s.FreeBytes < 2L * 1024 * 1024 * 1024)
            return new("disk", "Available disk space", HealthStatuses.Warning,
                $"{ByteFormatter.Format(s.FreeBytes)} is free.",
                "Free space is limited for a complete pack fallback.",
                "Review Storage before a large synchronization.", null);
        return new("disk", "Available disk space", HealthStatuses.Healthy,
            $"{ByteFormatter.Format(s.FreeBytes)} is free.", "The drive reported usable free space.",
            "No action needed.", null);
    }

    private static HealthFinding Updates(HealthSnapshot s) =>
        s.UpdateServerReachable
            ? new("updates", "Application update connectivity", HealthStatuses.Healthy,
                "The update check completed.", "The signed manifest endpoint responded or no update was required.",
                "No action needed.", null)
            : new("updates", "Application update connectivity", HealthStatuses.Unknown,
                "Application update connectivity has not been confirmed.",
                "The update server was not reached in this session.",
                "Check application updates from Settings. Installation still requires a signed package and your approval.",
                null);

    private static HealthFinding Errors(HealthSnapshot s) =>
        s.RecentCriticalErrors > 0
            ? new("errors", "Recent critical errors", HealthStatuses.Warning,
                $"{s.RecentCriticalErrors} recent error(s) were recorded.",
                "Activity contains error entries from this session or recent runs.",
                "Open Activity and export diagnostics if the error repeats.", null)
            : new("errors", "Recent critical errors", HealthStatuses.Healthy, "No recent critical errors were recorded.",
                "The activity log has no current error burst.", "No action needed.", null);

    private static HealthFinding Integrations(HealthSnapshot s)
    {
        if (s.SafeModeActive)
            return new("integrations", "Optional integrations", HealthStatuses.Warning,
                "Safe mode is temporarily isolating optional integrations.",
                "The current process was started with --safe-mode or NANOFS25_SAFE_MODE.",
                "Restart without safe mode after troubleshooting. Settings and mods are unchanged.", null);
        if (string.IsNullOrWhiteSpace(s.IntegrationStatus))
            return new("integrations", "Optional integrations", HealthStatuses.Unknown,
                "Community and Discord availability has not been confirmed in this session.",
                "Those services are optional and were not checked yet.",
                "Open Community Hub if you use those features. Synchronization does not require them.", null);
        return new("integrations", "Optional integrations", HealthStatuses.Healthy,
            s.IntegrationStatus, "The last optional-integration check completed without blocking startup.",
            "No action needed.", null);
    }

    private static HealthFinding Credentials(HealthSnapshot s) =>
        s.DiscordCredentialPresent
            ? new("credentials", "Stored integration credentials", HealthStatuses.Healthy,
                "A Discord webhook credential is stored with Windows protection.",
                "The credential file is present. The URL is not displayed.",
                "Disable or remove the webhook from Privacy and Integrations if you no longer need it.", null)
            : new("credentials", "Stored integration credentials", HealthStatuses.Healthy,
                "No Discord webhook credential is stored.",
                "Webhooks stay off until you save one.",
                "No action needed.", null);

    private static HealthFinding SafeModeFinding(HealthSnapshot s) =>
        s.SafeModeActive
            ? new("safemode", "Safe mode", HealthStatuses.Warning,
                "Optional integrations, holiday lights, and background automation are temporarily disabled.",
                "Safe mode is active for this process only.",
                "Diagnostics remain available. Restart normally when troubleshooting is finished.", null)
            : new("safemode", "Safe mode", HealthStatuses.Healthy, "Safe mode is off.",
                "The application started with the saved optional features.", "No action needed.", null);

    private static HealthFinding Background(HealthSnapshot s) =>
        s.BackgroundHealthy
            ? new("background", "Background services", HealthStatuses.Healthy, "Background services are idle or running normally.",
                "The poll timer is active and no job is stuck.", "No action needed.", null)
            : new("background", "Background services", HealthStatuses.Warning, "A background service reported a problem.",
                "A job failed or the poll loop recorded an error.",
                "Review Activity and Scheduler. Background work does not install Windows tasks.", null);
}
