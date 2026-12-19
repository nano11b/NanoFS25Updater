using NanoFS25Updater.Core;

namespace NanoFS25Updater.Infrastructure;

public sealed class CommunityStore
{
    private readonly string _root;
    private readonly string _path;

    public CommunityStore(string appDataDirectory)
    {
        _root = Path.Combine(Path.GetFullPath(appDataDirectory), "community");
        Directory.CreateDirectory(_root);
        _path = Path.Combine(_root, "communities.json");
    }

    public string DirectoryPath => _root;

    public async Task<CommunityDocument> LoadAsync(CancellationToken token = default)
    {
        var document = await JsonFile.ReadAsync<CommunityDocument>(_path, token);
        var communities = CommunityProfiles.NormalizeAll(document?.Communities);
        var active = document?.ActiveCommunityId;
        if (string.IsNullOrWhiteSpace(active) || !communities.Any(c => c.Id.Equals(active, StringComparison.OrdinalIgnoreCase)))
            active = communities.FirstOrDefault(c => c.Featured)?.Id ?? communities[0].Id;
        return new(communities, active);
    }

    public Task SaveAsync(CommunityDocument document, CancellationToken token = default)
    {
        var communities = CommunityProfiles.NormalizeAll(document.Communities);
        var active = communities.Any(c => c.Id.Equals(document.ActiveCommunityId, StringComparison.OrdinalIgnoreCase))
            ? document.ActiveCommunityId : communities[0].Id;
        return JsonFile.WriteAsync(_path, new CommunityDocument(communities, active), token);
    }
}

public sealed class AnnouncementStore
{
    private readonly string _root;

    public AnnouncementStore(string appDataDirectory)
    {
        _root = Path.Combine(Path.GetFullPath(appDataDirectory), "community", "announcements");
        Directory.CreateDirectory(_root);
    }

    public string PathFor(string communityId) =>
        Path.Combine(_root, CommunityProfiles.SanitizeId(communityId) + ".json");

    public async Task<AnnouncementCacheDocument?> ReadAsync(string communityId, CancellationToken token = default) =>
        await JsonFile.ReadAsync<AnnouncementCacheDocument>(PathFor(communityId), token);

    public Task WriteAsync(AnnouncementCacheDocument document, CancellationToken token = default) =>
        JsonFile.WriteAsync(PathFor(document.CommunityId), document, token);
}

public sealed class CommunityEventStore
{
    private readonly string _path;

    public CommunityEventStore(string appDataDirectory)
    {
        var root = Path.Combine(Path.GetFullPath(appDataDirectory), "community");
        Directory.CreateDirectory(root);
        _path = Path.Combine(root, "events.json");
    }

    public async Task<IReadOnlyList<CommunityEvent>> LoadAsync(CancellationToken token = default)
    {
        var document = await JsonFile.ReadAsync<EventDocument>(_path, token);
        return (document?.Events ?? []).Select(CommunityEvents.Normalize).Where(e => e.Name.Length > 0).ToList();
    }

    public Task SaveAsync(IEnumerable<CommunityEvent> events, CancellationToken token = default) =>
        JsonFile.WriteAsync(_path, new EventDocument(events.Select(CommunityEvents.Normalize).ToList()), token);
}

public sealed class DiscordDeliveryStore
{
    private readonly string _path;
    private const int MaxEntries = 80;

    public DiscordDeliveryStore(string appDataDirectory)
    {
        var root = Path.Combine(Path.GetFullPath(appDataDirectory), "community");
        Directory.CreateDirectory(root);
        _path = Path.Combine(root, "discord-delivery.json");
    }

    public async Task<IReadOnlyList<DiscordDeliveryRecord>> ReadAsync(CancellationToken token = default) =>
        await JsonFile.ReadAsync<List<DiscordDeliveryRecord>>(_path, token) ?? [];

    public async Task AppendAsync(DiscordDeliveryRecord record, CancellationToken token = default)
    {
        var rows = (await ReadAsync(token)).Append(record).TakeLast(MaxEntries).ToList();
        await JsonFile.WriteAsync(_path, rows, token);
    }
}
