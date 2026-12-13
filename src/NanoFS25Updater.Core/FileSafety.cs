using System.Text.RegularExpressions;
using System.Xml;

namespace NanoFS25Updater.Core;

public static partial class FileSafety
{
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_. -]{0,180}$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeNamePattern();
    [GeneratedRegex(@"^(?:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(?:\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DeviceName();
    public static bool IsSimpleName(string name) => SafeNamePattern().IsMatch(name) && !DeviceName().IsMatch(name)
        && !name.EndsWith('.') && !name.EndsWith(' ');
    public static bool IsModFile(string name) => IsSimpleName(name) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
    public static string Child(string directory, string name)
    {
        if (!IsSimpleName(name)) throw new UpdaterException("An unsafe filename was rejected.");
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        var combined = Path.GetFullPath(Path.Combine(root, name));
        var prefix = root + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!combined.StartsWith(prefix, comparison) || Path.GetFileName(combined) != name)
            throw new UpdaterException("An unsafe filename was rejected.");
        return combined;
    }
    public static void RejectLinks(string path)
    {
        for (string? current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(current); }
            catch (FileNotFoundException) { continue; }
            catch (DirectoryNotFoundException) { continue; }
            if (attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new UpdaterException("A symbolic link or reparse point was refused. Select the underlying location directly.");
        }
    }

    public static void RequireSpace(string directory, long needed)
    {
        var available = FreeSpace(directory);
        if (available.HasValue && available.Value < needed)
            throw new UpdaterException($"There is insufficient free space for this operation ({needed:N0} bytes needed).");
    }

    public static long? FreeSpace(string directory)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(directory))!).AvailableFreeSpace; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    public static XmlReader Xml(Stream stream, long limit = 4 * 1024 * 1024) => XmlReader.Create(stream, new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = limit,
        MaxCharactersFromEntities = 0, IgnoreComments = true
    });
}

