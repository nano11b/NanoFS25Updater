using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class ModLibraryIndexTests
{
    [Fact]
    public void BuildMergesLocalAndRemoteByFileName()
    {
        var remote = new RemoteMod("a", "Alpha Remote", "2.0", "abc", "SHA256", "a.zip", 100);
        var local = new LocalMod("a.zip", "Alpha Local", "2.0", 100, 0, 0, "deadbeef", null, null);
        var personal = new LocalMod("solo.zip", "Solo", "1.0", 50, 0, 0, "cafe", null, null);
        var entries = ModLibraryIndex.Build([local, personal], [remote], "Farm B");
        Assert.Equal(2, entries.Count);
        var both = entries.Single(e => e.FileName == "a.zip");
        Assert.Equal("Both", both.Source);
        Assert.Equal("Verified", both.Integrity);
        Assert.Equal("Farm B", both.Association);
        var solo = entries.Single(e => e.FileName == "solo.zip");
        Assert.Equal("Local", solo.Source);
        Assert.Contains("Personal", solo.Association);
    }

    [Fact]
    public void FilterSelectsLocalOnlyAndSearch()
    {
        var entries = ModLibraryIndex.Build(
            [new LocalMod("a.zip", "Alpha", "1.0", 10, 0, 0, "aa", null, null)],
            [new RemoteMod("b", "Beta", "1.0", "bb", "SHA256", "b.zip", 20)],
            "S");
        Assert.Single(ModLibraryIndex.Filter(entries, null, "Local only"));
        Assert.Single(ModLibraryIndex.Filter(entries, "Beta", "All archives"));
        Assert.Empty(ModLibraryIndex.Filter(entries, "zzz", null));
    }

    [Fact]
    public void BuildMarksCorruptedLocalIntegrity()
    {
        var local = new LocalMod("bad.zip", "Bad", null, 10, 0, 0, null, null, ModStatus.Corrupted);
        var entry = Assert.Single(ModLibraryIndex.Build([local], null));
        Assert.Equal("Corrupted", entry.Integrity);
    }
}
