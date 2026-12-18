using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.UnitTests;

public sealed class AppSettingsNormalizeTests
{
    [Fact]
    public void NormalizeRestoresBlankServerIdentityFields()
    {
        var settings = AppState.Normalize(new AppSettings
        {
            Server = new ServerProfile { Id = " ", DisplayName = null!, Provider = null! }
        });

        Assert.Equal("impulse101", settings.Server.Id);
        Assert.Equal("Impulse101 - NYC", settings.Server.DisplayName);
        Assert.Equal("giants", settings.Server.Provider);
        Assert.NotNull(settings.Server.BaseUrl);
    }

    [Fact]
    public void NormalizeMigratesSingleServerIntoProfilesList()
    {
        var settings = AppState.Normalize(new AppSettings
        {
            SchemaVersion = 0,
            Server = new ServerProfile { Id = "impulse101", DisplayName = "Impulse101 - NYC" }
        });

        Assert.Equal(AppState.CurrentSchemaVersion, settings.SchemaVersion);
        Assert.Equal("impulse101", settings.ActiveProfileId);
        Assert.NotNull(settings.Profiles);
        Assert.Single(settings.Profiles!);
        Assert.Equal("impulse101", settings.Profiles![0].Id);
        Assert.Equal(settings.Server.Id, settings.ActiveProfileId);
    }
}
