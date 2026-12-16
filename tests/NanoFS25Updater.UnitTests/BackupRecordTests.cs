using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class BackupRecordTests
{
    [Fact]
    public void ExposesLocalTimeAndSizeLabel()
    {
        var created = new DateTimeOffset(2026, 12, 15, 18, 30, 0, TimeSpan.Zero);
        var row = new BackupRecord(Guid.NewGuid().ToString("N"), "FS25_Fixture.zip", new string('a', 64), created, "Archived", 2048);
        Assert.Equal("2.0 KiB", row.SizeLabel);
        Assert.Equal(created.ToLocalTime().ToString("g"), row.CreatedAtLocal);
    }

    [Fact]
    public void OptionalSizeDefaultsToDash()
    {
        var row = new BackupRecord(Guid.NewGuid().ToString("N"), "FS25_Fixture.zip", new string('a', 64), DateTimeOffset.UtcNow, "Archived");
        Assert.Equal("—", row.SizeLabel);
    }
}
