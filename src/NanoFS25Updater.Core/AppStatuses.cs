namespace NanoFS25Updater.Core;

/// <summary>
/// Independent application status labels used by the shell header.
/// Kept separate so unrelated conditions are not collapsed into one ambiguous value.
/// </summary>
public static class AppStatuses
{
    public static string Server(string connection, bool offline) => connection switch
    {
        "Feed responding" => "Server connected",
        "Checking" => "Checking server",
        "Code required" => "Feed code required",
        "Check failed" => "Server unavailable",
        "Offline · last successful check" => "Server unavailable · cached",
        "Unchecked" => "Server not checked",
        _ when offline => "Server unavailable · cached",
        _ => connection
    };

    public static string Sync(
        bool synchronizing,
        bool syncFailed,
        bool configurationReady,
        bool manifestCurrent,
        bool planReady,
        bool needsDownload,
        bool offline) => synchronizing ? "Synchronizing mods"
        : !configurationReady ? "Configuration required"
        : syncFailed ? "Synchronization failed"
        : !manifestCurrent ? "Verification incomplete"
        : offline ? "Offline · last check shown"
        : planReady ? "Ready to play"
        : needsDownload ? "Synchronization required"
        : "Verification incomplete";

    public static string Downloads(bool synchronizing, bool busy, bool indeterminate, string transferSummary)
    {
        if (synchronizing && busy) return "Downloads active";
        if (indeterminate) return "Preparing downloads";
        if (!string.IsNullOrWhiteSpace(transferSummary)
            && !transferSummary.Equals("No downloads running", StringComparison.OrdinalIgnoreCase)
            && transferSummary.Contains("downloading", StringComparison.OrdinalIgnoreCase))
            return transferSummary;
        return "No active downloads";
    }

    public static string GameInstall(bool gameFound, bool modsReady, string? profileError) =>
        !gameFound ? "Game installation unavailable"
        : profileError is not null ? profileError
        : !modsReady ? "Mod folder inaccessible"
        : "Game ready";

    public static string ApplicationUpdate(string appUpdateStatus) =>
        string.IsNullOrWhiteSpace(appUpdateStatus) ? "Application update not checked"
        : appUpdateStatus.Contains("available", StringComparison.OrdinalIgnoreCase) ? "Application update available"
        : appUpdateStatus.Contains("current", StringComparison.OrdinalIgnoreCase) ? "Application up to date"
        : appUpdateStatus.Contains("could not", StringComparison.OrdinalIgnoreCase)
            || appUpdateStatus.Contains("failed", StringComparison.OrdinalIgnoreCase)
            || appUpdateStatus.Contains("refused", StringComparison.OrdinalIgnoreCase)
            ? "Application update check failed"
        : appUpdateStatus;

    public static StatusTone ApplicationUpdateTone(string applicationUpdateStatus) => applicationUpdateStatus switch
    {
        "Application update available" => StatusTone.Warning,
        "Application up to date" => StatusTone.Success,
        "Application update check failed" => StatusTone.Error,
        _ => StatusTone.Neutral
    };
}
