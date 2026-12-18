using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class ServerHistoryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "nanofs25-history-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
        catch (IOException) { }
    }

    [Fact]
    public async Task AppendAndReadRoundTrip()
    {
        Directory.CreateDirectory(_root);
        var store = new ServerHistoryStore(_root);
        await store.AppendAsync(new ServerObservation(
            DateTimeOffset.UtcNow, "farm-a", true, 42, 2, 16, "Map", "1.0", "AAAA", "live"));
        var rows = await store.ReadAsync("farm-a");
        var one = Assert.Single(rows);
        Assert.True(one.Online);
        Assert.Equal(42, one.LatencyMs);
        Assert.Equal("AAAA", one.Fingerprint);
    }

    [Fact]
    public void SummarizeMarksHonestyAndLatency()
    {
        var now = DateTimeOffset.UtcNow;
        var rows = new[]
        {
            new ServerObservation(now.AddHours(-1), "a", true, 40, 1, 4, "M", "1", "F1", null),
            new ServerObservation(now.AddHours(-2), "a", false, null, null, null, null, null, null, "offline"),
            new ServerObservation(now.AddDays(-10), "a", true, 10, 1, 4, "M", "1", "F0", null)
        };
        var day = ServerHistoryStore.Summarize(rows, "24 hours", now, TimeSpan.FromHours(24));
        Assert.Equal(2, day.Samples);
        Assert.Equal(1, day.OnlineSamples);
        Assert.Equal(40, day.AverageLatencyMs);
        Assert.Contains("not true uptime", day.HonestyNote, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DetectChangesFindsFingerprintTransitions()
    {
        var now = DateTimeOffset.UtcNow;
        var rows = new[]
        {
            new ServerObservation(now.AddHours(-3), "a", true, 10, 1, 4, "Old", "1.0", "FP1", null),
            new ServerObservation(now.AddHours(-2), "a", true, 12, 2, 4, "New", "1.1", "FP2", null),
            new ServerObservation(now.AddHours(-1), "a", true, 11, 2, 4, "New", "1.1", "FP2", null)
        };
        var changes = ServerHistoryStore.DetectChanges(rows);
        var one = Assert.Single(changes);
        Assert.Contains("fingerprint", one.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("map", one.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReadinessChecklistIncludesVerifiedAndWarningRows()
    {
        var items = ReadinessCheckItem.Build(
            ReadinessState.UpdatesRequired,
            configurationReady: true,
            feedAccess: true,
            offline: false,
            manifestCurrent: true,
            planReady: false,
            needsDownload: true,
            dlcRequired: false,
            gameRunning: false);
        Assert.Equal(5, items.Count);
        Assert.Contains(items, i => i.Label == "Synchronization" && i.State == "Warning");
        Assert.Contains(items, i => i.Label == "Game / mods folder" && i.State == "Verified");
    }
}
