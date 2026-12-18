using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class ProfileImportTests
{
    [Fact]
    public void ParseImportsNonSecretFields()
    {
        var json = """
            {
              "id": "farm-c",
              "displayName": "Farm C",
              "provider": "giants",
              "baseUrl": "https://farm-c.example:8200",
              "preferIndividual": false,
              "statsSeconds": 90,
              "favorite": true,
              "group": "Friends",
              "iconKey": "farm",
              "sortOrder": 3
            }
            """;
        var profile = ProfileImport.Parse(json);
        Assert.Equal("farm-c", profile.Id);
        Assert.Equal("Farm C", profile.DisplayName);
        Assert.Equal("https://farm-c.example:8200/", profile.BaseUrl.AbsoluteUri);
        Assert.False(profile.PreferIndividual);
        Assert.Equal(90, profile.StatsSeconds);
        Assert.True(profile.Favorite);
        Assert.Equal("Friends", profile.Group);
        Assert.Equal("farm", profile.IconKey);
        Assert.Equal(3, profile.SortOrder);
        Assert.Null(profile.ModsDirectory);
    }

    [Fact]
    public void ParseRejectsCredentialedUrls()
    {
        var error = Assert.Throws<UpdaterException>(() =>
            ProfileImport.Parse("""{"baseUrl":"https://user:secret@evil.example/"}"""));
        Assert.Contains("credentials", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ParseRenamesImpulseIdWhenOriginDiffers()
    {
        var profile = ProfileImport.Parse("""
            {"id":"impulse101","displayName":"Clone","baseUrl":"https://other.example/"}
            """);
        Assert.NotEqual("impulse101", profile.Id);
        Assert.StartsWith("imported-", profile.Id);
    }

    [Fact]
    public void ParseRejectsInvalidJson()
    {
        Assert.Throws<UpdaterException>(() => ProfileImport.Parse("{not-json"));
    }
}
