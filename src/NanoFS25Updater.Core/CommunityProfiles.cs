namespace NanoFS25Updater.Core;

public static class CommunityProfiles
{
    public const int MaxCommunities = 40;
    public const int MaxResources = 12;

    public static CommunityProfile Normalize(CommunityProfile? profile, bool featuredDefault = false)
    {
        profile ??= new();
        var id = SanitizeId(profile.Id);
        var name = CommunityText.Sanitize(profile.Name, 80);
        if (name.Length == 0) name = id.Length == 0 ? "Community" : id;
        var listing = profile.ListingKind is CommunityListingKinds.Featured or CommunityListingKinds.Listed
            ? profile.ListingKind : CommunityListingKinds.User;
        if (featuredDefault) listing = CommunityListingKinds.Featured;
        return profile with
        {
            Id = id.Length == 0 ? "community-" + Guid.NewGuid().ToString("N")[..8] : id,
            Name = name,
            Description = CommunityText.Sanitize(profile.Description, 600),
            Website = SafeOptionalUrl(profile.Website),
            DiscordInvite = SafeInvite(profile.DiscordInvite),
            Rules = CommunityText.Sanitize(profile.Rules, 2000),
            Contact = CommunityText.Sanitize(profile.Contact, 200),
            Resources = (profile.Resources ?? []).Select(SafeOptionalUrl).Where(u => u.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxResources).ToList(),
            ServerIds = (profile.ServerIds ?? []).Select(SanitizeId).Where(id => id.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(40).ToList(),
            ListingKind = listing,
            Featured = featuredDefault || profile.Featured || listing == CommunityListingKinds.Featured,
            AccentColor = CommunityUrls.IsAccentColor(profile.AccentColor) ? (profile.AccentColor ?? "").Trim().ToUpperInvariant() : "",
            AnnouncementFeedUrl = SafeOptionalUrl(profile.AnnouncementFeedUrl),
            EventFeedUrl = SafeOptionalUrl(profile.EventFeedUrl),
            LogoFileName = SafeAssetName(profile.LogoFileName),
            BannerFileName = SafeAssetName(profile.BannerFileName)
        };
    }

    public static IReadOnlyList<CommunityProfile> NormalizeAll(IEnumerable<CommunityProfile>? communities)
    {
        var rows = (communities ?? [])
            .Select(c => Normalize(c, featuredDefault: string.Equals(c?.Id, "impulse101", StringComparison.OrdinalIgnoreCase)))
            .GroupBy(c => c.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Take(MaxCommunities)
            .ToList();
        if (!rows.Any(c => c.Id.Equals("impulse101", StringComparison.OrdinalIgnoreCase)))
            rows.Insert(0, CommunityProfile.Impulse101);
        return rows
            .OrderByDescending(c => c.Favorite)
            .ThenByDescending(c => c.Featured)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static IReadOnlyList<CommunityProfile> Search(IEnumerable<CommunityProfile> communities, string? query)
    {
        var text = (query ?? "").Trim();
        if (text.Length == 0) return communities.ToList();
        return communities.Where(c =>
            c.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
            || c.Description.Contains(text, StringComparison.OrdinalIgnoreCase)
            || c.Id.Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public static string SanitizeId(string? value)
    {
        var id = (value ?? "").Trim().ToLowerInvariant();
        if (id.Length == 0) return "";
        var chars = id.Where(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_').Take(40).ToArray();
        return new string(chars);
    }

    private static string SafeOptionalUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        return CommunityUrls.TryHttpUrl(value, out var uri) ? uri.AbsoluteUri : "";
    }

    private static string SafeInvite(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        return CommunityUrls.IsDiscordInvite(value) ? new Uri(value.Trim()).AbsoluteUri : "";
    }

    private static string SafeAssetName(string? value)
    {
        var name = Path.GetFileName(value ?? "");
        return FileSafety.IsSimpleName(name) ? name : "";
    }
}
