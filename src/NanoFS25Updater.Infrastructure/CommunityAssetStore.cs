using NanoFS25Updater.Core;

namespace NanoFS25Updater.Infrastructure;

public sealed class CommunityAssetStore
{
    private readonly string _root;

    public CommunityAssetStore(string appDataDirectory)
    {
        _root = Path.Combine(Path.GetFullPath(appDataDirectory), "community", "assets");
        Directory.CreateDirectory(_root);
    }

    public string Save(string communityId, byte[] bytes, bool banner)
    {
        CommunityAssets.Validate(bytes, banner);
        var extension = CommunityAssets.DetectExtension(bytes);
        var name = CommunityProfiles.SanitizeId(communityId) + (banner ? "-banner" : "-logo") + extension;
        var path = Path.Combine(_root, name);
        FileSafety.RejectLinks(path);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllBytes(temporary, bytes);
        File.Move(temporary, path, overwrite: true);
        return name;
    }

    public string? Resolve(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || !FileSafety.IsSimpleName(fileName)) return null;
        var path = Path.Combine(_root, fileName);
        FileSafety.RejectLinks(path);
        return File.Exists(path) ? path : null;
    }
}
