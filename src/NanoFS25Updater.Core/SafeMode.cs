namespace NanoFS25Updater.Core;

public sealed record SafeModeState(bool Active, string Reason)
{
    public static SafeModeState Off { get; } = new(false, "Safe mode is off.");
}

/// <summary>
/// Temporary startup isolation. Does not delete settings or modify mods folders.
/// </summary>
public static class SafeMode
{
    public const string Argument = "--safe-mode";
    public const string EnvironmentVariable = "NANOFS25_SAFE_MODE";

    public static SafeModeState Detect(IEnumerable<string>? args = null, string? environment = null)
    {
        if (args?.Any(a => a.Equals(Argument, StringComparison.OrdinalIgnoreCase)) == true)
            return new(true, "Safe mode was requested with --safe-mode.");
        var value = environment ?? Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (value is "1" or "true" or "TRUE" or "yes")
            return new(true, "Safe mode was requested with NANOFS25_SAFE_MODE.");
        return SafeModeState.Off;
    }

    public static bool AllowsHolidayLights(SafeModeState state, bool configured) => !state.Active && configured;
    public static bool AllowsDiscord(SafeModeState state) => !state.Active;
    public static bool AllowsBackgroundAutomation(SafeModeState state) => !state.Active;
    public static bool AllowsCommunityRefresh(SafeModeState state) => !state.Active;
}
