using System.IO.Compression;
using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.UnitTests;

public sealed class CompanionPlatformTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "nano-200-" + Guid.NewGuid().ToString("N"));

    public CompanionPlatformTests() => Directory.CreateDirectory(root);

    [Fact]
    public async Task DescriptorReadsDeclaredDependenciesAndAuthor()
    {
        var path = Path.Combine(root, "FS25_Dependent.zip");
        WriteMod(path, """
            <modDesc>
              <title><en>Dependent fixture</en></title>
              <author>Seven Labs</author>
              <version>1.2.0</version>
              <dependencies><dependency>FS25_BasePack</dependency></dependencies>
            </modDesc>
            """);
        var info = await ModDescriptor.ReadAsync(path, "FS25_Dependent.zip");
        Assert.True(info.Valid);
        Assert.Equal("Dependent fixture", info.Title);
        Assert.Equal("Seven Labs", info.Author);
        Assert.Contains("FS25_BasePack", info.Dependencies);
    }

    [Fact]
    public void CompatibilityFlagsMissingDependencyAndDoesNotClaimScriptConflicts()
    {
        var local = new LocalMod("FS25_Dependent.zip", "Dependent", "1.0", 10, 0, 0, "abc", "def", null);
        var descriptor = new ModDescriptorInfo("FS25_Dependent.zip", "Dependent", "1.0", null, null, ["FS25_BasePack"], true, null);
        var report = CompatibilityAnalyzer.Analyze(
            [new ModComparison(null, local, ModStatus.Personal)],
            [descriptor], "1.15.0.0", "1.15.0.0");
        Assert.Contains(report.Findings, f => f.Title == "Missing declared dependency" && f.Kind == CompatibilityKinds.Verified);
        Assert.Contains("Script conflicts are not detected", report.Summary);
    }

    [Fact]
    public async Task InspectorListsLuaWithoutExecutingIt()
    {
        var path = Path.Combine(root, "FS25_Inspect.zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using (var xml = new StreamWriter(zip.CreateEntry("modDesc.xml").Open()))
                xml.Write("<modDesc><title>Inspect</title><version>1.0.0.0</version></modDesc>");
            using (var lua = new StreamWriter(zip.CreateEntry("scripts/main.lua").Open()))
                lua.Write("error('should never run')");
        }
        var inspection = await ModInspector.InspectAsync(path);
        Assert.Contains(inspection.LuaFiles, f => f.EndsWith("main.lua", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(inspection.Findings, f => f.Title.Contains("Lua", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(inspection.Findings, f => f.Detail.Contains("should never run"));
    }

    [Fact]
    public async Task LogAnalyzerFindsSupportedPatternsAndRedactsExports()
    {
        var path = Path.Combine(root, "log.txt");
        await File.WriteAllTextAsync(path, """
            Info: starting
            Error: Running LUA method 'loadSharedI3DFile'.
            Warning: duplicate mod FS25_Example.zip
            C:\Users\Sam\Documents\My Games\FarmingSimulator2025\log.txt
            """);
        var report = await GameLogAnalyzer.AnalyzeFileAsync(path);
        Assert.Contains(report.Entries, e => e.Category == "Lua error");
        Assert.Contains(report.Entries, e => e.Category == "Duplicate mod");
        var export = GameLogAnalyzer.ExportRedacted(report);
        Assert.DoesNotContain(@"C:\Users\Sam", export);
        Assert.Contains("not uploaded", export, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ServerComparisonKeepsUnknownWhenSnapshotMissing()
    {
        var left = new ServerSnapshot("Left", "FS25", "1.15", "Map A", 2, 16, null,
            [new RemoteMod("a", "A", "1", null, FileName: "A.zip", Size: 10)], true, DateTimeOffset.UtcNow);
        var report = ServerComparison.Compare(left, null, "Left", "Right");
        Assert.Contains(report.Rows, r => r.Field == "Map" && r.Right == "Unknown");
        Assert.Contains("no cached snapshot", report.Summary);
    }

    [Fact]
    public void RecoveryCenterDoesNotCallBackupsSavegames()
    {
        var report = RecoveryCenter.Build(true, [new BackupRecord("a", "A.zip", "00", DateTimeOffset.UtcNow, "replace", 10, "Verified")], false, 0);
        Assert.Contains(report.Items, i => i.Kind == "transaction" && i.Status == HealthStatuses.RequiresAttention);
        Assert.Contains(report.Items, i => i.Detail.Contains("not savegames", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CleanupPreviewBlocksWhenIndexUnreadableOrRecoveryPending()
    {
        var blocked = StorageCleanupPlanner.Preview(root, TimeSpan.FromDays(1), new HashSet<string>(), new HashSet<string>(), false, indexReadable: false);
        Assert.Equal(0, blocked.RemovableCount);
        Assert.Contains("could not be read", blocked.Summary);
        var pending = StorageCleanupPlanner.Preview(root, TimeSpan.FromDays(1), new HashSet<string>(), new HashSet<string>(), true);
        Assert.Contains("recovery journal", pending.Summary);
    }

    [Fact]
    public void SafeModeDetectsArgumentAndEnvironment()
    {
        Assert.True(SafeMode.Detect(["NanoFS25Updater.App.exe", "--safe-mode"]).Active);
        Assert.False(SafeMode.AllowsDiscord(new SafeModeState(true, "test")));
        Assert.False(SafeMode.AllowsHolidayLights(new SafeModeState(true, "test"), true));
        Assert.True(SafeMode.AllowsBackgroundAutomation(SafeModeState.Off));
    }

    [Fact]
    public async Task SchemaFiveMigrationPreservesCommunitySettings()
    {
        var dir = Path.Combine(root, "schema");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "settings.json");
        await File.WriteAllTextAsync(path, """{"schemaVersion":4,"theme":"Light","activeCommunityId":"impulse101"}""");
        var loaded = await new AppState(dir).LoadAsync();
        Assert.Equal(5, loaded.SchemaVersion);
        Assert.Equal("Light", loaded.Theme);
        Assert.Equal("impulse101", loaded.ActiveCommunityId);
        Assert.True(File.Exists(path + ".schema4.bak"));
        Assert.Empty(loaded.HiddenDashboardCards ?? []);
    }

    [Fact]
    public void HealthCenterReportsSafeModeWithoutFabricatingScore()
    {
        var report = HealthCenter.Evaluate(new HealthSnapshot(
            true, true, true, true, true, true, true, false, true, true, false,
            8L << 30, true, 0, true, null, null, SafeModeActive: true));
        Assert.Contains(report.Findings, f => f.Id == "safemode" && f.Status == HealthStatuses.Warning);
        Assert.DoesNotContain(report.Findings, f => f.Description.Contains("score", StringComparison.OrdinalIgnoreCase));
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    private static void WriteMod(string path, string descriptor)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using var xml = new StreamWriter(zip.CreateEntry("modDesc.xml").Open());
        xml.Write(descriptor);
    }
}
