using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;
using NanoFS25Updater.ServerProviders;

namespace NanoFS25Updater.UnitTests;

public sealed class UpdaterTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "NanoFS25-test-" + Guid.NewGuid().ToString("N"));
    private static CancellationToken Token => CancellationToken.None;


    [Theory]
    [InlineData("<gameSettings/>", false)]
    [InlineData("<gameSettings><modsDirectoryOverride active='false' directory='unusable'/></gameSettings>", false)]
    [InlineData("<gameSettings><modsDirectoryOverride active='true' directory='custom storage 設定'/></gameSettings>", true)]
    public void FindsDefaultDisabledAndCustomModsFolder(string xml, bool useCustom)
    {
        var profile = NewDirectory("profile 設定");
        var mods = Directory.CreateDirectory(Path.Combine(profile, useCustom ? "custom storage 設定" : "mods")).FullName;
        File.WriteAllText(Path.Combine(profile, "gameSettings.xml"), xml);
        var result = GameDiscovery.InspectProfile(profile, validateWrite: true);
        Assert.Null(result.Error);
        Assert.Equal(useCustom, result.Override);
        Assert.Equal(mods, result.ModsDirectory);
        Assert.True(result.Writable);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("<gameSettings>")]
    [InlineData("<gameSettings><modsDirectoryOverride active='true' directory='missing'/></gameSettings>")]
    [InlineData("<!DOCTYPE gameSettings [<!ENTITY x SYSTEM 'file:///x'>]><gameSettings>&x;</gameSettings>")]
    public void ReportsInvalidProfileInsteadOfUsingAnotherDirectory(string? xml)
    {
        var path = NewDirectory("broken");
        if (xml is not null) File.WriteAllText(Path.Combine(path, "gameSettings.xml"), xml);
        var result = GameDiscovery.InspectProfile(path, createDefault: true, validateWrite: true);
        Assert.NotNull(result.Error);
        Assert.False(result.Writable);
        Assert.False(Directory.Exists(Path.Combine(path, "mods")));
    }

    [Fact]
    public void ResolvesRedirectedDocumentsAndManualInstallationPaths()
    {
        var redirected = NewDirectory("Redirected OneDrive Documents");
        var profile = Directory.CreateDirectory(Path.Combine(redirected, "My Games", GameDiscovery.GameName));
        File.WriteAllText(Path.Combine(profile.FullName, "gameSettings.xml"), "<gameSettings/>");
        Directory.CreateDirectory(Path.Combine(profile.FullName, "mods"));
        Assert.Equal(profile.FullName, new GameDiscovery().Profiles(documents: redirected)[0].Directory);
        var manual = NewDirectory("Other Library");
        File.WriteAllText(Path.Combine(manual, GameDiscovery.GameName + ".exe"), "");
        Assert.Equal(manual, GameDiscovery.FromDirectory(manual)?.Directory);
        if (OperatingSystem.IsWindows())
        {
            var secondary = DriveInfo.GetDrives().FirstOrDefault(d => d.DriveType == DriveType.Fixed
                && !d.Name.Equals(Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase));
            if (secondary is not null) Assert.Equal(Path.Combine(secondary.Name, "FS25"), Path.GetFullPath("FS25", secondary.Name));
        }
    }

    [Fact]
    public void RejectsUnusableDirectoryAndInsufficientSpace()
    {
        var directory = NewDirectory("space");
        var path = Path.Combine(directory, "file");
        File.WriteAllText(path, "ordinary file");
        Assert.NotNull(GameDiscovery.InspectMods(directory, "", path, false, true).Error);
        Assert.Throws<UpdaterException>(() => FileSafety.RequireSpace(directory, long.MaxValue));
    }

    [Fact]
    public void ParsesObservedGiantsShapeAndIgnoresPlayerNames()
    {
        var key = Path.Combine(AppContext.BaseDirectory, "Fixtures", "server-stats.xml");
        var snapshot = GiantsProvider.Parse(File.ReadAllBytes(key), "fallback");
        Assert.Equal("Fixture Farm", snapshot.Name);
        Assert.Equal("Sample Plains", snapshot.Map);
        Assert.Equal(1, snapshot.Players);
        Assert.Equal(8, snapshot.Slots);
        Assert.Equal("43200", snapshot.DayTime);
        Assert.True(snapshot.ManifestAvailable);
        Assert.Equal("GIANTS-MD5", snapshot.Mods[1].Algorithm);
        Assert.Equal("FS25_Fixture.zip", snapshot.Mods[1].FileName);
        Assert.True(snapshot.Mods[0].IsDlc);
        Assert.Null(snapshot.Mods[0].FileName);
        Assert.DoesNotContain("Fixture player", JsonSerializer.Serialize(snapshot));
    }

    [Theory]
    [InlineData("<Server/>")]
    [InlineData("<Server><Mods><Mod name='../../escape'/></Mods></Server>")]
    [InlineData("<Server><Mods><Mod name='A'/><Mod name='a'/></Mods></Server>")]
    [InlineData("<Server><Mods><Mod name='A' filename='same.zip'/><Mod name='B' filename='same.zip'/></Mods></Server>")]
    public void IncompleteManifestCannotAuthorizeSynchronization(string xml)
    {
        Assert.False(GiantsProvider.Parse(Encoding.UTF8.GetBytes(xml), "default").ManifestAvailable);
    }

    [Fact]
    public void MalformedServerXmlAndExternalEntitiesAreRejected()
    {
        Assert.Throws<System.Xml.XmlException>(() => GiantsProvider.Parse("<Server>"u8.ToArray(), ""));
        Assert.Throws<System.Xml.XmlException>(() => GiantsProvider.Parse("<!DOCTYPE Server SYSTEM 'https://example.org/evil'><Server/>"u8.ToArray(), ""));
    }

    [Theory]
    [InlineData("archive.zip", true)]
    [InlineData("../../escape.zip", false)]
    [InlineData("NUL.zip", false)]
    [InlineData("C:\\a.zip", false)]
    [InlineData("/a.zip", false)]
    [InlineData("a.zip:stream", false)]
    public void ChecksModNames(string name, bool expected) => Assert.Equal(expected, FileSafety.IsModFile(name));

    [Fact]
    public async Task CalculatesActualGiantsHashAndDetectsSameVersionDifferentBytes()
    {
        var directory = NewDirectory("inventory");
        var path = Path.Combine(directory, "FS25_Test.zip");
        WriteMod(path, "1.0.0.0");
        var bytes = await File.ReadAllBytesAsync(path);
        var mod = await new ModInventory().InspectAsync(path, Path.GetFileName(path), Token);
        var expected = Convert.ToHexString(MD5.HashData(bytes.Concat("FS25_Test"u8.ToArray()).ToArray()));
        Assert.Equal(expected, mod.GiantsHash);
        Assert.NotEqual(mod.Md5, mod.GiantsHash);
        var remote = new RemoteMod("FS25_Test", "Test", "1.0.0.0", expected, "GIANTS-MD5", "FS25_Test.zip");
        Assert.Equal(ModStatus.UpToDate, Comparison.Compare(remote, mod));
        Assert.Equal(ModStatus.ChecksumMismatch, Comparison.Compare(remote with { ServerHash = new string('a', 32) }, mod));
        Assert.Equal(ModStatus.Outdated, Comparison.Compare(remote with { Version = "2.0.0.0" }, mod));
        Assert.Equal(ModStatus.VersionMismatch, Comparison.Compare(remote with { Version = "0.1.0.0" }, mod));
        Assert.Equal(ModStatus.UnableToVerify, Comparison.Compare(remote with { Algorithm = null }, mod));
        Assert.Equal(ModStatus.Missing, Comparison.Compare(remote, null));
    }

    [Fact]
    public async Task InvalidXmlAndCorruptZipHaveDistinctStatus()
    {
        var directory = NewDirectory("invalid");
        var path = Path.Combine(directory, "test.zip");
        WriteMod(path, "1.0", descriptor: "<modDesc>");
        Assert.Equal(ModStatus.InvalidArchive, (await new ModInventory().InspectAsync(path, "test.zip", Token)).Fault);
        WriteMod(path, "1.0");
        var bytes = await File.ReadAllBytesAsync(path);
        var content = bytes.AsSpan().IndexOf("<modDesc>"u8);
        Assert.True(content > 0);
        bytes[content] ^= 1;
        await File.WriteAllBytesAsync(path, bytes);
        Assert.Equal(ModStatus.Corrupted, (await new ModInventory().InspectAsync(path, "test.zip", Token)).Fault);
    }

    [Fact]
    public void ClassifiesOnlyPreviouslyManagedMatchesAsRetired()
    {
        var installed = new LocalMod("Gone.zip", "Old", "1.0", 100, 0, 0, "sha", null, null);
        var other = installed with { FileName = "Personal.zip" };
        var snapshot = GiantsProvider.Parse("<Server><Mods/></Server>"u8.ToArray(), "");
        var plan = Comparison.Build(snapshot, [installed, other], new Dictionary<string, ManagedMod>
        {
            ["Gone.zip"] = new("sha", null, "1.0", false, DateTimeOffset.UtcNow)
        });
        Assert.Equal(ModStatus.NoLongerRequired, plan.Mods[0].Status);
        Assert.Equal(ModStatus.Personal, plan.Mods[1].Status);
    }

    [Fact]
    public void ApplicationUpdatesRequireAuthenticatedPayloadAndNewerVersion()
    {
        using var key = RSA.Create(3072);
        var data = JsonSerializer.SerializeToUtf8Bytes(new
        {
            product = "NanoFS25Updater", version = "1.1.0", channel = "stable",
            notes = "Changes", installer = "https://downloads.example.org/setup.exe", sha256 = new string('a', 64)
        });
        var signature = key.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        byte[] Wrap() => JsonSerializer.SerializeToUtf8Bytes(new { payload = Convert.ToBase64String(data), signature = Convert.ToBase64String(signature) });
        Assert.Equal("1.1.0", ApplicationUpdates.Verify(Wrap(), key.ExportSubjectPublicKeyInfoPem(), "stable", "1.0.0")?.Version);
        Assert.Null(ApplicationUpdates.Verify(Wrap(), key.ExportSubjectPublicKeyInfoPem(), "stable", "1.1.0"));
        signature[0] ^= 1;
        Assert.Throws<UpdaterException>(() => ApplicationUpdates.Verify(Wrap(), key.ExportSubjectPublicKeyInfoPem(), "stable", "1.0.0"));
    }

    [Fact]
    public void PlatformDlcNeedsMatchingRecentGameEvidence()
    {
        var install = NewDirectory("game");
        var data = NewDirectory("profile-dlc");
        var pdlc = Directory.CreateDirectory(Path.Combine(install, "pdlc"));
        File.WriteAllText(Path.Combine(pdlc.FullName, "fixture.dlc"), "fixture");
        File.WriteAllText(Path.Combine(data, "gameSettings.xml"), "<gameSettings/>");
        var log = Path.Combine(data, "log.txt");
        File.WriteAllText(log, "Available dlc: (Hash: 0123456789abcdef0123456789abcdef) (Version: 1.0.0.0) pdlc_fixture (Revision: 321)");
        var game = new GameInstallation(install, null, Platform.Steam, null);
        var profile = GameDiscovery.InspectProfile(data);
        var server = GiantsProvider.Parse("<Server><Mods><Mod name='pdlc_fixture' version='1.0.0.0' hash='0123456789abcdef0123456789abcdef'/></Mods></Server>"u8.ToArray(), "");
        var compatible = Comparison.Build(server, [], new Dictionary<string, ManagedMod>(), DlcDiscovery.Read(game, profile));
        Assert.True(compatible.Ready);
        Assert.Equal(0, compatible.Compatible);
        File.SetLastWriteTimeUtc(log, DateTime.UtcNow.AddDays(-8));
        var old = Comparison.Build(server, [], new Dictionary<string, ManagedMod>(), DlcDiscovery.Read(game, profile));
        Assert.False(old.Ready);
        Assert.Equal(ModStatus.PlatformDlc, old.Mods[0].Status);
    }


    [Theory]
    [InlineData(null)]
    [InlineData("old-code-must-never-be-sent")]
    public async Task DefaultCommunityProfileFetchesTheHttpsFeedWithoutCredentials(string? code)
    {
        var profile = new ServerProfile();
        var handler = new RecordingRelay();
        using var client = new HttpClient(handler);
        var provider = new GiantsProvider(profile, new ServerHttp(client), code);
        Assert.True((await provider.GetSnapshotAsync(Token)).ManifestAvailable);
        await provider.GetMapAsync(Token);
        Assert.Null(await provider.GetSavegameSummaryAsync(Token));
        Assert.Equal(new[] { "https://impulse101.cc/api/fs25/stats.php", "https://impulse101.cc/api/fs25/map.php" }, handler.Requests);
        Assert.Null((profile with { BaseUrl = new Uri("https://fixture.test") }).CommunityFeed);
    }

    private sealed class RecordingRelay : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("<Server game='Farming Simulator 25'><Mods/></Server>")
            });
        }
    }

    [Fact]
    public void ConfigEditAndRestorePreserveOtherSettings()
    {
        var directory = NewDirectory("editor");
        var config = Path.Combine(directory, "gameSettings.xml");
        const string original = "<gameSettings>\n  <sound>true</sound>\n</gameSettings>";
        File.WriteAllText(config, original);
        var profile = GameDiscovery.InspectProfile(directory);
        var editor = new ProfileEditor(() => false);
        editor.Apply(profile, NewDirectory("new-mods"));
        Assert.Contains("<sound>true</sound>", File.ReadAllText(config));
        Assert.True(GameDiscovery.InspectProfile(directory).Override);
        editor.Restore(profile);
        Assert.Equal(original, File.ReadAllText(config));
    }

    private string NewDirectory(string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;
    private static void WriteMod(string path, string version, string? descriptor = null)
    {
        using var container = new ZipArchive(File.Create(path), ZipArchiveMode.Create);
        using var xml = new StreamWriter(container.CreateEntry("modDesc.xml", CompressionLevel.NoCompression).Open());
        xml.Write(descriptor ?? $"<modDesc><title><en>Fixture</en></title><version>{version}</version></modDesc>");
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
