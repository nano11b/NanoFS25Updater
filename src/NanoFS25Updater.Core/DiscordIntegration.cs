using System.Text;
using System.Text.Json;

namespace NanoFS25Updater.Core;

public static class DiscordWebhook
{
    public const int MaxContent = 1800;
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(2);
    public const int MaxPerMinute = 5;
    public const int MaxAttempts = 3;

    public static string Format(string title, string body, string category)
    {
        var content = $"**{CommunityText.Title(title)}**\n{CommunityText.Body(body)}\n_{CommunityText.Sanitize(category, 40)}_";
        if (content.Length > MaxContent) content = content[..MaxContent];
        return JsonSerializer.Serialize(new
        {
            username = "NanoFS25Updater",
            allowed_mentions = new { parse = Array.Empty<string>() },
            content
        });
    }

    public static bool CategoryEnabled(DiscordIntegrationSettings settings, string category) => category switch
    {
        "manifest" or "server-changes" => settings.NotifyManifestChanges,
        "mods" => settings.NotifyNewMods,
        "availability" => settings.NotifyAvailability,
        "sync-completed" or "synchronization" => settings.NotifySyncCompleted,
        "sync-failed" => settings.NotifySyncFailed,
        "announcements" => settings.NotifyAnnouncements,
        "application-updates" => settings.NotifyApplicationUpdates,
        "maintenance" => settings.NotifyMaintenance,
        _ => false
    };

    public static bool AllowSend(IReadOnlyList<DateTimeOffset> recent, DateTimeOffset now)
    {
        if (recent.Count > 0 && now - recent[^1] < MinInterval) return false;
        return recent.Count(t => now - t < TimeSpan.FromMinutes(1)) < MaxPerMinute;
    }

    public static TimeSpan RetryDelay(int attempt) => TimeSpan.FromSeconds(Math.Min(8, Math.Pow(2, Math.Clamp(attempt, 0, 3))));
}

public static class DiscordPresence
{
    public static DiscordPresenceActivity Compose(
        DiscordIntegrationSettings settings,
        string? communityName,
        string? serverName,
        string? mapName,
        string activity,
        bool gameRunning)
    {
        settings = DiscordIntegrationSettings.Normalize(settings);
        var details = "Using NanoFS25Updater";
        if (gameRunning) details = "Playing Farming Simulator 25";
        else if (!string.IsNullOrWhiteSpace(activity)) details = CommunityText.Sanitize(activity, 80);

        var parts = new List<string>();
        if (settings.ShareCommunityName && !string.IsNullOrWhiteSpace(communityName))
            parts.Add(CommunityText.Sanitize(communityName, 40));
        if (settings.ShareServerName && !string.IsNullOrWhiteSpace(serverName))
            parts.Add(CommunityText.Sanitize(serverName, 40));
        if (settings.ShareMapName && !string.IsNullOrWhiteSpace(mapName))
            parts.Add(CommunityText.Sanitize(mapName, 40));
        if (settings.ShareSyncStatus && !string.IsNullOrWhiteSpace(activity) && !gameRunning)
            parts.Add(CommunityText.Sanitize(activity, 40));
        var state = parts.Count == 0 ? "NanoFS25Updater" : string.Join(" · ", parts);
        return new(Redact(details), Redact(state));
    }

    public static string Handshake(string applicationId) =>
        JsonSerializer.Serialize(new { v = 1, client_id = applicationId });

    public static string SetActivity(int processId, DiscordPresenceActivity activity, string nonce) =>
        JsonSerializer.Serialize(new
        {
            cmd = "SET_ACTIVITY",
            nonce,
            args = new
            {
                pid = processId,
                activity = new { details = activity.Details, state = activity.State, instance = false }
            }
        });

    public static byte[] Frame(int opcode, string json)
    {
        var payload = Encoding.UTF8.GetBytes(json);
        var frame = new byte[8 + payload.Length];
        BitConverter.TryWriteBytes(frame.AsSpan(0, 4), opcode);
        BitConverter.TryWriteBytes(frame.AsSpan(4, 4), payload.Length);
        payload.CopyTo(frame.AsSpan(8));
        return frame;
    }

    private static string Redact(string value)
    {
        if (value.Contains(":\\", StringComparison.Ordinal) || value.Contains("/home/", StringComparison.OrdinalIgnoreCase)
            || value.Contains("http://", StringComparison.OrdinalIgnoreCase) || value.Contains("https://", StringComparison.OrdinalIgnoreCase))
            return "NanoFS25Updater";
        return value;
    }
}
