namespace NanoFS25Updater.Core;

/// <summary>
/// Filters PE/product version noise that is not a trustworthy FS25 install version.
/// </summary>
public static class VersionTrust
{
    public static bool IsUsable(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return false;
        var text = version.Trim();
        return text is not ("0.0.0.0" or "10.0.0.0");
    }
}
