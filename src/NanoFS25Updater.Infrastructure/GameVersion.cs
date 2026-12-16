using System.Buffers.Binary;
using System.Text;
using NanoFS25Updater.Core;

namespace NanoFS25Updater.Infrastructure;

public static class GameVersion
{
    private const int MaxResourceBytes = 1024 * 1024;

    public static string? Read(string? executable)
    {
        if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable)) return null;
        try
        {
            FileSafety.RejectLinks(executable);
            var info = new FileInfo(executable);
            if (info.Length is < 64 or > 512L * 1024 * 1024) return null;
            using var stream = new FileStream(executable, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return ReadProductVersion(stream) ?? ReadFileVersion(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or UpdaterException or ArgumentException)
        {
            return null;
        }
    }

    private static string? ReadProductVersion(Stream stream) => ReadVersion(stream, product: true);
    private static string? ReadFileVersion(Stream stream) => ReadVersion(stream, product: false);

    private static string? ReadVersion(Stream stream, bool product)
    {
        stream.Position = 0;
        Span<byte> dos = stackalloc byte[64];
        if (stream.Read(dos) < 64 || dos[0] != (byte)'M' || dos[1] != (byte)'Z') return null;
        int pe = BinaryPrimitives.ReadInt32LittleEndian(dos[0x3C..]);
        if (pe < 64 || pe > stream.Length - 24) return null;
        stream.Position = pe;
        Span<byte> header = stackalloc byte[24];
        stream.ReadExactly(header);
        if (BinaryPrimitives.ReadUInt32LittleEndian(header) != 0x00004550) return null;
        ushort sections = BinaryPrimitives.ReadUInt16LittleEndian(header[6..]);
        ushort optionalSize = BinaryPrimitives.ReadUInt16LittleEndian(header[20..]);
        if (sections is 0 or > 96 || optionalSize < 2) return null;
        var optional = new byte[optionalSize];
        stream.ReadExactly(optional);
        ushort magic = BinaryPrimitives.ReadUInt16LittleEndian(optional);
        int directory = magic == 0x20B ? 112 : magic == 0x10B ? 96 : -1;
        if (directory < 0 || optional.Length < directory + 24) return null;
        uint resourceRva = BinaryPrimitives.ReadUInt32LittleEndian(optional.AsSpan(directory + 16));
        uint resourceSize = BinaryPrimitives.ReadUInt32LittleEndian(optional.AsSpan(directory + 20));
        if (resourceRva == 0 || resourceSize == 0) return null;

        var table = new (uint VirtualAddress, uint VirtualSize, uint RawPointer, uint RawSize)[sections];
        var section = new byte[40];
        for (int i = 0; i < sections; i++)
        {
            stream.ReadExactly(section);
            table[i] = (
                BinaryPrimitives.ReadUInt32LittleEndian(section.AsSpan(12)),
                BinaryPrimitives.ReadUInt32LittleEndian(section.AsSpan(8)),
                BinaryPrimitives.ReadUInt32LittleEndian(section.AsSpan(20)),
                BinaryPrimitives.ReadUInt32LittleEndian(section.AsSpan(16)));
        }

        if (!TryOffset(table, resourceRva, out long resourceOffset)) return null;
        var resource = ReadResource(stream, table, resourceOffset, resourceRva);
        return resource;
    }

    private static string? ReadResource(Stream stream, (uint VirtualAddress, uint VirtualSize, uint RawPointer, uint RawSize)[] table, long resourceOffset, uint resourceRva)
    {
        if (!TryFind(stream, resourceOffset, 0, 16, out int typeOffset, out bool typeDirectory) || !typeDirectory) return null;
        if (!TryFind(stream, resourceOffset, typeOffset, null, out int nameOffset, out bool nameDirectory) || !nameDirectory) return null;
        if (!TryFind(stream, resourceOffset, nameOffset, null, out int dataOffset, out bool dataDirectory) || dataDirectory) return null;
        stream.Position = resourceOffset + dataOffset;
        Span<byte> entry = stackalloc byte[16];
        stream.ReadExactly(entry);
        uint dataRva = BinaryPrimitives.ReadUInt32LittleEndian(entry);
        uint dataSize = BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]);
        if (dataSize is < 16 or > MaxResourceBytes || !TryOffset(table, dataRva, out long dataFile)) return null;
        var bytes = new byte[dataSize];
        stream.Position = dataFile;
        stream.ReadExactly(bytes);
        return ParseVersionResource(bytes);
    }

    private static bool TryFind(Stream stream, long resourceOffset, int directoryOffset, int? id, out int target, out bool directory)
    {
        target = 0;
        directory = false;
        stream.Position = resourceOffset + directoryOffset;
        Span<byte> header = stackalloc byte[16];
        stream.ReadExactly(header);
        int named = BinaryPrimitives.ReadUInt16LittleEndian(header[12..]);
        int ids = BinaryPrimitives.ReadUInt16LittleEndian(header[14..]);
        int count = named + ids;
        if (count is <= 0 or > 4096) return false;
        var entries = new byte[count * 8];
        stream.ReadExactly(entries);
        for (int i = 0; i < count; i++)
        {
            uint name = BinaryPrimitives.ReadUInt32LittleEndian(entries.AsSpan(i * 8));
            uint offset = BinaryPrimitives.ReadUInt32LittleEndian(entries.AsSpan(i * 8 + 4));
            if (id is { } expected)
            {
                if ((name & 0x80000000) != 0 || name != (uint)expected) continue;
            }
            else if (i == 0 || true)
            {
                // First language or name entry is sufficient for a version resource.
            }
            target = (int)(offset & 0x7FFFFFFF);
            directory = (offset & 0x80000000) != 0;
            if (id is not null || i == 0) return target > 0;
        }
        return false;
    }

    private static string? ParseVersionResource(byte[] bytes)
    {
        // Prefer the numeric fixed file info, which does not depend on a language string.
        for (int i = 0; i <= bytes.Length - 52; i += 4)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i)) != 0xFEEF04BD) continue;
            uint fileMs = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i + 8));
            uint fileLs = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i + 12));
            uint productMs = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i + 16));
            uint productLs = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i + 20));
            string product = Format(productMs, productLs);
            string file = Format(fileMs, fileLs);
            // Prefer a usable product version; fall back when PE product info is placeholder noise (e.g. 10.0.0.0).
            if (VersionTrust.IsUsable(product)) return product;
            if (VersionTrust.IsUsable(file)) return file;
            return null;
        }

        string text = Encoding.Unicode.GetString(bytes);
        const string marker = "ProductVersion";
        int at = text.IndexOf(marker, StringComparison.Ordinal);
        if (at < 0) return null;
        int start = at + marker.Length;
        while (start < text.Length && (text[start] == '\0' || char.IsWhiteSpace(text[start]))) start++;
        int end = start;
        while (end < text.Length && text[end] != '\0' && end - start < 40) end++;
        var value = text[start..end].Trim();
        return VersionTrust.IsUsable(value) ? value : null;
    }

    private static string Format(uint ms, uint ls) =>
        $"{ms >> 16}.{ms & 0xFFFF}.{ls >> 16}.{ls & 0xFFFF}";

    private static bool TryOffset((uint VirtualAddress, uint VirtualSize, uint RawPointer, uint RawSize)[] table, uint rva, out long offset)
    {
        foreach (var section in table)
        {
            uint size = Math.Max(section.VirtualSize, section.RawSize);
            if (rva < section.VirtualAddress || rva - section.VirtualAddress >= size) continue;
            offset = section.RawPointer + (rva - section.VirtualAddress);
            return offset >= 0;
        }
        offset = 0;
        return false;
    }
}
