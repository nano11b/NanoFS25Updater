namespace NanoFS25Updater.Core;

public sealed record PresetPreview(
    string Preset,
    string Summary,
    IReadOnlyList<string> Changes,
    bool EnablesAutomation,
    bool RequiresApproval);

public static class ConfigurationPresets
{
    public const string Manual = "manual";
    public const string Balanced = "balanced";
    public const string Automated = "automated";
    public const string Custom = "custom";

    public static readonly string[] All = [Manual, Balanced, Automated, Custom];

    public static string Normalize(string? preset)
    {
        var value = (preset ?? Custom).Trim().ToLowerInvariant();
        return All.Contains(value) ? value : Custom;
    }

    public static string Describe(string preset) => Normalize(preset) switch
    {
        Manual => "No automatic synchronization. You start checks and verification. Background activity stays minimal.",
        Balanced => "Periodic server checks and update notifications. Synchronization still waits for your approval.",
        Automated => "User-authorized scheduled synchronization, background verification, and retry of eligible failed operations.",
        _ => "Keep the current custom rules and preferences."
    };

    public static PresetPreview Preview(
        string preset,
        bool currentAutoCheck,
        bool currentAutoSync,
        bool currentNotifications,
        string currentScheduleMode)
    {
        preset = Normalize(preset);
        var changes = new List<string>();
        switch (preset)
        {
            case Manual:
                if (currentAutoCheck) changes.Add("Turn off automatic server checks.");
                if (currentAutoSync) changes.Add("Turn off automatic synchronization.");
                changes.Add("Set the sync schedule to off.");
                if (currentNotifications) changes.Add("Keep notifications unless you change them separately.");
                break;
            case Balanced:
                if (!currentAutoCheck) changes.Add("Turn on periodic server checks.");
                if (currentAutoSync) changes.Add("Turn off automatic synchronization; keep manual approval.");
                if (!currentNotifications) changes.Add("Turn on update notifications.");
                if (!string.Equals(currentScheduleMode, "interval", StringComparison.OrdinalIgnoreCase))
                    changes.Add("Use interval checks.");
                break;
            case Automated:
                if (!currentAutoCheck) changes.Add("Turn on periodic server checks.");
                changes.Add("Enable scheduled synchronization only after you approve file changes.");
                if (!currentNotifications) changes.Add("Turn on notifications.");
                changes.Add("Allow retry of eligible failed downloads after authorization.");
                break;
            default:
                changes.Add("No preset values will be applied.");
                break;
        }
        bool automation = preset == Automated;
        return new(preset, Describe(preset), changes, automation, automation);
    }

    public static (bool AutoCheck, bool AutoSync, bool Notifications, string ScheduleMode) ApplyValues(string preset) =>
        Normalize(preset) switch
        {
            Manual => (false, false, true, "off"),
            Balanced => (true, false, true, "interval"),
            Automated => (true, false, true, "daily"), // AutoSync stays false until the user authorizes it.
            _ => (true, false, true, "interval")
        };
}
