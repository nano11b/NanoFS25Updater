using System.Text.Json;

namespace NanoFS25Updater.Core;

public sealed record SharedServerPackage
{
    public string Format { get; init; } = "nanofs25server";
    public int SchemaVersion { get; init; } = 1;
    public DateTimeOffset ExportedAt { get; init; } = DateTimeOffset.UtcNow;
    public string? CommunityId { get; init; }
    public string? CommunityName { get; init; }
    public SharedServerProfile? Server { get; init; }
    public IReadOnlyList<SharedServerProfile>? Servers { get; init; }
}

public sealed record SharedCommunityPackage
{
    public string Format { get; init; } = "nanofs25community";
    public int SchemaVersion { get; init; } = 1;
    public DateTimeOffset ExportedAt { get; init; } = DateTimeOffset.UtcNow;
    public CommunityProfile? Community { get; init; }
    public IReadOnlyList<SharedServerProfile>? Servers { get; init; }
}

public sealed record SharedServerProfile
{
    public string Id { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string Provider { get; init; } = "giants";
    public string BaseUrl { get; init; } = "";
    public string StatsPath { get; init; } = "/feed/dedicated-server-stats.xml";
    public string MapPath { get; init; } = "/feed/dedicated-server-stats-map.jpg";
    public string SavePath { get; init; } = "/feed/dedicated-server-savegame.html";
    public string ListingPath { get; init; } = "/mods.html";
    public string PackPath { get; init; } = "/all_mods_download";
    public bool PreferIndividual { get; init; } = true;
    public bool UseGiantsArchiveHash { get; init; } = true;
    public int StatsSeconds { get; init; } = 60;
    public int ManifestSeconds { get; init; } = 900;
    public int MapSeconds { get; init; } = 300;
    public string Group { get; init; } = "";
    public string IconKey { get; init; } = "server";
    public string? CommunityId { get; init; }
    public string? Website { get; init; }
}

public sealed record SharedImportPreview(
    string Kind,
    string Title,
    IReadOnlyList<string> Lines,
    IReadOnlyList<ServerProfile> Servers,
    CommunityProfile? Community,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> DuplicateIds);

public static class SharedProfiles
{
    public const int MaxPackageBytes = 256 * 1024;
    public const int CurrentSchema = 1;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static SharedServerProfile FromServer(ServerProfile profile, string? communityId = null, string? website = null) => new()
    {
        Id = profile.Id,
        DisplayName = profile.DisplayName,
        Provider = profile.Provider,
        BaseUrl = profile.BaseUrl.GetLeftPart(UriPartial.Authority),
        StatsPath = profile.StatsPath,
        MapPath = profile.MapPath,
        SavePath = profile.SavePath,
        ListingPath = profile.ListingPath,
        PackPath = profile.PackPath,
        PreferIndividual = profile.PreferIndividual,
        UseGiantsArchiveHash = profile.UseGiantsArchiveHash,
        StatsSeconds = profile.StatsSeconds,
        ManifestSeconds = profile.ManifestSeconds,
        MapSeconds = profile.MapSeconds,
        Group = profile.Group,
        IconKey = profile.IconKey,
        CommunityId = communityId,
        Website = CommunityUrls.TryHttpUrl(website, out var uri) ? uri.AbsoluteUri : null
    };

    public static string ExportServer(ServerProfile profile, CommunityProfile? community = null)
    {
        var package = new SharedServerPackage
        {
            CommunityId = community?.Id,
            CommunityName = community?.Name,
            Server = FromServer(profile, community?.Id, community?.Website)
        };
        return RejectSecrets(JsonSerializer.Serialize(package, Json));
    }

    public static string ExportCommunity(CommunityProfile community, IEnumerable<ServerProfile> servers)
    {
        var safe = CommunityProfiles.Normalize(community) with { LogoFileName = "", BannerFileName = "" };
        var package = new SharedCommunityPackage
        {
            Community = safe,
            Servers = servers.Select(s => FromServer(s, safe.Id, safe.Website)).ToList()
        };
        return RejectSecrets(JsonSerializer.Serialize(package, Json));
    }

    public static SharedImportPreview Preview(string json, IEnumerable<ServerProfile> existingServers, IEnumerable<CommunityProfile> existingCommunities)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new UpdaterException("The shared profile file was empty.");
        if (json.Length > MaxPackageBytes) throw new UpdaterException("The shared profile file exceeded the permitted size.");
        RejectSecretFields(json);
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        var format = document.RootElement.TryGetProperty("format", out var formatValue) ? formatValue.GetString() : null;
        if (string.Equals(format, "nanofs25community", StringComparison.OrdinalIgnoreCase))
            return PreviewCommunity(json, existingServers, existingCommunities);
        return PreviewServer(json, existingServers);
    }

    public static ServerProfile ToServerProfile(SharedServerProfile shared)
    {
        var json = JsonSerializer.Serialize(new
        {
            shared.Id,
            shared.DisplayName,
            shared.Provider,
            baseUrl = shared.BaseUrl,
            shared.StatsPath,
            shared.MapPath,
            shared.SavePath,
            shared.ListingPath,
            shared.PackPath,
            shared.PreferIndividual,
            shared.UseGiantsArchiveHash,
            shared.StatsSeconds,
            shared.ManifestSeconds,
            shared.MapSeconds,
            shared.Group,
            shared.IconKey
        });
        var profile = ProfileImport.Parse(json);
        if (!string.IsNullOrWhiteSpace(shared.Website) && !CommunityUrls.TryHttpUrl(shared.Website, out _))
            throw new UpdaterException("The shared profile website address is invalid.");
        return profile;
    }

    private static SharedImportPreview PreviewServer(string json, IEnumerable<ServerProfile> existingServers)
    {
        SharedServerPackage package;
        try { package = JsonSerializer.Deserialize<SharedServerPackage>(json, Json) ?? throw new UpdaterException("The shared profile file was empty."); }
        catch (JsonException) { throw new UpdaterException("The shared profile file is not valid JSON."); }
        ValidateHeader(package.Format, "nanofs25server", package.SchemaVersion);
        var shared = package.Servers?.ToList() ?? [];
        if (package.Server is not null) shared.Insert(0, package.Server);
        if (shared.Count == 0) throw new UpdaterException("The shared server package does not contain a server profile.");
        return BuildPreview("server", package.Server?.DisplayName ?? shared[0].DisplayName, shared, null, existingServers, []);
    }

    private static SharedImportPreview PreviewCommunity(string json, IEnumerable<ServerProfile> existingServers, IEnumerable<CommunityProfile> existingCommunities)
    {
        SharedCommunityPackage package;
        try { package = JsonSerializer.Deserialize<SharedCommunityPackage>(json, Json) ?? throw new UpdaterException("The shared community file was empty."); }
        catch (JsonException) { throw new UpdaterException("The shared community file is not valid JSON."); }
        ValidateHeader(package.Format, "nanofs25community", package.SchemaVersion);
        if (package.Community is null) throw new UpdaterException("The shared community package does not contain a community profile.");
        var community = CommunityProfiles.Normalize(package.Community);
        var warnings = new List<string>();
        if (existingCommunities.Any(c => c.Id.Equals(community.Id, StringComparison.OrdinalIgnoreCase)))
            warnings.Add($"A community named {community.Name} already uses id {community.Id}.");
        return BuildPreview("community", community.Name, package.Servers ?? [], community, existingServers, warnings);
    }

    private static SharedImportPreview BuildPreview(
        string kind,
        string title,
        IReadOnlyList<SharedServerProfile> shared,
        CommunityProfile? community,
        IEnumerable<ServerProfile> existingServers,
        List<string> warnings)
    {
        var servers = new List<ServerProfile>();
        var duplicates = new List<string>();
        var existing = existingServers.ToList();
        foreach (var item in shared.Take(20))
        {
            var profile = ToServerProfile(item);
            servers.Add(profile);
            if (existing.Any(p => p.Id.Equals(profile.Id, StringComparison.OrdinalIgnoreCase)))
                duplicates.Add(profile.Id);
        }
        var lines = new List<string>
        {
            $"Kind: {kind}",
            $"Title: {CommunityText.Sanitize(title, 80)}",
            $"Servers: {servers.Count}"
        };
        if (community is not null)
        {
            lines.Add($"Community: {community.Name}");
            if (community.Website.Length > 0) lines.Add("Website: " + community.Website);
        }
        foreach (var server in servers)
            lines.Add($"{server.DisplayName} · {server.BaseUrl.GetLeftPart(UriPartial.Authority)}");
        warnings.Add("Import does not download mods, launch the game, enable automation, or change gameSettings.xml.");
        if (duplicates.Count > 0) warnings.Add("Duplicate profile ids will be imported under a new id.");
        return new(kind, title, lines, servers, community, warnings, duplicates);
    }

    private static void ValidateHeader(string? format, string expected, int schema)
    {
        if (!string.Equals(format, expected, StringComparison.OrdinalIgnoreCase))
            throw new UpdaterException("The shared profile format is not supported.");
        if (schema is < 1 or > CurrentSchema)
            throw new UpdaterException("The shared profile schema version is not supported.");
    }

    private static string RejectSecrets(string json)
    {
        RejectSecretFields(json);
        return json;
    }

    private static void RejectSecretFields(string json)
    {
        foreach (var token in new[] { "feedCode", "password", "webhook", "token", "authorization", "modsDirectory", "gameProfile" })
        {
            if (json.Contains("\"" + token + "\"", StringComparison.OrdinalIgnoreCase))
                throw new UpdaterException("The shared profile contains a field that is not allowed.");
        }
    }
}
