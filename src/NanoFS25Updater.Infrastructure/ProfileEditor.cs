using System.Xml.Linq;
using NanoFS25Updater.Core;

namespace NanoFS25Updater.Infrastructure;

public sealed class ProfileEditor(Func<bool>? isGameRunning = null)
{
    public string BackupPath(string file) => file + ".nano-backup";

    public void Apply(GameProfile profile, string? selected)
    {
        RequireIdle();
        var config = profile.SettingsFile;
        FileSafety.RejectLinks(config);
        if (selected is not null)
        {
            var target = GameDiscovery.InspectMods(profile.Directory, profile.SettingsFile, selected, true, true);
            if (target.Error is not null) throw new UpdaterException(target.Error);
            selected = target.ModsDirectory;
        }
        var document = Read(config);
        var root = document.Root!;
        var node = root.Elements().SingleOrDefault(e => e.Name.LocalName == "modsDirectoryOverride");
        if (node is null)
        {
            node = new XElement(root.Name.Namespace + "modsDirectoryOverride");
            root.Add(node);
        }
        node.SetAttributeValue("active", selected is not null ? "true" : "false");
        if (selected is not null) node.SetAttributeValue("directory", selected);
        var staging = config + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                document.Save(output, SaveOptions.DisableFormatting);
                output.Flush(flushToDisk: true);
            }
            var expected = Read(staging).Root!.Elements().Single(e => e.Name.LocalName == "modsDirectoryOverride");
            if (expected.Attribute("active")?.Value != (selected is not null ? "true" : "false") ||
                selected is not null && expected.Attribute("directory")?.Value != selected)
                throw new UpdaterException("The staged game configuration could not be validated.");
            Replace(config, staging);
            var saved = Read(config).Root!.Elements().Single(e => e.Name.LocalName == "modsDirectoryOverride");
            if (!XNode.DeepEquals(expected, saved))
            {
                Restore(profile);
                throw new UpdaterException("The saved configuration could not be verified. The backup was restored.");
            }
        }
        finally { File.Delete(staging); }
    }

    public void Restore(GameProfile profile)
    {
        RequireIdle();
        var file = profile.SettingsFile;
        var backup = BackupPath(file);
        FileSafety.RejectLinks(backup);
        Read(backup);
        var staging = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.Copy(backup, staging);
            Replace(file, staging);
            Read(file);
        }
        finally { File.Delete(staging); }
    }

    private void Replace(string config, string staging)
    {
        RequireIdle();
        FileSafety.RejectLinks(config);
        var backup = BackupPath(config);
        FileSafety.RejectLinks(backup);
        var rollback = backup + "." + DateTime.UtcNow.Ticks;
        File.Replace(staging, config, rollback);
        File.Move(rollback, backup, overwrite: true);
    }

    private static XDocument Read(string path)
    {
        using var source = File.OpenRead(path);
        using var reader = System.Xml.XmlReader.Create(source, new System.Xml.XmlReaderSettings
        {
            DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4 * 1024 * 1024
        });
        var xml = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        if (xml.Root?.Name.LocalName != "gameSettings") throw new UpdaterException("This is not an FS25 game settings document.");
        return xml;
    }

    private void RequireIdle()
    {
        if ((isGameRunning ?? GameDiscovery.IsRunning)()) throw new UpdaterException("Close Farming Simulator 25 before editing the game settings.");
    }
}
