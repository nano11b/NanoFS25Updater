using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class NotificationCenterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "nanofs25-notifications-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
        catch (IOException) { }
    }

    [Fact]
    public async Task AppendReadAndMarkAllRead()
    {
        Directory.CreateDirectory(_root);
        var store = new NotificationCenterStore(_root);
        await store.AppendAsync("Sync finished", "Ready", "Info");
        await store.AppendAsync("Server offline", "Cached", "Warning");
        var rows = await store.ReadAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, n => Assert.False(n.Read));
        await store.MarkAllReadAsync();
        rows = await store.ReadAsync();
        Assert.All(rows, n => Assert.True(n.Read));
    }
}
