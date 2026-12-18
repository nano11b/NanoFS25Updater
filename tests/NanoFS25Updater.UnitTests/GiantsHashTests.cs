using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class GiantsHashTests
{
    [Fact]
    public async Task GiantsHashIsMd5OfArchiveBytesPlusUtf8Stem()
    {
        var directory = Path.Combine(Path.GetTempPath(), "nanofs25-giants-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var zip = Path.Combine(directory, "FS25_ExampleMod.zip");
            await using (var output = File.Create(zip))
            using (var archive = new ZipArchive(output, ZipArchiveMode.Create))
            {
                var entry = archive.CreateEntry("modDesc.xml");
                await using var writer = new StreamWriter(entry.Open());
                await writer.WriteAsync("""<modDesc><multiplayer supported="true"/><version>1.0.0.0</version><title>Example</title></modDesc>""");
            }

            var bytes = await File.ReadAllBytesAsync(zip);
            using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            md5.AppendData(bytes);
            md5.AppendData(Encoding.UTF8.GetBytes("FS25_ExampleMod"));
            var expected = Convert.ToHexString(md5.GetHashAndReset());

            var inventory = new ModInventory();
            var local = await inventory.InspectAsync(zip, Path.GetFileName(zip), CancellationToken.None);
            Assert.Equal(expected, local.GiantsHash, StringComparer.OrdinalIgnoreCase);
            Assert.False(string.IsNullOrWhiteSpace(local.Sha256));
            Assert.False(string.IsNullOrWhiteSpace(local.Md5));
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
