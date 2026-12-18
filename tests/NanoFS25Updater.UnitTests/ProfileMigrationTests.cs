using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.UnitTests;

public sealed class ProfileMigrationTests
{
    [Fact]
    public void NormalizeKeepsImpulseDefaultsWhenMigratingProfiles()
    {
        var settings = AppState.Normalize(new AppSettings());
        Assert.Equal("impulse101", settings.ActiveProfileId);
        Assert.NotNull(settings.Server.CommunityFeed);
        Assert.Contains(settings.Profiles!, p => p.Id == "impulse101");
    }

    [Fact]
    public void NormalizeSelectsActiveProfileFromList()
    {
        var custom = new ServerProfile
        {
            Id = "farm-b",
            DisplayName = "Farm B",
            BaseUrl = new Uri("https://farm-b.example/")
        };
        var settings = AppState.Normalize(new AppSettings
        {
            Server = new ServerProfile(),
            Profiles = [new ServerProfile(), custom],
            ActiveProfileId = "farm-b"
        });
        Assert.Equal("farm-b", settings.ActiveProfileId);
        Assert.Equal("Farm B", settings.Server.DisplayName);
        Assert.Equal(2, settings.Profiles!.Count);
    }
}
