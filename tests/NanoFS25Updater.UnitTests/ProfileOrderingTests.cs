using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.UnitTests;

public sealed class ProfileOrderingTests
{
    [Fact]
    public void MoveSwapsAdjacentProfilesAndDensifiesSortOrder()
    {
        var a = new ServerProfile { Id = "a", DisplayName = "A", BaseUrl = new Uri("https://a.example/"), SortOrder = 0 };
        var b = new ServerProfile { Id = "b", DisplayName = "B", BaseUrl = new Uri("https://b.example/"), SortOrder = 1 };
        var c = new ServerProfile { Id = "c", DisplayName = "C", BaseUrl = new Uri("https://c.example/"), SortOrder = 2 };
        var moved = ProfileOrdering.Move([a, b, c], "a", 1);
        Assert.Equal(["b", "a", "c"], moved.Select(p => p.Id).ToArray());
        Assert.Equal([0, 1, 2], moved.Select(p => p.SortOrder).ToArray());
    }

    [Fact]
    public void MoveAtBoundaryIsNoOp()
    {
        var a = new ServerProfile { Id = "a", DisplayName = "A", BaseUrl = new Uri("https://a.example/"), SortOrder = 0 };
        var b = new ServerProfile { Id = "b", DisplayName = "B", BaseUrl = new Uri("https://b.example/"), SortOrder = 1 };
        var same = ProfileOrdering.Move([a, b], "a", -1);
        Assert.Equal(["a", "b"], same.Select(p => p.Id).ToArray());
    }

    [Fact]
    public void SwitchingActiveProfilePreservesOtherModsDirectories()
    {
        var farmA = new ServerProfile
        {
            Id = "farm-a",
            DisplayName = "Farm A",
            BaseUrl = new Uri("https://a.example/"),
            ModsDirectory = @"C:\Mods\A"
        };
        var farmB = new ServerProfile
        {
            Id = "farm-b",
            DisplayName = "Farm B",
            BaseUrl = new Uri("https://b.example/"),
            ModsDirectory = @"C:\Mods\B"
        };
        var settings = AppState.Normalize(new AppSettings
        {
            Server = farmA,
            Profiles = [farmA, farmB],
            ActiveProfileId = "farm-a",
            DefaultProfileId = "farm-a"
        });
        var switched = AppState.Normalize(settings with
        {
            ActiveProfileId = "farm-b",
            Server = farmB,
            Profiles = settings.Profiles
        });
        Assert.Equal("farm-b", switched.ActiveProfileId);
        Assert.Equal(@"C:\Mods\B", switched.Server.ModsDirectory);
        Assert.Equal(@"C:\Mods\A", switched.Profiles!.Single(p => p.Id == "farm-a").ModsDirectory);
        Assert.Equal(@"C:\Mods\B", switched.Profiles!.Single(p => p.Id == "farm-b").ModsDirectory);
    }

    [Fact]
    public void NormalizeKeepsFavoriteAndGroupThroughReorder()
    {
        var a = new ServerProfile
        {
            Id = "a", DisplayName = "A", BaseUrl = new Uri("https://a.example/"),
            Favorite = true, Group = "EU", SortOrder = 5
        };
        var b = new ServerProfile
        {
            Id = "b", DisplayName = "B", BaseUrl = new Uri("https://b.example/"), SortOrder = 1
        };
        var reordered = ProfileOrdering.Move([a, b], "a", -1);
        var settings = AppState.Normalize(new AppSettings
        {
            Server = a,
            Profiles = reordered.ToList(),
            ActiveProfileId = "a",
            DefaultProfileId = "a"
        });
        var stored = settings.Profiles!.Single(p => p.Id == "a");
        Assert.True(stored.Favorite);
        Assert.Equal("EU", stored.Group);
    }
}
