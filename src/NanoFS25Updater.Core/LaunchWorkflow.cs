namespace NanoFS25Updater.Core;

public static class LaunchModes
{
    public const string LaunchGame = "launch-game";
    public const string CheckAndLaunch = "check-and-launch";
    public const string SynchronizeAndLaunch = "synchronize-and-launch";
    public const string PrepareServer = "prepare-server";
    public const string LaunchWithoutChecks = "launch-without-checks";

    public static readonly string[] All =
        [LaunchGame, CheckAndLaunch, SynchronizeAndLaunch, PrepareServer, LaunchWithoutChecks];

    public static string Normalize(string? mode)
    {
        var value = (mode ?? LaunchGame).Trim().ToLowerInvariant();
        return All.Contains(value) ? value : LaunchGame;
    }

    public static string Label(string mode) => Normalize(mode) switch
    {
        CheckAndLaunch => "Check and Launch",
        SynchronizeAndLaunch => "Synchronize and Launch",
        PrepareServer => "Prepare Selected Server",
        LaunchWithoutChecks => "Launch Without Server Checks",
        _ => "Launch Game"
    };
}

public sealed record LaunchCheck(
    string Name,
    string State,
    string Detail,
    bool Optional);

public sealed record LaunchPreparation(
    string Mode,
    IReadOnlyList<LaunchCheck> Checks,
    IReadOnlyList<string> Warnings,
    bool CanLaunch,
    bool NeedsSync,
    bool NeedsCheck);

public static class LaunchWorkflow
{
    public static LaunchPreparation Prepare(
        string mode,
        bool gameDetected,
        bool modsReady,
        bool serverAvailable,
        bool manifestCurrent,
        bool planReady,
        bool needsDownload,
        bool dlcRequired,
        bool pendingRecovery,
        bool downloadsActive,
        bool gameVersionMismatch,
        bool bypassOptional)
    {
        mode = LaunchModes.Normalize(mode);
        var checks = new List<LaunchCheck>
        {
            new("Game installation", gameDetected ? "Verified" : "Failed",
                gameDetected ? "Farming Simulator 25 was detected." : "Select the game installation in Settings.", false),
            new("Active mods directory", modsReady ? "Verified" : "Failed",
                modsReady ? "The mods folder is available." : "Select the FS25 profile or mods folder.", false),
            new("Server availability", serverAvailable ? "Verified" : "Warning",
                serverAvailable ? "The selected server responded." : "The server has not responded.", true),
            new("Manifest", manifestCurrent ? "Verified" : "Warning",
                manifestCurrent ? "Local comparison matches the current list." : "Check the server to refresh the manifest.", true),
            new("Mod compatibility", planReady && !needsDownload ? "Verified" : "Warning",
                needsDownload ? "Required archives need synchronization." : planReady ? "Local mods match the server." : "No current comparison.", true),
            new("Platform DLC", dlcRequired ? "Warning" : "Verified",
                dlcRequired ? "Install required DLC through Steam, Xbox, or the Microsoft Store." : "No missing platform DLC was identified.", true),
            new("Downloads", downloadsActive ? "Warning" : "Verified",
                downloadsActive ? "A download is still running." : "No active downloads.", true),
            new("Recovery", pendingRecovery ? "Failed" : "Verified",
                pendingRecovery ? "An interrupted installation needs recovery before launch." : "No pending recovery.", false),
            new("Game version", gameVersionMismatch ? "Warning" : "Verified",
                gameVersionMismatch ? "Installed game version differs from the server." : "No game-version mismatch was observed.", true)
        };

        var warnings = checks.Where(c => c.State is "Warning" or "Failed").Select(c => c.Name + ": " + c.Detail).ToList();
        bool optionalFailed = checks.Any(c => c.Optional && c.State != "Verified");
        bool requiredFailed = checks.Any(c => !c.Optional && c.State == "Failed");

        bool needsCheck = mode is LaunchModes.CheckAndLaunch or LaunchModes.SynchronizeAndLaunch or LaunchModes.PrepareServer;
        bool needsSync = mode is LaunchModes.SynchronizeAndLaunch or LaunchModes.PrepareServer && needsDownload;
        bool canLaunch = gameDetected && !pendingRecovery && !downloadsActive
            && (mode == LaunchModes.LaunchWithoutChecks || bypassOptional || !optionalFailed || mode == LaunchModes.PrepareServer)
            && (mode != LaunchModes.PrepareServer)
            && !requiredFailed;

        if (mode == LaunchModes.LaunchWithoutChecks)
            warnings.Add("Server checks were skipped. Unresolved compatibility warnings still apply.");
        if (mode == LaunchModes.PrepareServer)
            warnings.Add("Prepare Selected Server checks and optionally synchronizes. It does not join multiplayer.");

        return new(mode, checks, warnings, canLaunch, needsSync, needsCheck);
    }
}
