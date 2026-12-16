using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class AppStatusesTests
{
    [Theory]
    [InlineData("Feed responding", false, "Server connected")]
    [InlineData("Checking", false, "Checking server")]
    [InlineData("Check failed", false, "Server unavailable")]
    [InlineData("Offline · last successful check", true, "Server unavailable · cached")]
    [InlineData("Code required", false, "Feed code required")]
    [InlineData("Unchecked", false, "Server not checked")]
    public void ServerStatusIsIndependentOfSync(string connection, bool offline, string expected) =>
        Assert.Equal(expected, AppStatuses.Server(connection, offline));

    [Fact]
    public void SyncStatusDistinguishesReadyAndRequired()
    {
        Assert.Equal("Ready to play", AppStatuses.Sync(false, false, true, true, true, false, false));
        Assert.Equal("Synchronization required", AppStatuses.Sync(false, false, true, true, false, true, false));
        Assert.Equal("Synchronizing mods", AppStatuses.Sync(true, false, true, true, false, true, false));
        Assert.Equal("Configuration required", AppStatuses.Sync(false, false, false, false, false, false, false));
    }

    [Fact]
    public void DownloadStatusStaysIdleWithoutActiveTransfers()
    {
        Assert.Equal("No active downloads", AppStatuses.Downloads(false, false, false, "No downloads running"));
        Assert.Equal("Downloads active", AppStatuses.Downloads(true, true, false, "1 downloading · 2.0 MiB/s"));
    }

    [Fact]
    public void GameAndApplicationStatusesStaySeparate()
    {
        Assert.Equal("Game installation unavailable", AppStatuses.GameInstall(false, false, null));
        Assert.Equal("Game ready", AppStatuses.GameInstall(true, true, null));
        Assert.Equal("Application update available", AppStatuses.ApplicationUpdate("Version 1.2.0 is available."));
        Assert.Equal("Application up to date", AppStatuses.ApplicationUpdate("This version is current on the selected channel."));
        Assert.Equal("Application update check failed", AppStatuses.ApplicationUpdate("The update check failed."));
    }
}
