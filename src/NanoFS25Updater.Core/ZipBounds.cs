using System.Buffers.Binary;

namespace NanoFS25Updater.Core;

internal static class ZipBounds
{
    // Locate and bound the central directory before ZipArchive builds its entry list.
    public static void Validate(Stream stream, int entryLimit)
    {
        if (stream.Length < 22) throw new InvalidDataException("Missing ZIP directory.");
        var tail = new byte[(int)Math.Min(stream.Length, ushort.MaxValue + 22)];
        stream.Position = stream.Length - tail.Length;
        stream.ReadExactly(tail);
        for (int index = tail.Length - 22; index >= 0; index--)
        {
            var end = tail.AsSpan(index);
            if (U32(end) != 0x06054b50 || U16(end[20..]) != end.Length - 22) continue;
            if (U16(end[4..]) != 0 || U16(end[6..]) != 0 || U16(end[8..]) != U16(end[10..]))
                throw new InvalidDataException("Split ZIP archives are unsupported.");
            ulong count = U16(end[10..]);
            ulong size = U32(end[12..]);
            ulong offset = U32(end[16..]);
            long endPosition = stream.Length - tail.Length + index;
            if (count == ushort.MaxValue || size == uint.MaxValue || offset == uint.MaxValue)
            {
                if (endPosition < 20) throw new InvalidDataException("Missing ZIP64 locator.");
                Span<byte> locator = stackalloc byte[20];
                stream.Position = endPosition - 20;
                stream.ReadExactly(locator);
                var location = U64(locator[8..]);
                if (U32(locator) != 0x07064b50 || U32(locator[4..]) != 0 || U32(locator[16..]) != 1
                    || endPosition < 76 || location > (ulong)(endPosition - 76))
                    throw new InvalidDataException("Invalid ZIP64 locator.");
                Span<byte> record = stackalloc byte[56];
                stream.Position = (long)location;
                stream.ReadExactly(record);
                if (U32(record) != 0x06064b50 || U32(record[16..]) != 0 || U32(record[20..]) != 0
                    || U64(record[24..]) != U64(record[32..]))
                    throw new InvalidDataException("Invalid ZIP64 directory.");
                count = U64(record[32..]);
                size = U64(record[40..]);
                offset = U64(record[48..]);
                endPosition = (long)location;
            }
            if (count > (ulong)entryLimit || size > 32 * 1024 * 1024 || size < count * 46
                || offset > (ulong)endPosition || size > (ulong)endPosition - offset)
                throw new InvalidDataException("ZIP central directory exceeds supported limits.");
            stream.Position = 0;
            return;
        }
        throw new InvalidDataException("Missing ZIP end record.");
    }

    private static ushort U16(ReadOnlySpan<byte> value) => BinaryPrimitives.ReadUInt16LittleEndian(value);
    private static uint U32(ReadOnlySpan<byte> value) => BinaryPrimitives.ReadUInt32LittleEndian(value);
    private static ulong U64(ReadOnlySpan<byte> value) => BinaryPrimitives.ReadUInt64LittleEndian(value);
}
