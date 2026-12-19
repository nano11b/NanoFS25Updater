namespace NanoFS25Updater.Core;

public sealed record NotificationPreferences
{
    public bool QuietHoursEnabled { get; init; }
    public int QuietStartHour { get; init; } = 22;
    public int QuietEndHour { get; init; } = 7;
    public bool GroupSimilar { get; init; } = true;
    public IReadOnlyList<string> MutedCategories { get; init; } = [];
    public bool DesktopNotifications { get; init; } = true;
    public bool DiscordEnabled { get; init; }

    public static NotificationPreferences Normalize(NotificationPreferences? prefs)
    {
        prefs ??= new();
        return prefs with
        {
            QuietStartHour = prefs.QuietStartHour is >= 0 and <= 23 ? prefs.QuietStartHour : 22,
            QuietEndHour = prefs.QuietEndHour is >= 0 and <= 23 ? prefs.QuietEndHour : 7,
            MutedCategories = (prefs.MutedCategories ?? []).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            DiscordEnabled = false // External providers stay off until a future authorized integration exists.
        };
    }
}

public interface INotificationProvider
{
    string Name { get; }
    bool RequiresAuthorization { get; }
    Task PublishAsync(string title, string body, string category, CancellationToken token);
}

public sealed class InAppNotificationProvider : INotificationProvider
{
    public string Name => "in-app";
    public bool RequiresAuthorization => false;
    public Task PublishAsync(string title, string body, string category, CancellationToken token) => Task.CompletedTask;
}

public static class NotificationPolicy
{
    public static string CategoryFor(string title, string kind)
    {
        var text = (title + " " + kind).ToLowerInvariant();
        if (text.Contains("sync")) return "synchronization";
        if (text.Contains("update") && text.Contains("application")) return "application-updates";
        if (text.Contains("mod") || text.Contains("manifest") || text.Contains("server")) return "server-changes";
        if (text.Contains("storage") || text.Contains("disk") || text.Contains("space")) return "storage";
        if (text.Contains("dlc")) return "dlc";
        if (text.Contains("automation") || text.Contains("job")) return "automation";
        if (text.Contains("archive") || text.Contains("integrity")) return "integrity";
        return "general";
    }

    public static string? PageFor(string category) => category switch
    {
        "synchronization" => "Downloads",
        "application-updates" => "About",
        "server-changes" => "Server",
        "storage" => "Storage",
        "dlc" => "Mod Manager",
        "automation" => "Automation",
        "integrity" => "Health Center",
        _ => "Notifications"
    };

    public static bool ShouldEmit(
        NotificationPreferences prefs,
        DateTimeOffset nowLocal,
        string category,
        string title,
        string body,
        IReadOnlyDictionary<string, DateTimeOffset> recent,
        TimeSpan dedupeWindow)
    {
        prefs = NotificationPreferences.Normalize(prefs);
        if (prefs.MutedCategories.Contains(category, StringComparer.OrdinalIgnoreCase)) return false;
        if (prefs.QuietHoursEnabled && MaintenanceScheduler.InsideWindow(nowLocal.Hour, prefs.QuietStartHour, prefs.QuietEndHour)
            && category is not "application-updates")
            return false;
        var key = category + "\n" + title + "\n" + body;
        return !recent.TryGetValue(key, out var previous) || nowLocal - previous >= dedupeWindow;
    }

    public static int UnreadCount(IEnumerable<AppNotification> items) => items.Count(n => !n.Read);
}
