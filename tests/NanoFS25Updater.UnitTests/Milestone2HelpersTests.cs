using System.Text;
using NanoFS25Updater.Core;
using NanoFS25Updater.ServerProviders;

namespace NanoFS25Updater.UnitTests;

public sealed class Milestone2HelpersTests
{
    [Theory]
    [InlineData("Farm &amp;#93; Co", "Farm ] Co")]
    [InlineData("Bracket &#93; Farm", "Bracket ] Farm")]
    [InlineData("Already ] Fine", "Already ] Fine")]
    [InlineData("Tom &amp; Jerry", "Tom & Jerry")]
    [InlineData(null, null)]
    public void DecodeEntitiesHandlesDoubleEncoding(string? input, string? expected) =>
        Assert.Equal(expected, TextNormalization.DecodeEntities(input));

    [Theory]
    [InlineData("10.0.0.0", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("1.7.1.0", true)]
    [InlineData("1.25.1", true)]
    [InlineData(null, false)]
    public void VersionTrustRejectsPlaceholderNoise(string? version, bool usable) =>
        Assert.Equal(usable, VersionTrust.IsUsable(version));

    [Fact]
    public void DescribeGameVersionIgnoresUntrustedInstalledVersion() =>
        Assert.Null(ModVersions.DescribeGameVersion("10.0.0.0", "1.7.1.0"));

    [Theory]
    [InlineData(1536L, "1.5 KiB")]
    [InlineData(null, "—")]
    public void ByteFormatterUsesHumanReadableUnits(long? bytes, string expected) =>
        Assert.Equal(expected, ByteFormatter.Format(bytes));

    [Fact]
    public void ParsesDoubleEncodedServerName()
    {
        var xml = """
            <Server name="Impulse &amp;#93; NYC" mapName="Sample &amp;#93; Plains" version="1.7.1.0">
              <Slots numUsed="0" capacity="16"/>
              <Mods><Mod name="FS25_Fixture" filename="FS25_Fixture.zip" version="1.0.0.0" hash="0123456789abcdef0123456789abcdef">Title &amp;#93;</Mod></Mods>
            </Server>
            """;
        var snapshot = GiantsProvider.Parse(Encoding.UTF8.GetBytes(xml), "fallback");
        Assert.Equal("Impulse ] NYC", snapshot.Name);
        Assert.Equal("Sample ] Plains", snapshot.Map);
        Assert.Equal("Title ]", snapshot.Mods[0].Title);
    }

    [Fact]
    public void ModComparisonExposesFormattedSize()
    {
        var remote = new RemoteMod("id", "Title", "1.0", null, null, "a.zip", 2048);
        var row = new ModComparison(remote, null, ModStatus.Missing);
        Assert.Equal("2.0 KiB", row.SizeLabel);
    }
}
