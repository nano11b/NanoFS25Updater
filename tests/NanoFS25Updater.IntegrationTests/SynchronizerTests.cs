using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using NanoFS25Updater.Core;
using NanoFS25Updater.ServerProviders;

namespace NanoFS25Updater.IntegrationTests;

public sealed class SynchronizerTests : IDisposable
{
    private static CancellationToken Token => CancellationToken.None;
    private const string ExpectedZip = "FS25_Required.zip";
    private const string Storage = "Fixture FS25";
    private readonly string root = Path.Combine(Path.GetTempPath(), "NanoFS25-integration-" + Guid.NewGuid().ToString("N"));
    private readonly ServerProfile profile = new() { BaseUrl = new Uri("https://fixture.test") };
    private string Mods => Directory.CreateDirectory(Path.Combine(root, Storage, "mods")).FullName;
    private string State => Path.Combine(root, "state");

    [Fact]
    public async Task IndividualSyncUpdatesUsesBackupsPreservesPersonalAndIdentifiesRetired()
    {
        var old = Mod("1.0.0.0", "old bytes");
        var replacement = Mod("2.0.0.0", "new bytes");
        var personal = Mod("1.0.0.0", "personal");
        await File.WriteAllBytesAsync(Path.Combine(Mods, ExpectedZip), old);
        await File.WriteAllBytesAsync(Path.Combine(Mods, "FS25_Personal.zip"), personal);
        bool retired = false;
        int packs = 0;
        using var http = Http(request => request.RequestUri!.AbsolutePath switch
        {
            "/feed/dedicated-server-stats.xml" => Stats(retired ? null : replacement),
            "/mods.html" => Ok($"<a href='mods/{ExpectedZip}'>Download</a>"),
            "/mods/" + ExpectedZip => Ok(replacement),
            "/all_mods_download" => CountPack(),
            _ => new(HttpStatusCode.NotFound)
        });
        HttpResponseMessage CountPack() { packs++; return new(HttpStatusCode.NotFound); }
        var sync = Create(http);
        var before = await sync.CheckAsync(Token);
        Assert.Equal(ModStatus.Outdated, before.Mods[0].Status);
        var result = await sync.SyncAsync(new(), null, Token);
        Assert.Equal(1, result.Installed);
        Assert.True(result.Plan.Ready);
        Assert.Equal(0, packs);
        Assert.Equal(replacement, await File.ReadAllBytesAsync(Path.Combine(Mods, ExpectedZip)));
        Assert.Equal(personal, await File.ReadAllBytesAsync(Path.Combine(Mods, "FS25_Personal.zip")));
        var backup = Assert.Single(await sync.BackupsAsync(Token));
        Assert.Equal(old, File.ReadAllBytes(Path.Combine(sync.Paths.Backups, backup.Id + ".zip")));
        retired = true;
        var latest = await sync.CheckAsync(Token);
        Assert.Contains(latest.Mods, row => row.FileName == ExpectedZip && row.Status == ModStatus.NoLongerRequired);
        await sync.ArchiveAsync(ExpectedZip, Token);
        Assert.False(File.Exists(Path.Combine(Mods, ExpectedZip)));
        await sync.RestoreAsync(backup, Token);
        Assert.Equal(old, await File.ReadAllBytesAsync(Path.Combine(Mods, ExpectedZip)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FallsBackToCompletePackKeepsInnerBytesAndSkipsInactiveFiles(bool zip64)
    {
        var exact = Mod("2.0.0.0", "expected");
        var pack = Zip(("pack/" + ExpectedZip, exact), ("FS25_Inactive.zip", Mod("1.0", "inactive")));
        if (zip64) pack = WithZip64Directory(pack);
        int packHits = 0;
        using var http = Http(req =>
        {
            return req.RequestUri!.AbsolutePath switch
            {
                "/feed/dedicated-server-stats.xml" => Stats(exact),
                "/mods.html" => Ok($"<a href='/mods/{ExpectedZip}'>Download</a>"),
                "/mods/" + ExpectedZip => new(HttpStatusCode.Forbidden),
                "/all_mods_download" => CountPack(),
                _ => new(HttpStatusCode.NotFound)
            };
        });
        HttpResponseMessage CountPack() { packHits++; return Ok(pack); }
        var sync = Create(http);
        Assert.Equal(ModStatus.Missing, Assert.Single((await sync.CheckAsync(Token)).Mods).Status);
        Assert.True((await sync.SyncAsync(new(), null, Token)).Plan.Ready);
        Assert.Equal(exact, File.ReadAllBytes(Path.Combine(Mods, ExpectedZip)));
        Assert.False(File.Exists(Path.Combine(Mods, "FS25_Inactive.zip")));

        File.Delete(Path.Combine(Mods, ExpectedZip));
        Assert.True((await sync.SyncAsync(new(), null, Token)).Plan.Ready);
        Assert.Equal(1, packHits);
    }

    [Theory]
    [InlineData("../bad.zip")]
    [InlineData("/absolute.zip")]
    [InlineData("C:/bad.zip")]
    [InlineData("nested/FS25_Required.zip")]
    public async Task RejectsTraversalAbsolutePathsAndDuplicateNames(string unsafeEntry)
    {
        var bytes = Mod("2.0.0.0", "expected");
        var pack = Zip((ExpectedZip, bytes), (unsafeEntry, bytes));
        using var http = Http(req => req.RequestUri!.AbsolutePath switch
        {
            "/feed/dedicated-server-stats.xml" => Stats(bytes),
            "/mods.html" => Ok("<html/>"),
            "/all_mods_download" => Ok(pack),
            _ => new(HttpStatusCode.NotFound)
        });
        await Assert.ThrowsAsync<UpdaterException>(() => Create(http).SyncAsync(new(), null, Token));
        Assert.Empty(Directory.GetFiles(Mods));
    }

    [Fact]
    public async Task ChangedManifestBetweenDownloadAndInstallKeepsLocalFiles()
    {
        var exact = Mod("2.0.0.0", "expected");
        int stats = 0;
        using var http = Http(req => req.RequestUri!.AbsolutePath switch
        {
            "/feed/dedicated-server-stats.xml" => Stats(++stats == 1 ? exact : null),
            "/mods.html" => Ok($"<a href='/mods/{ExpectedZip}'>Download</a>"),
            "/mods/" + ExpectedZip => Ok(exact),
            _ => new(HttpStatusCode.NotFound)
        });
        var result = await Create(http).SyncAsync(new(), null, Token);
        Assert.True(result.ServerChanged);
        Assert.Equal(0, result.Installed);
        Assert.Empty(Directory.GetFiles(Mods));
    }

    [Fact]
    public async Task GameRunningPreventsAnyNetworkOrModWrite()
    {
        using var http = Http(_ => throw new InvalidOperationException("No request was expected."));
        await Assert.ThrowsAsync<UpdaterException>(() => Create(http, () => true).SyncAsync(new(), null, Token));
        Assert.Empty(Directory.GetFiles(Mods));
    }

    [Fact]
    public async Task CanRecoverAReplacementJournalAfterRestart()
    {
        var exact = Mod("2.0.0.0", "expected");
        var old = Mod("1.0.0.0", "old");
        using var http = Http(req => req.RequestUri!.AbsolutePath == profile.StatsPath ? Stats(exact) : new(HttpStatusCode.NotFound));
        var sync = Create(http);
        var paths = sync.Paths;
        Directory.CreateDirectory(paths.Backups);
        string backup = Guid.NewGuid().ToString("N");
        string temp = ".nano-" + Guid.NewGuid().ToString("N") + ".tmp";
        await File.WriteAllBytesAsync(Path.Combine(paths.Backups, backup + ".zip"), old);
        await File.WriteAllBytesAsync(Path.Combine(Mods, ExpectedZip), exact);
        await File.WriteAllBytesAsync(Path.Combine(Mods, temp), exact);
        await JsonFile.WriteAsync(paths.Transaction, new
        {
            name = ExpectedZip, stage = temp, backup, oldHash = Sha(old), newHash = Sha(exact)
        });
        Assert.True((await sync.SyncAsync(new(), null, Token)).Plan.Ready);
        Assert.False(File.Exists(paths.Transaction));
        Assert.False(File.Exists(Path.Combine(Mods, temp)));
        Assert.Equal(exact, File.ReadAllBytes(Path.Combine(Mods, ExpectedZip)));
    }

    [Fact]
    public async Task FailedFileReplacementKeepsOriginalAndVerifiedBackup()
    {
        var exact = Mod("2.0.0.0", "expected");
        var old = Mod("1.0.0.0", "old");
        var path = Path.Combine(Mods, ExpectedZip);
        await File.WriteAllBytesAsync(path, old);
        using var locked = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var http = Http(req => req.RequestUri!.AbsolutePath switch
        {
            "/feed/dedicated-server-stats.xml" => Stats(exact),
            "/mods.html" => Ok($"<a href='/mods/{ExpectedZip}'>Download</a>"),
            "/mods/" + ExpectedZip => Ok(exact),
            _ => new(HttpStatusCode.NotFound)
        });
        if (!OperatingSystem.IsWindows()) return;
        var sync = Create(http);
        var error = await Record.ExceptionAsync(() => sync.SyncAsync(new(), null, Token));
        Assert.True(error is IOException or UnauthorizedAccessException, error?.ToString());
        Assert.Equal(old, File.ReadAllBytes(path));
        Assert.Single(await sync.BackupsAsync(Token));
        Assert.False(File.Exists(sync.Paths.Transaction));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InterruptedDownloadsResumeOrRestartWhenRangesAreUnsupported(bool ranges)
    {
        var data = Mod("2.0.0.0", "expected");
        var first = data[..80];
        int requests = 0;
        using var http = Http(req =>
        {
            if (++requests == 1)
            {
                var broken = Ok(first);
                broken.Headers.ETag = new EntityTagHeaderValue("\"archive-v1\"");
                broken.Content.Headers.ContentLength = data.Length;
                return broken;
            }
            Assert.Equal(80, req.Headers.Range!.Ranges.Single().From);
            Assert.Equal("\"archive-v1\"", req.Headers.IfRange?.EntityTag?.Tag);
            if (!ranges) return Ok(data);
            return new HttpResponseMessage(HttpStatusCode.PartialContent)
            {
                Headers = { ETag = new EntityTagHeaderValue("\"archive-v1\"") },
                Content = new ByteArrayContent(data[80..]) { Headers = { ContentRange = new(80, data.Length - 1, data.Length) } }
            };
        });
        var path = Path.Combine(State, ExpectedZip);
        await new TransferClient(new ServerHttp(http)).DownloadAsync(new Uri(profile.BaseUrl, "/test.zip"), path,
            "source", 1_000_000, new(), null, ExpectedZip, Token);
        Assert.Equal(2, requests);
        Assert.Equal(data, File.ReadAllBytes(path));
        Assert.False(File.Exists(path + ".part"));
    }

    [Fact]
    public async Task RejectedAndFailedHttpDownloadsLeaveLocalModsUntouched()
    {
        using var unavailable = Http(_ => new(HttpStatusCode.ServiceUnavailable));
        // Persistent 5xx surfaces as IOException so the desktop offline-cache path can catch it.
        await Assert.ThrowsAsync<IOException>(() => Create(unavailable).CheckAsync(Token));
        var data = Mod("2.0.0.0", "expected");
        using var http = Http(req => req.RequestUri!.AbsolutePath switch
        {
            "/feed/dedicated-server-stats.xml" => Stats(data),
            "/mods.html" => Ok($"<a href='https://elsewhere.test/mods/{ExpectedZip}'>bad</a>"),
            "/all_mods_download" => new(HttpStatusCode.Found) { Headers = { Location = new Uri("http://elsewhere.test/pack.zip") } },
            _ => throw new InvalidOperationException("Unexpected download request.")
        });
        await Assert.ThrowsAsync<UpdaterException>(() => Create(http).SyncAsync(new(), null, Token));
        Assert.Empty(Directory.GetFiles(Mods));
    }

    [Theory]
    [InlineData("https://release-assets.githubusercontent.com/some-asset", true)]
    [InlineData("http://release-assets.githubusercontent.com/some-asset", false)]
    [InlineData("https://unrelated.test/installer", false)]
    public async Task ReleaseRedirectsRequireAnAllowedHttpsOrigin(string location, bool allowed)
    {
        var expected = Mod("1.0.0.0", "content");
        using var http = Http(req => req.RequestUri!.Host == "github.com"
            ? new(HttpStatusCode.Found) { Headers = { Location = new Uri(location) } } : Ok(expected));
        var transfer = new TransferClient(new ServerHttp(http));
        var target = Path.Combine(State, "update.exe");
        Task<TransferReceipt> Download() => transfer.DownloadAsync(
            new Uri("https://github.com/example/tool/releases/download/v1.1/installer.exe"), target,
            "release", 100_000, new(), null, "Release", Token, signedApplicationRelease: true);
        if (allowed)
        {
            await Download();
            Assert.Equal(expected, File.ReadAllBytes(target));
        }
        else await Assert.ThrowsAsync<UpdaterException>(Download);
    }

    [Fact]
    public async Task SlowRequestCanBeCancelledWithoutCompletingDownload()
    {
        using var http = new HttpClient(new DelegateHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new(HttpStatusCode.OK);
        })) { Timeout = Timeout.InfiniteTimeSpan };
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(70));
        var path = Path.Combine(State, ExpectedZip);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new TransferClient(new ServerHttp(http)).DownloadAsync(
            new Uri(profile.BaseUrl, "/test.zip"), path, "source", 1_000_000, new(), null, ExpectedZip, cancel.Token));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task MissingCheckoutDoesNotPermitWithoutBackupReplacement()
    {
        var old = Mod("1.0.0.0", "old");
        await File.WriteAllBytesAsync(Path.Combine(Mods, ExpectedZip), old);
        using var http = Http(_ => Stats(Mod("2.0.0.0", "new")));
        await Assert.ThrowsAsync<UpdaterException>(() => Create(http).SyncAsync(new(), null, Token, allowReplacement: false));
        Assert.Equal(old, File.ReadAllBytes(Path.Combine(Mods, ExpectedZip)));
    }

    [Fact]
    public async Task PackFallbackDenyLeavesLocalStateUntouched()
    {
        var exact = Mod("2.0.0.0", "expected");
        int packs = 0;
        using var http = Http(req => req.RequestUri!.AbsolutePath switch
        {
            "/feed/dedicated-server-stats.xml" => Stats(exact),
            "/mods.html" => Ok($"<a href='/mods/{ExpectedZip}'>Download</a>"),
            "/mods/" + ExpectedZip => new(HttpStatusCode.Forbidden),
            "/all_mods_download" => CountPack(),
            _ => new(HttpStatusCode.NotFound)
        });
        HttpResponseMessage CountPack() { packs++; return Ok(Zip((ExpectedZip, exact))); }
        var sync = Create(http);
        var error = await Assert.ThrowsAsync<UpdaterException>(() =>
            sync.SyncAsync(new(), null, Token, packFallback: PackFallbackMode.Deny));
        Assert.Contains("complete pack fallback was not used", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, packs);
        Assert.False(File.Exists(Path.Combine(Mods, ExpectedZip)));
    }

    [Fact]
    public async Task PackFallbackConfirmCanDeclineWithoutDownloading()
    {
        var exact = Mod("2.0.0.0", "expected");
        int packs = 0;
        using var http = Http(req => req.RequestUri!.AbsolutePath switch
        {
            "/feed/dedicated-server-stats.xml" => Stats(exact),
            "/mods.html" => Ok($"<a href='/mods/{ExpectedZip}'>Download</a>"),
            "/mods/" + ExpectedZip => new(HttpStatusCode.Forbidden),
            "/all_mods_download" => CountPack(),
            _ => new(HttpStatusCode.NotFound)
        });
        HttpResponseMessage CountPack() { packs++; return Ok(Zip((ExpectedZip, exact))); }
        var sync = Create(http);
        await Assert.ThrowsAsync<UpdaterException>(() => sync.SyncAsync(new(), null, Token,
            packFallback: PackFallbackMode.Confirm,
            confirmPackFallback: (_, _, _) => Task.FromResult(false)));
        Assert.Equal(0, packs);
    }

    [Fact]
    public async Task SyncRejectsWhenGameIsRunning()
    {
        var exact = Mod("2.0.0.0", "expected");
        using var http = Http(req => req.RequestUri!.AbsolutePath switch
        {
            "/feed/dedicated-server-stats.xml" => Stats(exact),
            "/mods.html" => Ok($"<a href='/mods/{ExpectedZip}'>Download</a>"),
            "/mods/" + ExpectedZip => Ok(exact),
            _ => new(HttpStatusCode.NotFound)
        });
        var error = await Assert.ThrowsAsync<UpdaterException>(() =>
            Create(http, running: () => true).SyncAsync(new(), null, Token));
        Assert.Contains("Close Farming Simulator 25", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(Path.Combine(Mods, ExpectedZip)));
    }

    [Fact]
    public async Task PruneBackupsKeepsNewestPerFileWithinRetention()
    {
        var old = Mod("1.0.0.0", "old");
        var newer = Mod("2.0.0.0", "new");
        await File.WriteAllBytesAsync(Path.Combine(Mods, ExpectedZip), old);
        using var http = Http(req => req.RequestUri!.AbsolutePath switch
        {
            "/feed/dedicated-server-stats.xml" => Stats(newer),
            "/mods.html" => Ok($"<a href='/mods/{ExpectedZip}'>Download</a>"),
            "/mods/" + ExpectedZip => Ok(newer),
            _ => new(HttpStatusCode.NotFound)
        });
        var sync = Create(http);
        await sync.SyncAsync(new(), null, Token);
        var first = Assert.Single(await sync.BackupsAsync(Token));
        // Age the first backup past the retention window, then create a second replacement backup.
        var firstMeta = Path.Combine(sync.Paths.Backups, first.Id + ".json");
        var aged = first with { CreatedAt = DateTimeOffset.UtcNow.AddDays(-40) };
        await JsonFile.WriteAsync(firstMeta, aged);
        await File.WriteAllBytesAsync(Path.Combine(Mods, ExpectedZip), newer);
        await sync.SyncAsync(new(), null, Token); // no change — force another backup via archive
        await sync.ArchiveAsync(ExpectedZip, Token);
        var before = await sync.BackupsAsync(Token);
        Assert.True(before.Count >= 2);
        var pruned = await sync.PruneBackupsAsync(30, Token);
        Assert.True(pruned >= 1);
        var after = await sync.BackupsAsync(Token);
        Assert.Contains(after, row => row.FileName == ExpectedZip);
        Assert.DoesNotContain(after, row => row.Id == first.Id);
    }

    private Synchronizer Create(HttpClient client, Func<bool>? running = null)
    {
        var http = new ServerHttp(client);
        return new(new GiantsProvider(profile, http, "fixture-code"), new TransferClient(http),
            new ModInventory(), SyncPaths.Create(Mods, State, profile), running ?? (() => false));
    }
    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static HttpResponseMessage Stats(byte[]? data)
    {
        var hash = data is null ? null : Convert.ToHexString(MD5.HashData(data.Concat(Encoding.UTF8.GetBytes(Path.GetFileNameWithoutExtension(ExpectedZip))).ToArray()));
        var active = hash is null ? "" : $"<Mod name='FS25_Required' version='2.0.0.0' hash='{hash}'>Fixture mod</Mod>";
        return Ok($"<Server name='Fixture Server' mapName='Fixture Map'><Slots capacity='12' numUsed='0'/><Mods>{active}</Mods></Server>");
    }
    private static HttpResponseMessage Ok(string text) => Ok(Encoding.UTF8.GetBytes(text));
    private static HttpResponseMessage Ok(byte[] data) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(data) };
    private static HttpClient Http(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new DelegateHandler((request, _) => Task.FromResult(respond(request)))) { Timeout = Timeout.InfiniteTimeSpan };
    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request, cancellationToken);
    }
    private static byte[] Mod(string version, string payload) => Zip(("modDesc.xml", Encoding.UTF8.GetBytes(
        $"<modDesc><title><en>Test archive</en></title><version>{version}</version><multiplayer supported='true'/></modDesc>")),
        ("content.txt", Encoding.UTF8.GetBytes(payload)));
    private static byte[] Zip(params (string Name, byte[] Data)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, data) in entries)
            {
                using var entry = archive.CreateEntry(name, CompressionLevel.NoCompression).Open();
                entry.Write(data);
            }
        }
        return stream.ToArray();
    }

    private static byte[] WithZip64Directory(byte[] archive)
    {
        int oldEnd = archive.Length - 22;
        var end = archive.AsSpan(oldEnd);
        ushort count = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(end[10..]);
        uint centralSize = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(end[12..]);
        uint centralOffset = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(end[16..]);
        using var stream = new MemoryStream();
        using var bytes = new BinaryWriter(stream);
        bytes.Write(archive, 0, oldEnd);
        bytes.Write(0x06064b50u);
        bytes.Write(44UL);
        bytes.Write((ushort)45);
        bytes.Write((ushort)45);
        bytes.Write(0u);
        bytes.Write(0u);
        bytes.Write((ulong)count);
        bytes.Write((ulong)count);
        bytes.Write((ulong)centralSize);
        bytes.Write((ulong)centralOffset);
        bytes.Write(0x07064b50u);
        bytes.Write(0u);
        bytes.Write((ulong)oldEnd);
        bytes.Write(1u);
        bytes.Write(0x06054b50u);
        bytes.Write((ushort)0);
        bytes.Write((ushort)0);
        bytes.Write(ushort.MaxValue);
        bytes.Write(ushort.MaxValue);
        bytes.Write(uint.MaxValue);
        bytes.Write(uint.MaxValue);
        bytes.Write((ushort)0);
        return stream.ToArray();
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
