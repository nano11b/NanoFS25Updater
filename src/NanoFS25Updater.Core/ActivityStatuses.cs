namespace NanoFS25Updater.Core;

/// <summary>
/// Maps activity-log categories to a coarse severity for filtering and display.
/// </summary>
public static class ActivityStatuses
{
    public static string Severity(string? category) => category?.Trim().ToLowerInvariant() switch
    {
        "error" => "Error",
        "warning" or "offline" => "Warning",
        "app-update" or "detection" or "settings" or "startup" or "check" or "manifest"
            or "sync" or "download" or "archive" or "restore" or "map" => "Info",
        _ => "Info"
    };

    public static bool Matches(string? category, string? message, string filter, string search)
    {
        if (!string.IsNullOrWhiteSpace(filter) && filter is not "All events")
        {
            var severity = Severity(category);
            if (filter == "Errors" && severity != "Error") return false;
            if (filter == "Warnings" && severity != "Warning") return false;
            if (filter == "Info" && severity != "Info") return false;
            if (filter is not ("Errors" or "Warnings" or "Info")
                && !string.Equals(category, filter, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        if (string.IsNullOrWhiteSpace(search)) return true;
        return (category?.Contains(search, StringComparison.OrdinalIgnoreCase) == true)
            || (message?.Contains(search, StringComparison.OrdinalIgnoreCase) == true);
    }
}
