namespace NanoFS25Updater.Core;

public static class CommunityAssets
{
    public const int MaxLogoBytes = 256 * 1024;
    public const int MaxBannerBytes = 512 * 1024;

    public static string DetectExtension(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return ".png";
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return ".jpg";
        if (bytes.Length >= 6 && bytes[0] == (byte)'G' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F')
            return ".gif";
        if (bytes.Length >= 12 && bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F'
            && bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P')
            return ".webp";
        throw new UpdaterException("Community images must be PNG, JPEG, GIF, or WebP.");
    }

    public static void Validate(ReadOnlySpan<byte> bytes, bool banner)
    {
        var limit = banner ? MaxBannerBytes : MaxLogoBytes;
        if (bytes.Length == 0 || bytes.Length > limit)
            throw new UpdaterException($"Community images must be between 1 byte and {limit / 1024} KiB.");
        _ = DetectExtension(bytes);
    }
}

public static class CommunityDirectory
{
    public static IReadOnlyList<DirectoryEntry> Build(
        IEnumerable<ServerProfile> servers,
        IEnumerable<CommunityProfile> communities,
        IReadOnlyDictionary<string, ServerSnapshot>? snapshots = null)
    {
        var communityList = communities.Select(c => CommunityProfiles.Normalize(c)).ToList();
        var rows = new List<DirectoryEntry>();
        foreach (var server in servers)
        {
            var community = communityList.FirstOrDefault(c => c.ServerIds.Contains(server.Id, StringComparer.OrdinalIgnoreCase));
            snapshots ??= new Dictionary<string, ServerSnapshot>(StringComparer.OrdinalIgnoreCase);
            snapshots.TryGetValue(server.Id, out var snapshot);
            var kind = community?.ListingKind ?? CommunityListingKinds.User;
            if (community?.Featured == true) kind = CommunityListingKinds.Featured;
            rows.Add(new DirectoryEntry
            {
                Id = server.Id,
                ServerName = server.DisplayName,
                CommunityName = community?.Name ?? "",
                Description = community?.Description ?? "",
                ListingKind = kind,
                Availability = snapshot is null ? null : "Observed",
                Map = snapshot?.Map,
                Capacity = snapshot?.Slots,
                GameVersion = snapshot?.Version,
                Website = community?.Website ?? "",
                ProfileId = server.Id
            });
        }
        return rows
            .OrderBy(r => r.ListingKind == CommunityListingKinds.Featured ? 0 : r.ListingKind == CommunityListingKinds.Listed ? 1 : 2)
            .ThenBy(r => r.ServerName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static IReadOnlyList<DirectoryEntry> Search(IEnumerable<DirectoryEntry> entries, string? query)
    {
        var text = (query ?? "").Trim();
        if (text.Length == 0) return entries.ToList();
        return entries.Where(e =>
            e.ServerName.Contains(text, StringComparison.OrdinalIgnoreCase)
            || e.CommunityName.Contains(text, StringComparison.OrdinalIgnoreCase)
            || (e.Map?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
    }
}

public sealed record MultiplayerPrepSummary(
    string Headline,
    IReadOnlyList<string> Lines,
    bool Ready);

public static class MultiplayerPreparation
{
    public static MultiplayerPrepSummary Build(
        string serverName,
        string connection,
        ServerSnapshot? snapshot,
        SyncPlan? plan,
        string? gameVersionNote,
        CommunityProfile? community)
    {
        var lines = new List<string>
        {
            "Server: " + serverName,
            "Availability: " + (string.IsNullOrWhiteSpace(connection) ? "Unchecked" : connection)
        };
        if (snapshot is not null)
        {
            lines.Add("Map: " + (snapshot.Map ?? "Unknown"));
            lines.Add($"Players: {snapshot.Players?.ToString() ?? "?"} / {snapshot.Slots?.ToString() ?? "?"}");
            lines.Add("Game version: " + (snapshot.Version ?? "Unknown"));
            lines.Add($"Required entries: {snapshot.Mods.Count}");
        }
        else lines.Add("Current map and required mods are unavailable until a live check succeeds.");
        if (plan is not null)
        {
            lines.Add(plan.Ready ? "Local mods match the last verified list." : "Synchronization is still required.");
            lines.Add("Estimated remaining download: " + ByteFormatter.Format(plan.PendingBytes));
        }
        if (!string.IsNullOrWhiteSpace(gameVersionNote)) lines.Add(gameVersionNote);
        if (community is not null)
        {
            lines.Add("Community: " + community.Name);
            if (community.Website.Length > 0) lines.Add("Community website is available to open.");
            if (community.DiscordInvite.Length > 0) lines.Add("A Discord invitation is configured and opens only when you choose it.");
        }
        lines.Add("Join from Farming Simulator 25 using Multiplayer → Join Game. This updater does not join multiplayer automatically.");
        var ready = plan?.Ready == true && snapshot is not null;
        return new(ready ? "Ready to prepare Farming Simulator 25" : "Preparation is incomplete", lines, ready);
    }
}

public static class ModChangeSummary
{
    public static string Build(string serverName, ManifestComparison comparison)
    {
        var builder = new System.Text.StringBuilder();
        builder.AppendLine(CommunityText.Sanitize(serverName, 80) + " observed manifest changes");
        builder.AppendLine(comparison.Summary);
        builder.AppendLine($"Added {comparison.Added}, updated {comparison.Updated}, removed {comparison.Removed}, checksum changes {comparison.ChecksumChanges}.");
        if (comparison.EstimatedDownloadBytes is { } bytes)
            builder.AppendLine("Estimated download size: " + ByteFormatter.Format(bytes));
        foreach (var delta in comparison.Deltas.Take(40))
        {
            builder.Append("- ");
            builder.Append(delta.Change);
            builder.Append(": ");
            builder.Append(delta.FileName);
            if (!string.IsNullOrWhiteSpace(delta.CurrentVersion)) builder.Append(" " + delta.CurrentVersion);
            builder.AppendLine();
        }
        builder.AppendLine("These lines report observed server-list changes. They are not official mod changelogs.");
        return string.Join(Environment.NewLine, builder.ToString().ReplaceLineEndings("\n").Split('\n').Select(ActivityExport.Sanitize));
    }
}
