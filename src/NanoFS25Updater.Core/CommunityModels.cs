namespace NanoFS25Updater.Core;

public static class CommunityListingKinds
{
    public const string User = "user";
    public const string Featured = "featured";
    public const string Listed = "listed";
}

/// <summary>
/// Independently stored community profile. Secrets, webhook URLs, and local filesystem paths are never stored here.
/// </summary>
public sealed record CommunityProfile
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Website { get; init; } = "";
    public string DiscordInvite { get; init; } = "";
    public string Rules { get; init; } = "";
    public string Contact { get; init; } = "";
    public IReadOnlyList<string> Resources { get; init; } = [];
    public IReadOnlyList<string> ServerIds { get; init; } = [];
    public bool Favorite { get; init; }
    public bool Featured { get; init; }
    public string ListingKind { get; init; } = CommunityListingKinds.User;
    public string AccentColor { get; init; } = "";
    public string AnnouncementFeedUrl { get; init; } = "";
    public string EventFeedUrl { get; init; } = "";
    public string LogoFileName { get; init; } = "";
    public string BannerFileName { get; init; } = "";

    public static CommunityProfile Impulse101 { get; } = new()
    {
        Id = "impulse101",
        Name = "Impulse 101",
        Description = "A multiplayer gaming community. Find an Impulse 101 Farming Simulator 25 server and get set up to play.",
        Website = "https://impulse101.cc/",
        Resources = ["https://impulse101.cc/", "https://impulse101.cc/servers/"],
        ServerIds = ["impulse101"],
        Featured = true,
        ListingKind = CommunityListingKinds.Featured
    };
}

public sealed record CommunityDocument(IReadOnlyList<CommunityProfile> Communities, string ActiveCommunityId = "impulse101");

public sealed record CommunityAnnouncement
{
    public string Id { get; init; } = "";
    public string CommunityId { get; init; } = "";
    public string Title { get; init; } = "";
    public string Body { get; init; } = "";
    public DateTimeOffset? PublishedAt { get; init; }
    public string Category { get; init; } = "General";
    public string Severity { get; init; } = "Info";
    public DateTimeOffset? ExpiresAt { get; init; }
    public string Url { get; init; } = "";
    public string Source { get; init; } = "";
    public string SourceKind { get; init; } = "community";
    public bool Pinned { get; init; }
    public bool Dismissed { get; init; }
    public bool Unread { get; init; } = true;
}

public sealed record AnnouncementCacheDocument(
    string CommunityId,
    DateTimeOffset FetchedAt,
    string FeedUrl,
    IReadOnlyList<CommunityAnnouncement> Items);

public sealed record CommunityEvent
{
    public string Id { get; init; } = "";
    public string CommunityId { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public DateTimeOffset StartsAt { get; init; }
    public string TimeZoneId { get; init; } = "UTC";
    public string ServerId { get; init; } = "";
    public string Organizer { get; init; } = "";
    public string Url { get; init; } = "";
    public string Category { get; init; } = "Multiplayer sessions";
    public bool ReminderEnabled { get; init; }
    public int ReminderMinutes { get; init; } = 60;
}

public sealed record EventDocument(IReadOnlyList<CommunityEvent> Events);

public sealed record DirectoryEntry
{
    public string Id { get; init; } = "";
    public string ServerName { get; init; } = "";
    public string CommunityName { get; init; } = "";
    public string Description { get; init; } = "";
    public string ListingKind { get; init; } = CommunityListingKinds.User;
    public string? Availability { get; init; }
    public string? Map { get; init; }
    public int? Capacity { get; init; }
    public string? GameVersion { get; init; }
    public string Website { get; init; } = "";
    public string ProfileId { get; init; } = "";
}

public sealed record DiscordIntegrationSettings
{
    public bool RichPresenceEnabled { get; init; }
    public bool ShareServerName { get; init; }
    public bool ShareSyncStatus { get; init; } = true;
    public bool ShareCommunityName { get; init; }
    public bool ShareMapName { get; init; }
    public string ApplicationId { get; init; } = "";
    public bool WebhookEnabled { get; init; }
    public bool NotifyManifestChanges { get; init; } = true;
    public bool NotifyNewMods { get; init; } = true;
    public bool NotifyAvailability { get; init; }
    public bool NotifySyncCompleted { get; init; } = true;
    public bool NotifySyncFailed { get; init; } = true;
    public bool NotifyAnnouncements { get; init; }
    public bool NotifyApplicationUpdates { get; init; }
    public bool NotifyMaintenance { get; init; }

    public static DiscordIntegrationSettings Normalize(DiscordIntegrationSettings? settings)
    {
        settings ??= new();
        var appId = (settings.ApplicationId ?? "").Trim();
        if (appId.Length > 0 && !CommunityUrls.IsDiscordApplicationId(appId)) appId = "";
        return settings with
        {
            ApplicationId = appId,
            RichPresenceEnabled = settings.RichPresenceEnabled && appId.Length > 0
        };
    }
}

public sealed record DiscordDeliveryRecord(
    DateTimeOffset At,
    string Category,
    string Title,
    string Result,
    string Detail);

public interface ICommunityAnnouncementProvider
{
    string Name { get; }
    Task<IReadOnlyList<CommunityAnnouncement>> FetchAsync(CommunityProfile community, CancellationToken token);
}

public interface ICommunityEventProvider
{
    string Name { get; }
    Task<IReadOnlyList<CommunityEvent>> FetchAsync(CommunityProfile community, CancellationToken token);
}

public interface ICommunityDirectoryProvider
{
    string Name { get; }
    Task<IReadOnlyList<DirectoryEntry>> ListAsync(CancellationToken token);
}

public interface INotificationDeliveryProvider
{
    string Name { get; }
    bool RequiresAuthorization { get; }
    Task PublishAsync(string title, string body, string category, CancellationToken token);
}

public sealed record DiscordPresenceActivity(string Details, string State);
