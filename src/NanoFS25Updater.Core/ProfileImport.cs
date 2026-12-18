using System.Text.Json;

namespace NanoFS25Updater.Core;

/// <summary>
/// Parses non-secret server profile exports. Feed codes and credentials are never accepted from import files.
/// </summary>
public static class ProfileImport
{
    private sealed record Draft(
        string? Id,
        string? DisplayName,
        string? Provider,
        string? BaseUrl,
        string? StatsPath,
        string? MapPath,
        string? SavePath,
        string? ListingPath,
        string? PackPath,
        bool? PreferIndividual,
        bool? UseGiantsArchiveHash,
        int? StatsSeconds,
        int? ManifestSeconds,
        int? MapSeconds,
        bool? Favorite,
        string? Group,
        string? IconKey,
        int? SortOrder);

    public static ServerProfile Parse(string json, ServerProfile? defaults = null)
    {
        defaults ??= new ServerProfile();
        Draft draft;
        try
        {
            draft = JsonSerializer.Deserialize<Draft>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            }) ?? throw new UpdaterException("The profile file was empty.");
        }
        catch (JsonException)
        {
            throw new UpdaterException("The profile file is not valid JSON.");
        }

        if (string.IsNullOrWhiteSpace(draft.BaseUrl)
            || !Uri.TryCreate(draft.BaseUrl.Trim(), UriKind.Absolute, out var baseUrl)
            || baseUrl.Scheme is not ("http" or "https")
            || !string.IsNullOrEmpty(baseUrl.UserInfo)
            || baseUrl.Query.Length != 0
            || baseUrl.Fragment.Length != 0)
            throw new UpdaterException("The profile needs an HTTP or HTTPS base address without credentials.");

        var id = string.IsNullOrWhiteSpace(draft.Id)
            ? "imported-" + Guid.NewGuid().ToString("N")[..8]
            : draft.Id.Trim();
        if (id.Equals("impulse101", StringComparison.OrdinalIgnoreCase)
            && baseUrl.GetLeftPart(UriPartial.Authority) != defaults.BaseUrl.GetLeftPart(UriPartial.Authority))
            id = "imported-" + Guid.NewGuid().ToString("N")[..8];

        return defaults with
        {
            Id = id,
            DisplayName = string.IsNullOrWhiteSpace(draft.DisplayName) ? id : draft.DisplayName.Trim(),
            Provider = string.IsNullOrWhiteSpace(draft.Provider) ? defaults.Provider : draft.Provider.Trim(),
            BaseUrl = new Uri(baseUrl.GetLeftPart(UriPartial.Authority) + "/"),
            StatsPath = string.IsNullOrWhiteSpace(draft.StatsPath) ? defaults.StatsPath : draft.StatsPath.Trim(),
            MapPath = string.IsNullOrWhiteSpace(draft.MapPath) ? defaults.MapPath : draft.MapPath.Trim(),
            SavePath = string.IsNullOrWhiteSpace(draft.SavePath) ? defaults.SavePath : draft.SavePath.Trim(),
            ListingPath = string.IsNullOrWhiteSpace(draft.ListingPath) ? defaults.ListingPath : draft.ListingPath.Trim(),
            PackPath = string.IsNullOrWhiteSpace(draft.PackPath) ? defaults.PackPath : draft.PackPath.Trim(),
            PreferIndividual = draft.PreferIndividual ?? defaults.PreferIndividual,
            UseGiantsArchiveHash = draft.UseGiantsArchiveHash ?? defaults.UseGiantsArchiveHash,
            StatsSeconds = draft.StatsSeconds ?? defaults.StatsSeconds,
            ManifestSeconds = draft.ManifestSeconds ?? defaults.ManifestSeconds,
            MapSeconds = draft.MapSeconds ?? defaults.MapSeconds,
            Favorite = draft.Favorite ?? false,
            Group = string.IsNullOrWhiteSpace(draft.Group) ? "" : draft.Group.Trim(),
            IconKey = string.IsNullOrWhiteSpace(draft.IconKey) ? "server" : draft.IconKey.Trim(),
            SortOrder = draft.SortOrder ?? 0,
            ModsDirectory = null
        };
    }
}
