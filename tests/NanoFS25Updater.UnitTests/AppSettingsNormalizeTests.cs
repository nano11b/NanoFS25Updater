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
}
