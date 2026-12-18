namespace NanoFS25Updater.Core;

/// <summary>
/// Dashboard / shell readiness. Distinct from the five independent header status lines.
/// </summary>
public enum ReadinessState
{
    ReadyToPlay,
    UpdatesRequired,
    Synchronizing,
    DlcRequired,
    ServerOffline,
    GameRunning,
    VerificationRequired,
    AttentionRequired,
    ConfigurationRequired
}

public enum StatusTone
{
    Neutral,
    Success,
    Warning,
    Error,
    Info,
    Busy
}

public static class ReadinessLogic
{
    public static string Label(ReadinessState state) => state switch
    {
        ReadinessState.ReadyToPlay => "Ready to play",
        ReadinessState.UpdatesRequired => "Updates required",
        ReadinessState.Synchronizing => "Synchronization in progress",
        ReadinessState.DlcRequired => "DLC required",
        ReadinessState.ServerOffline => "Server offline",
        ReadinessState.GameRunning => "Game running",
        ReadinessState.VerificationRequired => "Verification required",
        ReadinessState.AttentionRequired => "Attention required",
        ReadinessState.ConfigurationRequired => "Configuration required",
        _ => "Attention required"
    };

    public static StatusTone Tone(ReadinessState state) => state switch
    {
        ReadinessState.ReadyToPlay => StatusTone.Success,
        ReadinessState.UpdatesRequired => StatusTone.Warning,
        ReadinessState.Synchronizing => StatusTone.Busy,
        ReadinessState.DlcRequired => StatusTone.Warning,
        ReadinessState.ServerOffline => StatusTone.Error,
        ReadinessState.GameRunning => StatusTone.Info,
        ReadinessState.VerificationRequired => StatusTone.Warning,
        ReadinessState.ConfigurationRequired => StatusTone.Warning,
        _ => StatusTone.Warning
    };

    public static StatusTone SyncTone(string syncStatus) => syncStatus switch
    {
        "Ready to play" => StatusTone.Success,
        "Synchronizing mods" => StatusTone.Busy,
        "Synchronization failed" => StatusTone.Error,
        "Synchronization required" => StatusTone.Warning,
        "Verification incomplete" => StatusTone.Warning,
        "Configuration required" => StatusTone.Warning,
        "Offline · last check shown" => StatusTone.Warning,
        _ => StatusTone.Neutral
    };

    public static StatusTone ServerTone(string serverStatus) => serverStatus switch
    {
        "Server connected" => StatusTone.Success,
        "Checking server" => StatusTone.Busy,
        "Feed code required" => StatusTone.Warning,
        "Server unavailable" => StatusTone.Error,
        "Server unavailable · cached" => StatusTone.Warning,
        "Server not checked" => StatusTone.Neutral,
        _ => StatusTone.Neutral
    };

    public static ReadinessState Evaluate(
        bool gameRunning,
        bool synchronizing,
        bool configurationReady,
        bool syncFailed,
        bool serverUnreachable,
        bool offline,
        bool manifestCurrent,
        bool planReady,
        bool needsDownload,
        bool dlcRequired)
    {
        if (gameRunning) return ReadinessState.GameRunning;
        if (synchronizing) return ReadinessState.Synchronizing;
        if (!configurationReady) return ReadinessState.ConfigurationRequired;
        if (serverUnreachable && !offline) return ReadinessState.ServerOffline;
        if (syncFailed) return ReadinessState.AttentionRequired;
        if (!manifestCurrent) return ReadinessState.VerificationRequired;
        if (offline) return ReadinessState.VerificationRequired;
        if (dlcRequired) return ReadinessState.DlcRequired;
        if (planReady) return ReadinessState.ReadyToPlay;
        if (needsDownload) return ReadinessState.UpdatesRequired;
        return ReadinessState.AttentionRequired;
    }
}
