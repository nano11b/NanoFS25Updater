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
        Assert.Equal("impulse101", settings.DefaultProfileId);
        Assert.NotNull(settings.Server.CommunityFeed);
        Assert.Contains(settings.Profiles!, p => p.Id == "impulse101");
        Assert.Equal(AppState.CurrentSchemaVersion, settings.SchemaVersion);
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
        Assert.Equal("farm-b", settings.DefaultProfileId);
        Assert.Equal("Farm B", settings.Server.DisplayName);
        Assert.Equal(2, settings.Profiles!.Count);
    }

    [Fact]
    public void NormalizePreservesExplicitDefaultProfileOnUpgrade()
    {
        var farm = new ServerProfile
        {
            Id = "farm-b",
            DisplayName = "Farm B",
            BaseUrl = new Uri("https://farm-b.example/"),
            Favorite = true,
            Group = "EU",
            SortOrder = 5
        };
        var settings = AppState.Normalize(new AppSettings
        {
            SchemaVersion = 1,
            Server = farm,
            Profiles = [new ServerProfile(), farm],
            ActiveProfileId = "impulse101",
            DefaultProfileId = "farm-b"
        });
        Assert.Equal("impulse101", settings.ActiveProfileId);
        Assert.Equal("farm-b", settings.DefaultProfileId);
        var stored = settings.Profiles!.Single(p => p.Id == "farm-b");
        Assert.True(stored.Favorite);
        Assert.Equal("EU", stored.Group);
        Assert.True(stored.SortOrder >= 0);
    }

    [Fact]
    public void NormalizeOrdersProfilesAndClampsIconKeys()
    {
        var a = new ServerProfile { Id = "a", DisplayName = "A", BaseUrl = new Uri("https://a.example/"), SortOrder = 40, IconKey = "nope" };
        var b = new ServerProfile { Id = "b", DisplayName = "B", BaseUrl = new Uri("https://b.example/"), SortOrder = 1, IconKey = "star" };
        var settings = AppState.Normalize(new AppSettings
        {
            Server = a,
            Profiles = [a, b],
            ActiveProfileId = "a"
        });
        Assert.Equal(["b", "a"], settings.Profiles!.Select(p => p.Id).ToArray());
        Assert.Equal(0, settings.Profiles![0].SortOrder);
        Assert.Equal(1, settings.Profiles![1].SortOrder);
        Assert.Equal("server", settings.Profiles!.Single(p => p.Id == "a").IconKey);
        Assert.Equal("star", settings.Profiles!.Single(p => p.Id == "b").IconKey);
    }
}
