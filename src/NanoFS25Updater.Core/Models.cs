using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NanoFS25Updater.Core;

public sealed record ServerProfile
{
    public string Id { get; init; } = "impulse101";
    public string DisplayName { get; init; } = "Impulse101 - NYC";
    private static readonly Uri ImpulseModOrigin = new("http://89.117.78.76:8200");
    private static readonly Uri ImpulsePublicFeed = new("https://impulse101.cc/api/fs25/");
    private const string DirectStatsPath = "/feed/dedicated-server-stats.xml";
    private const string DirectMapPath = "/feed/dedicated-server-stats-map.jpg";
    public Uri BaseUrl { get; init; } = ImpulseModOrigin;
    public string Provider { get; init; } = "giants";
    public string StatsPath { get; init; } = DirectStatsPath;
    public string MapPath { get; init; } = DirectMapPath;
    public string SavePath { get; init; } = "/feed/dedicated-server-savegame.html";
    public string ListingPath { get; init; } = "/mods.html";
    public string PackPath { get; init; } = "/all_mods_download";
    public string? ModsDirectory { get; init; }
    public bool UseGiantsArchiveHash { get; init; } = true;
    public bool PreferIndividual { get; init; } = true;
    public int StatsSeconds { get; init; } = 60;
    public int MapSeconds { get; init; } = 300;
    public int ManifestSeconds { get; init; } = 900;
    /// <summary>Favorite for Servers browser filters. Default false for upgraded profiles.</summary>
    public bool Favorite { get; init; }
    /// <summary>Optional organizational group label (empty = ungrouped).</summary>
    public string Group { get; init; } = "";
    /// <summary>Manual sort key; lower values appear first. Normalized to a dense order when saving.</summary>
    public int SortOrder { get; init; }
    /// <summary>Built-in icon key (e.g. server, farm, star). Custom uploads deferred.</summary>
    public string IconKey { get; init; } = "server";
    /// <summary>UTC timestamp of last successful activation or connection check.</summary>
    public DateTimeOffset? LastAccessedAt { get; init; }
    [JsonIgnore]
    public Uri? CommunityFeed =>
        Id == "impulse101" && string.Equals(Provider, "giants", StringComparison.OrdinalIgnoreCase)
        && BaseUrl == ImpulseModOrigin && StatsPath == DirectStatsPath && MapPath == DirectMapPath
            ? ImpulsePublicFeed : null;

    public Uri Endpoint(string path, params (string Key, string Value)[] query)
    {
        if (BaseUrl.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(BaseUrl.UserInfo)
            || BaseUrl.Query.Length != 0 || BaseUrl.Fragment.Length != 0
            || !Uri.TryCreate(BaseUrl, path, out var uri) || !SameOrigin(uri)
            || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new UpdaterException("The server address or endpoint path is invalid.");
        return new UriBuilder(uri)
        {
            Query = string.Join("&", query.Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}"))
        }.Uri;
    }

    public bool SameOrigin(Uri uri) => uri.Scheme == BaseUrl.Scheme && uri.IdnHost == BaseUrl.IdnHost && uri.Port == BaseUrl.Port;
}

public record RemoteMod(string Id, string Title, string? Version, string? ServerHash, string? Algorithm = null,
    string? FileName = null, long? Size = null, Uri? Download = null, bool IsDlc = false,
    IReadOnlyList<string>? Dependencies = null);
public record ServerSnapshot(string Name, string? Game, string? Version, string? Map, int? Players, int? Slots,
    string? DayTime, IReadOnlyList<RemoteMod> Mods, bool ManifestAvailable, DateTimeOffset CheckedAt)
{
    public string Fingerprint => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
        Mods.OrderBy(m => m.Id, StringComparer.OrdinalIgnoreCase)
            .Select(m => new { m.Id, m.Version, m.ServerHash, m.Algorithm, m.FileName, m.IsDlc }))));
}

public sealed record ServerCapabilities(bool PublicListing, int IndividualDownloads, bool HasPackEndpoint);
public sealed record DownloadCatalog(IReadOnlyDictionary<string, Uri> Individuals, Uri? Pack)
{
    public ServerCapabilities Capabilities => new(Individuals.Count > 0, Individuals.Count, Pack is not null);
}
public enum SavegameSection { Career, Vehicles, Economy }
public sealed record SavegameSummary(int? CurrentPeriod, int? CurrentDay, string? MapTitle,
    int? VehicleCount = null, int? EconomyEntries = null);
public interface IServerProvider
{
    ServerProfile Profile { get; }
    Task<ServerSnapshot> GetSnapshotAsync(CancellationToken token);
    Task<DownloadCatalog> GetDownloadsAsync(CancellationToken token);
    Task<byte[]> GetMapAsync(CancellationToken token);
    Task<SavegameSummary?> GetSavegameSummaryAsync(CancellationToken token, SavegameSection section = SavegameSection.Career);
}

public enum ModStatus
{
    UpToDate, Missing, Outdated, VersionMismatch, ChecksumMismatch, Corrupted, InvalidArchive,
    DownloadPending, Downloading, Installing, VerificationFailed, NoLongerRequired, Personal, UnableToVerify,
    PlatformDlc
}
public sealed record LocalMod(string FileName, string? Title, string? Version, long Size, long ModifiedTicks,
    long CreatedTicks, string? Sha256, string? Md5, ModStatus? Fault, bool Multiplayer = true, string? GiantsHash = null);
public sealed record ModComparison(RemoteMod? Remote, LocalMod? Local, ModStatus Status, bool SourceMatched = false)
{
    public string FileName => Remote?.FileName ?? Local?.FileName ?? Remote?.Id ?? "";
    public string Name => Remote?.Title ?? Local?.Title ?? FileName;
    public string? LocalVersion => Local?.Version;
    public string? ServerVersion => Remote?.Version;
    public long? Size => Remote?.Size ?? Local?.Size;
    public string SizeLabel => ByteFormatter.Format(Size);
    public string State => Status switch
    {
        ModStatus.UpToDate => "Up to date",
        ModStatus.VersionMismatch => "Version mismatch",
        ModStatus.ChecksumMismatch => "Checksum mismatch",
        ModStatus.InvalidArchive => "Invalid archive",
        ModStatus.NoLongerRequired => "No longer required",
        ModStatus.UnableToVerify => "Unable to verify",
        ModStatus.PlatformDlc => "Platform DLC",
        _ => Status.ToString()
    };
    public bool CanArchive => Remote is null && Local is not null;
    public bool NeedsDownload => Remote is { IsDlc: false, FileName: not null } && (Status != ModStatus.UpToDate && (Status != ModStatus.UnableToVerify || !SourceMatched));
    public bool NeedsAttention => NeedsDownload
        || Status is ModStatus.PlatformDlc or ModStatus.UnableToVerify or ModStatus.Corrupted or ModStatus.InvalidArchive
            or ModStatus.ChecksumMismatch or ModStatus.VersionMismatch or ModStatus.Outdated or ModStatus.Missing;
    public string Detail => Status switch
    {
        ModStatus.UpToDate => "Local archive matches the server version and checksum.",
        ModStatus.Missing => "This required ZIP is not present in the mods folder.",
        ModStatus.Outdated => "A newer server version is published for this mod.",
        ModStatus.VersionMismatch => "Local and server version strings disagree.",
        ModStatus.ChecksumMismatch => "The archive version may match, but the checksum does not.",
        ModStatus.Corrupted => "The ZIP failed CRC or structure checks.",
        ModStatus.InvalidArchive => "The archive is not a usable FS25 mod ZIP.",
        ModStatus.UnableToVerify => "Not enough trusted metadata to confirm compatibility.",
        ModStatus.PlatformDlc => "Install this DLC through Steam, Xbox, or the Microsoft Store.",
        ModStatus.NoLongerRequired => "The server no longer lists this archive as required.",
        ModStatus.Personal => "This ZIP is unrelated to the active server list.",
        _ => State
    };
}

public sealed record PlatformMod(string Version, string Hash);
public sealed record ManagedMod(string Sha256, string? ServerHash, string? RemoteVersion,
    bool SourceVerified, DateTimeOffset InstalledAt);
public sealed record SyncPlan(ServerSnapshot Server, IReadOnlyList<ModComparison> Mods)
{
    public bool Ready => Server.ManifestAvailable && Mods.Where(m => m.Remote is not null).All(m => m.Status == ModStatus.UpToDate);
    public int Required => Server.Mods.Count(m => !m.IsDlc);
    public int Compatible => Mods.Count(m => m.Remote is { IsDlc: false } && m.Status == ModStatus.UpToDate);
    public long? PendingBytes => Mods.Where(m => m.NeedsDownload).All(m => m.Remote!.Size.HasValue)
        ? Mods.Where(m => m.NeedsDownload).Sum(m => m.Remote!.Size!.Value) : null;
}
public sealed record TransferProgress(string Name, string Stage, long Bytes = 0, long? Total = null,
    double Speed = 0, int Finished = 0, int Count = 0)
{
    public TimeSpan? Remaining => Speed > 0 && Total is { } total && total >= Bytes
        ? TimeSpan.FromSeconds(Math.Min((total - Bytes) / Speed, TimeSpan.MaxValue.TotalSeconds / 2)) : null;
}
public sealed record DownloadOptions(
    int Concurrency = 2,
    int LimitKiBPerSecond = 0,
    bool CachePack = true,
    bool AdaptiveConcurrency = false,
    int MinConcurrency = 1,
    int MaxConcurrency = 6,
    int RetryAttempts = 3);
public sealed record SyncResult(
    SyncPlan Plan,
    int Installed,
    bool ServerChanged,
    IReadOnlyList<string>? FailedDownloads = null,
    bool UsedPackFallback = false);

/// <summary>
/// Controls whether an incomplete individual download set may fall back to the complete pack.
/// </summary>
public enum PackFallbackMode
{
    /// <summary>Always use the pack when individuals remain (CLI default).</summary>
    Allow,
    /// <summary>Never download the pack; fail with the list of missing archives.</summary>
    Deny,
    /// <summary>Ask via callback before downloading the pack.</summary>
    Confirm
}
public sealed class UpdaterException(string message) : Exception(message);

