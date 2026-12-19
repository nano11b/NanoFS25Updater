using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace NanoFS25Updater.Core;

public sealed record ModDescriptorInfo(
    string FileName,
    string? Title,
    string? Version,
    string? Author,
    string? Description,
    IReadOnlyList<string> Dependencies,
    bool MultiplayerSupported,
    string? Fault)
{
    public string Id => Path.GetFileNameWithoutExtension(FileName);
    public bool Valid => Fault is null && !string.IsNullOrWhiteSpace(Version);
}

/// <summary>
/// Reads declared <c>modDesc.xml</c> fields from a local ZIP. Never executes Lua or rewrites archives.
/// </summary>
public static class ModDescriptor
{
    public const int MaxDescriptorBytes = 4 * 1024 * 1024;

    public static async Task<ModDescriptorInfo> ReadAsync(string path, string fileName, CancellationToken token = default)
    {
        FileSafety.RejectLinks(path);
        var info = new FileInfo(path);
        if (!FileSafety.IsModFile(fileName) || !info.Exists || info.Length is < 22 or > ModInventory.MaxModBytes)
            return Invalid(fileName, "The archive is missing or outside the allowed size.");

        try
        {
            await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            ZipBounds.Validate(input, ModInventory.MaxEntries);
            using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
            if (archive.Entries.Count is 0 or > ModInventory.MaxEntries)
                return Invalid(fileName, "The archive entry list is empty or too large.");

            ZipArchiveEntry? descriptor = null;
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in archive.Entries)
            {
                token.ThrowIfCancellationRequested();
                if (!ModInventory.SafeEntry(entry) || !paths.Add(entry.FullName.Replace('\\', '/').TrimEnd('/')))
                    return Invalid(fileName, "The archive contains an unsafe or duplicate path.");
                if (entry.FullName.Equals("modDesc.xml", StringComparison.OrdinalIgnoreCase)) descriptor = entry;
            }
            if (descriptor is null || descriptor.Length > MaxDescriptorBytes)
                return Invalid(fileName, "modDesc.xml is missing or larger than 4 MiB.");

            using var xml = FileSafety.Xml(descriptor.Open(), MaxDescriptorBytes);
            var root = XDocument.Load(xml).Root;
            if (root?.Name.LocalName != "modDesc")
                return Invalid(fileName, "The descriptor root is not modDesc.");

            var version = root.Element("version")?.Value.Trim();
            if (string.IsNullOrWhiteSpace(version))
                return Invalid(fileName, "modDesc.xml does not declare a version.");

            var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            var title = Localized(root.Element("title"), language);
            var description = Localized(root.Element("description"), language);
            var author = root.Element("author")?.Value.Trim();
            bool multiplayer = !bool.TryParse(root.Element("multiplayer")?.Attribute("supported")?.Value, out var mp) || mp;
            return new(fileName, EmptyToNull(title), version, EmptyToNull(author), EmptyToNull(description),
                ReadDependencies(root), multiplayer, null);
        }
        catch (InvalidDataException)
        {
            return Invalid(fileName, "The ZIP directory could not be read.");
        }
        catch (System.Xml.XmlException)
        {
            return Invalid(fileName, "modDesc.xml is not well-formed XML.");
        }
        catch (NotSupportedException)
        {
            return Invalid(fileName, "The archive uses an unsupported ZIP feature.");
        }
        catch (IOException)
        {
            return Invalid(fileName, "The archive could not be read.");
        }
    }

    public static IReadOnlyList<string> ReadDependencies(XElement root)
    {
        var names = new List<string>();
        foreach (var container in root.Elements().Where(e => e.Name.LocalName is "dependencies" or "dependentMods"))
        {
            foreach (var item in container.Elements())
            {
                var name = item.Attribute("modName")?.Value ?? item.Attribute("name")?.Value ?? item.Value;
                name = (name ?? "").Trim();
                if (name.Length is > 0 and <= 180 && FileSafety.IsSimpleName(name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? name : name + ".zip"))
                    names.Add(name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(name) : name);
            }
        }
        return names.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static string? Localized(XElement? element, string language)
    {
        if (element is null) return null;
        var value = element.Element(language)?.Value ?? element.Element("en")?.Value
            ?? element.Elements().FirstOrDefault()?.Value ?? element.Value;
        return value?.Trim();
    }

    private static ModDescriptorInfo Invalid(string fileName, string fault) =>
        new(fileName, null, null, null, null, [], true, fault);

    private static string? EmptyToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
