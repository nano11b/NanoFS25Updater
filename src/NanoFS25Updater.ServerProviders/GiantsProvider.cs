using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NanoFS25Updater.Core;

namespace NanoFS25Updater.ServerProviders;

public sealed partial class GiantsProvider(ServerProfile profile, ServerHttp http, string? feedCode) : IServerProvider
{
    public ServerProfile Profile => profile;
    private string Code => string.IsNullOrWhiteSpace(feedCode)
        ? throw new UpdaterException("Enter the server feed access code in Settings or set NANOFS25_FEED_CODE.")
        : feedCode;
    public async Task<ServerSnapshot> GetSnapshotAsync(CancellationToken token)
    {
        var endpoint = profile.CommunityFeed is { } relay ? new Uri(relay, "stats.php")
            : profile.Endpoint(profile.StatsPath, ("code", Code));
        var bytes = await http.ReadAsync(endpoint, 4 * 1024 * 1024, token);
        return Parse(bytes, profile.DisplayName, profile.UseGiantsArchiveHash);
    }

    public static ServerSnapshot Parse(byte[] bytes, string defaultName, bool useGiantsHash = true)
    {
        using var stream = new MemoryStream(bytes);
        using var reader = FileSafety.Xml(stream);
        var root = XDocument.Load(reader).Root;
        if (root is null || root.Name.LocalName != "Server")
            throw new UpdaterException("The response does not contain a GIANTS server status document.");
        var game = Attribute(root, "game");
        if (game is not null && !game.Contains("Farming Simulator 25", StringComparison.OrdinalIgnoreCase))
            throw new UpdaterException("This endpoint reported a different Farming Simulator game.");
        var slots = Child(root, "Slots");
        var list = Child(root, "Mods");
        var mods = new List<RemoteMod>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var complete = list is not null;
        foreach (var element in list?.Elements() ?? [])
        {
            if (element.Name.LocalName != "Mod") continue;
            var id = Attribute(element, "name");
            if (id is null || !FileSafety.IsSimpleName(id) || !seen.Add(id))
            {
                complete = false;
                continue;
            }
            bool isDlc = id.StartsWith("pdlc_", StringComparison.OrdinalIgnoreCase);
            string? zip = isDlc ? null : Attribute(element, "filename") ??
                (id.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? id : id + ".zip");
            if (zip is not null && !FileSafety.IsModFile(zip))
            {
                complete = false;
                continue;
            }
            var algorithm = Attribute(element, "checksumAlgorithm")?.ToUpperInvariant();
            var hash = Attribute(element, "hash") ?? Attribute(element, "checksum");
            if (hash is not null && (hash.Length > 128 || !hash.All(Uri.IsHexDigit))) hash = null;
            if (algorithm == "MD5" && hash?.Length != 32 || algorithm is "SHA256" or "SHA-256" && hash?.Length != 64)
                algorithm = null;
            if (algorithm is null && hash?.Length == 32 && useGiantsHash) algorithm = "GIANTS-MD5";
            long? size = long.TryParse(Attribute(element, "size"), CultureInfo.InvariantCulture, out var n) && n > 0 && n <= 12L << 30 ? n : null;
            var title = TextNormalization.DecodeEntities(element.Value.Trim() is { Length: > 0 } raw
                ? raw[..Math.Min(raw.Length, 180)] : null);
            mods.Add(new(id, title is { Length: > 0 } ? title : id,
                Attribute(element, "version"), hash, algorithm, zip, size, IsDlc: isDlc));
        }
        if (mods.Where(mod => mod.FileName is not null).GroupBy(mod => mod.FileName, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            complete = false;
        return new(
            TextNormalization.DecodeEntities(Attribute(root, "name")) ?? defaultName,
            game,
            Attribute(root, "version"),
            TextNormalization.DecodeEntities(Attribute(root, "mapName")),
            Number(slots, "numUsed"), Number(slots, "capacity"), Attribute(root, "dayTime"), mods, complete, DateTimeOffset.UtcNow);
    }

    public async Task<DownloadCatalog> GetDownloadsAsync(CancellationToken token)
    {
        var links = new Dictionary<string, Uri>(StringComparer.OrdinalIgnoreCase);
        var pack = string.IsNullOrWhiteSpace(profile.PackPath) ? null : profile.Endpoint(profile.PackPath);
        if (!profile.PreferIndividual || string.IsNullOrWhiteSpace(profile.ListingPath)) return new(links, pack);
        try
        {
            var listing = profile.Endpoint(profile.ListingPath);
            var html = Encoding.UTF8.GetString(await http.ReadAsync(listing, 4 * 1024 * 1024, token));
            foreach (Match match in LinkPattern().Matches(html))
            {
                var href = WebUtility.HtmlDecode(match.Groups["link"].Value);
                if (!Uri.TryCreate(listing, href, out var uri) || !profile.SameOrigin(uri)
                    || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0
                    || !uri.AbsolutePath.StartsWith("/mods/", StringComparison.OrdinalIgnoreCase)) continue;
                var name = Uri.UnescapeDataString(uri.AbsolutePath["/mods/".Length..]);
                if (FileSafety.IsModFile(name)) links.TryAdd(name, uri);
            }
        }
        catch (Exception ex) when (ex is UpdaterException or IOException or RegexMatchTimeoutException)
        {
            // The active stats manifest remains usable if the public listing is disabled.
        }
        return new(links, pack);
    }

    public Task<byte[]> GetMapAsync(CancellationToken token) =>
        http.ReadAsync(profile.CommunityFeed is { } relay ? new Uri(relay, "map.php")
            : profile.Endpoint(profile.MapPath, ("code", Code), ("quality", "60"), ("size", "512")), 4 * 1024 * 1024, token);

    public async Task<SavegameSummary?> GetSavegameSummaryAsync(CancellationToken token, SavegameSection section = SavegameSection.Career)
    {
        if (profile.CommunityFeed is not null) return null;
        try
        {
            var name = section switch
            {
                SavegameSection.Vehicles => "vehicles",
                SavegameSection.Economy => "economy",
                _ => "careerSavegame"
            };
            var bytes = await http.ReadAsync(profile.Endpoint(profile.SavePath, ("code", Code), ("file", name)), 4 * 1024 * 1024, token);
            using var stream = new MemoryStream(bytes);
            using var reader = FileSafety.Xml(stream);
            var root = XDocument.Load(reader).Root;
            if (root?.Name.LocalName != name) return null;
            return section switch
            {
                SavegameSection.Vehicles => new(null, null, null, VehicleCount: root.Elements().Count(e => e.Name.LocalName == "vehicle")),
                SavegameSection.Economy => new(null, null, null, EconomyEntries: Child(root, "fillTypes")?.Elements().Count()),
                _ => new(null, null, Child(Child(root, "settings"), "mapTitle")?.Value)
            };
        }
        catch (Exception ex) when (ex is UpdaterException or IOException or System.Xml.XmlException) { return null; }
    }

    private static XElement? Child(XElement? element, string name) => element?.Elements().FirstOrDefault(e => e.Name.LocalName == name);
    private static string? Attribute(XElement? element, string name) => element?.Attribute(name)?.Value.Trim() is { Length: > 0 } value
        ? value[..Math.Min(240, value.Length)] : null;
    private static int? Number(XElement? element, string name) => int.TryParse(Attribute(element, name), CultureInfo.InvariantCulture, out int x) && x >= 0 ? x : null;
    [GeneratedRegex("""\bhref\s*=\s*["'](?<link>[^"'<>]+)["']""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex LinkPattern();
}
