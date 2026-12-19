using System.Text.Json;

namespace NanoFS25Updater.Core;

public static class CommunityEvents
{
    public static readonly string[] Categories =
    [
        "Multiplayer sessions", "Community farming events", "Convoy events",
        "Server maintenance", "Map changes", "Mod update periods"
    ];

    public static CommunityEvent Normalize(CommunityEvent? item)
    {
        item ??= new();
        var zone = string.IsNullOrWhiteSpace(item.TimeZoneId) ? "UTC" : item.TimeZoneId.Trim();
        try { _ = TimeZoneInfo.FindSystemTimeZoneById(zone); }
        catch (TimeZoneNotFoundException) { zone = "UTC"; }
        catch (InvalidTimeZoneException) { zone = "UTC"; }
        var category = Categories.Contains(item.Category) ? item.Category : "Multiplayer sessions";
        return item with
        {
            Id = string.IsNullOrWhiteSpace(item.Id) ? Guid.NewGuid().ToString("N") : CommunityText.Sanitize(item.Id, 64),
            CommunityId = CommunityProfiles.SanitizeId(item.CommunityId),
            Name = CommunityText.Title(item.Name),
            Description = CommunityText.Body(item.Description),
            TimeZoneId = zone,
            ServerId = CommunityProfiles.SanitizeId(item.ServerId),
            Organizer = CommunityText.Sanitize(item.Organizer, 80),
            Url = CommunityUrls.TryHttpUrl(item.Url, out var uri) ? uri.AbsoluteUri : "",
            Category = category,
            ReminderMinutes = item.ReminderMinutes is >= 5 and <= 24 * 60 ? item.ReminderMinutes : 60
        };
    }

    public static DateTimeOffset ToUtc(DateTime localUnspecified, string timeZoneId)
    {
        var zone = Resolve(timeZoneId);
        var unspecified = DateTime.SpecifyKind(localUnspecified, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(unspecified))
            unspecified = unspecified.AddHours(1);
        var offset = zone.IsAmbiguousTime(unspecified)
            ? zone.GetAmbiguousTimeOffsets(unspecified).Max()
            : zone.GetUtcOffset(unspecified);
        return new DateTimeOffset(unspecified, offset).ToUniversalTime();
    }

    public static DateTimeOffset ToZone(DateTimeOffset instant, string timeZoneId) =>
        TimeZoneInfo.ConvertTime(instant, Resolve(timeZoneId));

    public static string Display(CommunityEvent item)
    {
        var local = ToZone(item.StartsAt, item.TimeZoneId);
        return $"{local:ddd d MMM yyyy HH:mm} ({item.TimeZoneId})";
    }

    public static IReadOnlyList<CommunityEvent> Upcoming(IEnumerable<CommunityEvent> events, DateTimeOffset now, string? communityId = null) =>
        events.Select(Normalize)
            .Where(e => e.Name.Length > 0 && e.StartsAt >= now.AddHours(-2))
            .Where(e => communityId is null || e.CommunityId.Equals(communityId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.StartsAt)
            .ToList();

    public static IReadOnlyList<CommunityEvent> DueReminders(IEnumerable<CommunityEvent> events, DateTimeOffset now) =>
        events.Select(Normalize)
            .Where(e => e.ReminderEnabled && e.StartsAt > now && e.StartsAt - now <= TimeSpan.FromMinutes(e.ReminderMinutes))
            .ToList();

    public static IReadOnlyList<CommunityEvent> ParseFeed(byte[] bytes, string communityId)
    {
        if (bytes.Length == 0) return [];
        if (bytes.Length > AnnouncementFeed.MaxBytes) throw new UpdaterException("The event feed exceeded the permitted size.");
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
        var root = document.RootElement;
        var array = root.ValueKind == JsonValueKind.Array ? root
            : root.ValueKind == JsonValueKind.Object && root.TryGetProperty("events", out var named) ? named
            : default;
        if (array.ValueKind != JsonValueKind.Array) throw new UpdaterException("The event feed is not a supported JSON list.");
        var rows = new List<CommunityEvent>();
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var name = CommunityText.Title(Read(item, "name") ?? Read(item, "title"));
            if (name.Length == 0) continue;
            var zone = Read(item, "timeZone") ?? Read(item, "timeZoneId") ?? "UTC";
            var startText = Read(item, "startsAt") ?? Read(item, "start") ?? Read(item, "date");
            if (!DateTimeOffset.TryParse(startText, out var starts))
            {
                if (!DateTime.TryParse(startText, out var local)) continue;
                starts = ToUtc(local, zone);
            }
            rows.Add(Normalize(new CommunityEvent
            {
                Id = Read(item, "id") ?? Guid.NewGuid().ToString("N"),
                CommunityId = communityId,
                Name = name,
                Description = Read(item, "description") ?? "",
                StartsAt = starts.ToUniversalTime(),
                TimeZoneId = zone,
                ServerId = Read(item, "serverId") ?? "",
                Organizer = Read(item, "organizer") ?? "",
                Url = Read(item, "url") ?? "",
                Category = Read(item, "category") ?? "Multiplayer sessions"
            }));
            if (rows.Count >= 80) break;
        }
        return rows;
    }

    private static TimeZoneInfo Resolve(string timeZoneId)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(timeZoneId) ? "UTC" : timeZoneId); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    private static string? Read(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String or JsonValueKind.Number
            ? value.ToString() : null;
}
