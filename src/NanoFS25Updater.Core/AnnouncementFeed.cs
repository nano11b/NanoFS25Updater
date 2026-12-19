using System.Text.Json;
using System.Xml.Linq;

namespace NanoFS25Updater.Core;

public static class AnnouncementFeed
{
    public const int MaxItems = 80;
    public const int MaxBytes = 512 * 1024;

    public static IReadOnlyList<CommunityAnnouncement> Parse(byte[] bytes, string communityId, string source, string sourceKind)
    {
        if (bytes.Length == 0) return [];
        if (bytes.Length > MaxBytes) throw new UpdaterException("The announcement feed exceeded the permitted size.");
        var text = System.Text.Encoding.UTF8.GetString(bytes).TrimStart();
        if (text.StartsWith('<')) return ParseXml(bytes, communityId, source, sourceKind);
        return ParseJson(text, communityId, source, sourceKind);
    }

    public static IReadOnlyList<CommunityAnnouncement> Visible(IEnumerable<CommunityAnnouncement> items, DateTimeOffset now, string? communityId = null, string? category = null)
    {
        return items
            .Where(a => !a.Dismissed)
            .Where(a => a.ExpiresAt is null || a.ExpiresAt > now)
            .Where(a => communityId is null || a.CommunityId.Equals(communityId, StringComparison.OrdinalIgnoreCase))
            .Where(a => category is null || category is "All" || a.Category.Equals(category, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(a => a.Pinned)
            .ThenByDescending(a => a.PublishedAt ?? DateTimeOffset.MinValue)
            .ToList();
    }

    private static IReadOnlyList<CommunityAnnouncement> ParseJson(string text, string communityId, string source, string sourceKind)
    {
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 8, CommentHandling = JsonCommentHandling.Skip });
        var root = document.RootElement;
        JsonElement array = root.ValueKind == JsonValueKind.Array ? root
            : root.ValueKind == JsonValueKind.Object && root.TryGetProperty("announcements", out var named) ? named
            : root.ValueKind == JsonValueKind.Object && root.TryGetProperty("items", out var items) ? items
            : default;
        if (array.ValueKind != JsonValueKind.Array) throw new UpdaterException("The announcement feed is not a supported JSON list.");
        var rows = new List<CommunityAnnouncement>();
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var title = CommunityText.Title(Read(item, "title") ?? Read(item, "name"));
            if (title.Length == 0) continue;
            var url = CommunityUrls.TryHttpUrl(Read(item, "url") ?? Read(item, "link"), out var uri) ? uri.AbsoluteUri : "";
            rows.Add(new CommunityAnnouncement
            {
                Id = CommunityText.Sanitize(Read(item, "id") ?? Guid.NewGuid().ToString("N"), 64),
                CommunityId = communityId,
                Title = title,
                Body = CommunityText.Body(Read(item, "body") ?? Read(item, "description") ?? Read(item, "content")),
                PublishedAt = ReadDate(Read(item, "publishedAt") ?? Read(item, "date") ?? Read(item, "published")),
                Category = NormalizeCategory(Read(item, "category")),
                Severity = NormalizeSeverity(Read(item, "severity") ?? Read(item, "priority")),
                ExpiresAt = ReadDate(Read(item, "expiresAt") ?? Read(item, "expires")),
                Url = url,
                Source = CommunityText.Sanitize(source, 120),
                SourceKind = sourceKind is "seven-labs" ? "seven-labs" : "community",
                Pinned = string.Equals(Read(item, "pinned"), "true", StringComparison.OrdinalIgnoreCase)
            });
            if (rows.Count >= MaxItems) break;
        }
        return rows;
    }

    private static IReadOnlyList<CommunityAnnouncement> ParseXml(byte[] bytes, string communityId, string source, string sourceKind)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var reader = FileSafety.Xml(stream, MaxBytes);
        var document = XDocument.Load(reader);
        var root = document.Root ?? throw new UpdaterException("The announcement feed XML was empty.");
        var entries = root.Name.LocalName.Equals("rss", StringComparison.OrdinalIgnoreCase)
            ? root.Descendants().Where(e => e.Name.LocalName == "item")
            : root.Name.LocalName.Equals("feed", StringComparison.OrdinalIgnoreCase)
                ? root.Elements().Where(e => e.Name.LocalName == "entry")
                : root.Elements().Where(e => e.Name.LocalName is "item" or "announcement" or "entry");
        var rows = new List<CommunityAnnouncement>();
        foreach (var entry in entries)
        {
            var title = CommunityText.Title(Child(entry, "title"));
            if (title.Length == 0) continue;
            var link = Child(entry, "link") ?? entry.Elements().FirstOrDefault(e => e.Name.LocalName == "link")?.Attribute("href")?.Value;
            rows.Add(new CommunityAnnouncement
            {
                Id = CommunityText.Sanitize(Child(entry, "guid") ?? Child(entry, "id") ?? Guid.NewGuid().ToString("N"), 64),
                CommunityId = communityId,
                Title = title,
                Body = CommunityText.Body(Child(entry, "description") ?? Child(entry, "summary") ?? Child(entry, "content")),
                PublishedAt = ReadDate(Child(entry, "pubDate") ?? Child(entry, "updated") ?? Child(entry, "published")),
                Category = NormalizeCategory(Child(entry, "category")),
                Severity = "Info",
                Url = CommunityUrls.TryHttpUrl(link, out var uri) ? uri.AbsoluteUri : "",
                Source = CommunityText.Sanitize(source, 120),
                SourceKind = sourceKind is "seven-labs" ? "seven-labs" : "community"
            });
            if (rows.Count >= MaxItems) break;
        }
        return rows;
    }

    public static string NormalizeCategory(string? value)
    {
        var text = CommunityText.Sanitize(value, 40);
        return text.ToLowerInvariant() switch
        {
            "mod updates" or "mods" or "mod" => "Mod updates",
            "server maintenance" or "maintenance" => "Server maintenance",
            "community events" or "events" or "event" => "Community events",
            "important notices" or "important" or "emergency" => "Important notices",
            "application releases" or "release" or "releases" => "Application releases",
            _ => text.Length == 0 ? "General" : text
        };
    }

    private static string NormalizeSeverity(string? value) => CommunityText.Sanitize(value, 20).ToLowerInvariant() switch
    {
        "critical" or "emergency" => "Critical",
        "warning" or "high" => "Warning",
        _ => "Info"
    };

    private static string? Read(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False
            ? value.ToString() : null;

    private static DateTimeOffset? ReadDate(string? value) =>
        DateTimeOffset.TryParse(value, out var parsed) ? parsed : null;

    private static string? Child(XElement element, string name) =>
        element.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;
}
