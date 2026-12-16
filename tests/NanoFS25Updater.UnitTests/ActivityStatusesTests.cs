using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class ActivityStatusesTests
{
    [Theory]
    [InlineData("error", "Error")]
    [InlineData("offline", "Warning")]
    [InlineData("sync", "Info")]
    public void MapsCategoryToSeverity(string category, string severity) =>
        Assert.Equal(severity, ActivityStatuses.Severity(category));

    [Fact]
    public void FilterMatchesErrorsOnly()
    {
        Assert.True(ActivityStatuses.Matches("error", "failed", "Errors", ""));
        Assert.False(ActivityStatuses.Matches("sync", "done", "Errors", ""));
    }

    [Fact]
    public void SearchMatchesMessageText()
    {
        Assert.True(ActivityStatuses.Matches("sync", "Installed 3 archives", "All events", "archives"));
        Assert.False(ActivityStatuses.Matches("sync", "Installed 3 archives", "All events", "missing"));
    }
}
