using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class TransferKeysTests
{
    [Fact]
    public void ArchiveResumeKeyIsStableForSameIdentity()
    {
        var uri = new Uri("http://example.test/mods/FS25_A.zip");
        var left = TransferKeys.ForArchive(uri, "ABCDEF", 1024);
        var right = TransferKeys.ForArchive(uri, "ABCDEF", 1024);
        Assert.Equal(left, right);
        Assert.Equal(40, left.Length);
    }

    [Fact]
    public void ArchiveResumeKeyChangesWhenHashOrSizeChanges()
    {
        var uri = new Uri("http://example.test/mods/FS25_A.zip");
        var baseline = TransferKeys.ForArchive(uri, "ABCDEF", 1024);
        Assert.NotEqual(baseline, TransferKeys.ForArchive(uri, "FEDCBA", 1024));
        Assert.NotEqual(baseline, TransferKeys.ForArchive(uri, "ABCDEF", 2048));
        Assert.NotEqual(baseline, TransferKeys.ForArchive(new Uri("http://example.test/mods/FS25_B.zip"), "ABCDEF", 1024));
    }
}
