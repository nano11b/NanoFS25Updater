using System.Security.Cryptography;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.UnitTests;

public class ReleaseTrustTests
{
    [Fact]
    public void DefaultManifestUsesSevenLabsUpdateHost()
    {
        Assert.Equal("https", ReleaseTrust.DefaultManifest.Scheme);
        Assert.Equal("updates.seven-labs.com", ReleaseTrust.DefaultManifest.IdnHost);
        Assert.EndsWith("/v1/channels/stable/latest.json", ReleaseTrust.DefaultManifest.AbsolutePath);
    }

    [Fact]
    public void EmbeddedPublicKeyImportsAsRsa3072OrStronger()
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(ReleaseTrust.PublicKeyPem);
        Assert.True(rsa.KeySize >= 3072);
    }

    [Fact]
    public void NormalizeFillsMissingReleaseManifest()
    {
        var settings = AppState.Normalize(new AppSettings { Release = new ReleaseSettings(null) });
        Assert.Equal(ReleaseTrust.DefaultManifest, settings.Release.Manifest);
        Assert.Equal("stable", settings.Release.Channel);
        Assert.True(settings.Release.AutoCheck);
    }
}
