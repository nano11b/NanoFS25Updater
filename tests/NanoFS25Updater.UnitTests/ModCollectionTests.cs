using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class ModCollectionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "nanofs25-collections-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
        catch (IOException) { }
    }

    [Fact]
    public async Task StoreRoundTripsCollections()
    {
        Directory.CreateDirectory(_root);
        var store = new ModCollectionStore(_root);
        var created = ModCollectionStore.Create("EU farms", ["FS25_A.zip", "bad.txt", "FS25_B.zip"]);
        await store.SaveAsync([created]);
        var loaded = await store.LoadAsync();
        var one = Assert.Single(loaded);
        Assert.Equal("EU farms", one.Name);
        Assert.Equal(["FS25_A.zip", "FS25_B.zip"], one.FileNames);
        Assert.True(File.Exists(store.FilePath));
    }

    [Fact]
    public void ExportImportPreservesMembers()
    {
        var original = ModCollectionStore.Create("Pack", ["FS25_Map.zip"], "notes");
        var json = ModCollectionStore.Export(original);
        var imported = ModCollectionStore.Import(json);
        Assert.Equal(original.Name, imported.Name);
        Assert.Equal(original.FileNames, imported.FileNames);
        Assert.Equal("notes", imported.Notes);
    }

    [Fact]
    public void CompatibilityReportsMissingAndAttention()
    {
        var collection = ModCollectionStore.Create("Check", ["good.zip", "missing.zip", "bad.zip"]);
        var library = new[]
        {
            new ModLibraryEntry("good", "Good", "1.0", "good.zip", "Local", "Verified", "Personal", "1 KB", "aa"),
            new ModLibraryEntry("bad", "Bad", null, "bad.zip", "Local", "Corrupted", "Personal", "1 KB", null)
        };
        var compat = ModCollectionStore.Compatibility(collection, library);
        Assert.Equal(2, compat.Present);
        Assert.Equal(1, compat.Missing);
        Assert.Equal(1, compat.Attention);
        Assert.Contains("missing", compat.Summary);
    }

    [Fact]
    public void ImportRejectsInvalidJson()
    {
        Assert.Throws<UpdaterException>(() => ModCollectionStore.Import("{not-json"));
    }
}
