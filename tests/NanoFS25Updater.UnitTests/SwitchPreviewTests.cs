using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class SwitchPreviewTests
{
    [Fact]
    public void SummarizeReadyPlan()
    {
        var remote = new RemoteMod("a", "A", "1.0", "abc", "SHA256", "a.zip", 10);
        var local = new LocalMod("a.zip", "A", "1.0", 10, 0, 0, "abc", null, null);
        var plan = new SyncPlan(
            new ServerSnapshot("S", null, "1.0", "Map", 1, 4, null,
                [remote], true, DateTimeOffset.UtcNow),
            [new ModComparison(remote, local, ModStatus.UpToDate, true)]);
        var text = SwitchPreview.Summarize("Farm B", plan, configurationReady: true);
        Assert.Contains("Ready to join", text);
        Assert.Contains("Farm B", text);
    }

    [Fact]
    public void SummarizePendingDownloadsWithoutTouchingGameSettingsClaim()
    {
        var remote = new RemoteMod("a", "A", "2.0", "abc", "SHA256", "a.zip", 2048);
        var plan = new SyncPlan(
            new ServerSnapshot("S", null, "1.0", "Map", 0, 4, null,
                [remote], true, DateTimeOffset.UtcNow),
            [new ModComparison(remote, null, ModStatus.Missing)]);
        var text = SwitchPreview.Summarize("Farm B", plan, configurationReady: true);
        Assert.Contains("need synchronization", text);
        Assert.Contains("missing", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("gameSettings.xml is not changed automatically", text);
    }

    [Fact]
    public void SummarizeWithoutConfiguration()
    {
        var text = SwitchPreview.Summarize("Farm B", null, configurationReady: false);
        Assert.Contains("mods folder", text, StringComparison.OrdinalIgnoreCase);
    }
}
