using System.IO.Compression;
using System.Security.Cryptography;

namespace NanoFS25Updater.Core;

public sealed record InspectorFinding(string Severity, string Title, string Detail, string Recommendation);

public sealed record ModInspection(
    string Path,
    string FileName,
    long Size,
    string? Sha256,
    string? GiantsHash,
    ModDescriptorInfo Descriptor,
    int EntryCount,
    IReadOnlyList<string> LuaFiles,
    IReadOnlyList<InspectorFinding> Findings)
{
    public string SizeLabel => ByteFormatter.Format(Size);
}

/// <summary>
/// Read-only inspection of a user-selected local ZIP. Does not extract, execute, or rewrite archives.
/// </summary>
public static class ModInspector
{
    public static async Task<ModInspection> InspectAsync(string path, CancellationToken token = default)
    {
        FileSafety.RejectLinks(path);
        var full = Path.GetFullPath(path);
        var name = Path.GetFileName(full);
        var info = new FileInfo(full);
        if (!info.Exists) throw new UpdaterException("Select an existing local ZIP archive.");
        if (!FileSafety.IsModFile(name)) throw new UpdaterException("Mod Inspector only opens simple .zip filenames.");

        var descriptor = await ModDescriptor.ReadAsync(full, name, token);
        var inventory = await new ModInventory().InspectAsync(full, name, token);
        var findings = new List<InspectorFinding>();
        var lua = new List<string>();
        int entries = 0;

        try
        {
            await using var input = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            ZipBounds.Validate(input, ModInventory.MaxEntries);
            using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
            entries = archive.Entries.Count;
            foreach (var entry in archive.Entries)
            {
                token.ThrowIfCancellationRequested();
                if (entry.FullName.EndsWith(".lua", StringComparison.OrdinalIgnoreCase))
                    lua.Add(entry.FullName.Replace('\\', '/'));
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            findings.Add(new(HealthStatuses.RequiresAttention, "Archive could not be listed",
                "The ZIP directory failed validation.", "Replace the archive. The inspector does not repair ZIPs."));
        }

        if (inventory.Fault is not null)
            findings.Add(new(HealthStatuses.RequiresAttention, "Inventory rejected the archive",
                inventory.Fault.ToString()!, "Use a valid FS25 mod ZIP with a readable modDesc.xml."));
        if (descriptor.Fault is not null)
            findings.Add(new(HealthStatuses.RequiresAttention, "Descriptor problem", descriptor.Fault,
                "Correct the descriptor in a new archive. The inspector does not edit files."));
        if (lua.Count > 0)
            findings.Add(new(HealthStatuses.Unknown, "Lua scripts are present",
                $"{lua.Count} .lua file(s) are listed. They were not opened or executed.",
                "Review scripts yourself if you maintain this archive."));
        if (findings.Count == 0)
            findings.Add(new(HealthStatuses.Healthy, "No inspector problems",
                "The archive opened, the descriptor was readable, and checksums were calculated.",
                "This is not a guarantee of gameplay compatibility."));

        return new(full, name, info.Length, inventory.Sha256, inventory.GiantsHash, descriptor, entries, lua, findings);
    }

    public static async Task<string> Sha256Async(string path, CancellationToken token = default)
    {
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, true);
        var hash = await SHA256.HashDataAsync(input, token);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
