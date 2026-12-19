using System.Text;
using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.UnitTests;

public sealed class CommunityIntegrationTests
{
    [Fact]
    public void ImpulseCommunityIsFeaturedByDefault()
    {
        var rows = CommunityProfiles.NormalizeAll([]);
        Assert.Contains(rows, c => c.Id == "impulse101" && c.Featured && c.Website == "https://impulse101.cc/");
        Assert.DoesNotContain(rows, c => c.DiscordInvite.Length > 0 && c.Id == "impulse101");
    }

    [Fact]
    public async Task CommunityStoreRoundTripAndSearch()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nano-community-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new CommunityStore(dir);
            var created = CommunityProfiles.Normalize(new CommunityProfile { Id = "farm-club", Name = "Farm Club", Website = "https://farm.example/" });
            await store.SaveAsync(new([CommunityProfile.Impulse101, created], created.Id));
            var loaded = await store.LoadAsync();
            Assert.Equal("farm-club", loaded.ActiveCommunityId);
            Assert.Single(CommunityProfiles.Search(loaded.Communities, "Farm Club"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void SharedServerExportOmitsSecretsAndLocalPaths()
    {
        var json = SharedProfiles.ExportServer(new ServerProfile { ModsDirectory = @"C:\Users\Sam\mods" });
        Assert.Contains("nanofs25server", json);
        Assert.DoesNotContain("feedCode", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@"C:\Users\Sam", json);
        Assert.DoesNotContain("webhook", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SharedImportPreviewDoesNotApplyAutomatically()
    {
        var json = SharedProfiles.ExportServer(new ServerProfile { Id = "guest", DisplayName = "Guest Farm", BaseUrl = new Uri("https://guest.example/") });
        var preview = SharedProfiles.Preview(json, [new ServerProfile()], [CommunityProfile.Impulse101]);
        Assert.Equal("server", preview.Kind);
        Assert.Contains(preview.Warnings, w => w.Contains("does not download", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("guest", preview.Servers[0].Id);
    }

    [Fact]
    public void MaliciousSharedProfileIsRejected()
    {
        var json = """{"format":"nanofs25server","schemaVersion":1,"server":{"id":"bad","displayName":"Bad","baseUrl":"https://example.com/","feedCode":"secret"}}""";
        var error = Assert.Throws<UpdaterException>(() => SharedProfiles.Preview(json, [], []));
        Assert.Contains("not allowed", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AnnouncementJsonAndRssAreSanitized()
    {
        var json = Encoding.UTF8.GetBytes("""{"announcements":[{"id":"a1","title":"<b>Hello</b>","body":"<script>alert(1)</script>Safe text","category":"mods"}]}""");
        var rows = AnnouncementFeed.Parse(json, "impulse101", "Impulse 101", "community");
        Assert.Single(rows);
        Assert.Equal("Hello", rows[0].Title);
        Assert.DoesNotContain("<script>", rows[0].Body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Safe text", rows[0].Body);
        Assert.Equal("Mod updates", rows[0].Category);

        var rss = Encoding.UTF8.GetBytes("""
            <rss><channel><item><title>Patch night</title><description><![CDATA[<img src=x onerror=alert(1)>Bring coffee]]></description><link>https://impulse101.cc/</link></item></channel></rss>
            """);
        var rssRows = AnnouncementFeed.Parse(rss, "impulse101", "Impulse 101", "community");
        Assert.Single(rssRows);
        Assert.Equal("Patch night", rssRows[0].Title);
        Assert.DoesNotContain("onerror", rssRows[0].Body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EventTimeZoneAndDaylightSavingAreHandled()
    {
        var zone = EasternZone();
        var winter = CommunityEvents.ToUtc(new DateTime(2026, 1, 15, 19, 0, 0), zone);
        var summer = CommunityEvents.ToUtc(new DateTime(2026, 7, 15, 19, 0, 0), zone);
        Assert.Equal(TimeSpan.Zero, winter.Offset);
        Assert.Equal(new DateTimeOffset(2026, 1, 16, 0, 0, 0, TimeSpan.Zero), winter);
        Assert.Equal(new DateTimeOffset(2026, 7, 15, 23, 0, 0, TimeSpan.Zero), summer);
        var display = CommunityEvents.Display(new CommunityEvent
        {
            Name = "Convoy",
            StartsAt = summer,
            TimeZoneId = zone
        });
        Assert.Contains(zone, display);
        Assert.Contains("19:00", display);
    }

    [Fact]
    public void DiscordWebhookValidationAndFormatting()
    {
        Assert.True(CommunityUrls.IsDiscordWebhook("https://discord.com/api/webhooks/123456789012345678/abcdefghijklmnopqrstuvwxyz_12"));
        Assert.False(CommunityUrls.IsDiscordWebhook("https://example.com/api/webhooks/1/token"));
        Assert.False(CommunityUrls.IsDiscordInvite("http://discord.gg/abcd"));
        Assert.True(CommunityUrls.IsDiscordInvite("https://discord.gg/impulse"));
        var payload = DiscordWebhook.Format("Sync finished", "Impulse101 - NYC is ready.", "synchronization");
        Assert.Contains("NanoFS25Updater", payload);
        Assert.DoesNotContain("@everyone", payload);
        Assert.Contains("allowed_mentions", payload);
        Assert.Equal("https://discord.com/api/webhooks/[redacted]", CommunityUrls.RedactWebhook("https://discord.com/api/webhooks/123456789012345678/abcdefghijklmnopqrstuvwxyz_12"));
    }

    [Fact]
    public void DiscordRetryDedupeAndRateLimit()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.True(DiscordWebhook.AllowSend([], now));
        Assert.False(DiscordWebhook.AllowSend([now], now.AddSeconds(1)));
        Assert.True(DiscordWebhook.AllowSend([now], now.AddSeconds(3)));
        Assert.Equal(TimeSpan.FromSeconds(2), DiscordWebhook.RetryDelay(1));
        Assert.True(DiscordWebhook.CategoryEnabled(new DiscordIntegrationSettings { NotifySyncCompleted = true }, "synchronization"));
        Assert.False(DiscordWebhook.CategoryEnabled(new DiscordIntegrationSettings { NotifyAnnouncements = false }, "announcements"));
    }

    [Fact]
    public void RichPresenceHonorsPrivacyAndRedactsPaths()
    {
        var hidden = DiscordPresence.Compose(new DiscordIntegrationSettings(), "Impulse 101", "Impulse101 - NYC", "Winterville", "Synchronizing mods", false);
        Assert.Equal("Synchronizing mods", hidden.Details);
        Assert.DoesNotContain("Impulse101", hidden.State);
        var shared = DiscordPresence.Compose(new DiscordIntegrationSettings
        {
            ShareServerName = true,
            ShareCommunityName = true,
            ShareMapName = true,
            ShareSyncStatus = true
        }, "Impulse 101", "Impulse101 - NYC", "Winterville", "Synchronizing mods", false);
        Assert.Contains("Impulse101 - NYC", shared.State);
        var redacted = DiscordPresence.Compose(new DiscordIntegrationSettings { ShareServerName = true }, null, @"C:\Users\Sam\server", null, "Checking", false);
        Assert.DoesNotContain(@"C:\Users", redacted.State);
        Assert.False(DiscordIntegrationSettings.Normalize(new DiscordIntegrationSettings { RichPresenceEnabled = true }).RichPresenceEnabled);
    }

    [Fact]
    public void CommunityImagesRejectOversizedOrUnknownBytes()
    {
        Assert.Throws<UpdaterException>(() => CommunityAssets.Validate([1, 2, 3, 4], false));
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0, 0, 0, 0 };
        CommunityAssets.Validate(png, false);
        Assert.Equal(".png", CommunityAssets.DetectExtension(png));
        Assert.Throws<UpdaterException>(() => CommunityAssets.Validate(new byte[CommunityAssets.MaxLogoBytes + 1], false));
    }

    [Fact]
    public void DirectoryDistinguishesFeaturedAndUserServers()
    {
        var rows = CommunityDirectory.Build(
            [new ServerProfile(), new ServerProfile { Id = "guest", DisplayName = "Guest", BaseUrl = new Uri("https://guest.example/") }],
            [CommunityProfile.Impulse101, CommunityProfiles.Normalize(new CommunityProfile { Id = "club", Name = "Club", ServerIds = ["guest"] })]);
        Assert.Equal(CommunityListingKinds.Featured, rows.First(r => r.ProfileId == "impulse101").ListingKind);
        Assert.Equal(CommunityListingKinds.User, rows.First(r => r.ProfileId == "guest").ListingKind);
        Assert.Single(CommunityDirectory.Search(rows, "Guest"));
    }

    [Fact]
    public void MultiplayerPreparationDoesNotClaimAutomaticJoin()
    {
        var summary = MultiplayerPreparation.Build("Impulse101 - NYC", "Feed responding", null, null, null, CommunityProfile.Impulse101);
        Assert.Contains(summary.Lines, line => line.Contains("does not join multiplayer", StringComparison.OrdinalIgnoreCase));
        Assert.False(summary.Ready);
    }

    [Fact]
    public async Task SchemaFourMigrationPreservesThemeAndWritesBackup()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nano-schema4-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "settings.json");
            await File.WriteAllTextAsync(path, """{"schemaVersion":3,"theme":"Light","autoCheck":true}""");
            var loaded = await new AppState(dir).LoadAsync();
            Assert.Equal(4, loaded.SchemaVersion);
            Assert.Equal("Light", loaded.Theme);
            Assert.Equal("impulse101", loaded.ActiveCommunityId);
            Assert.False(loaded.Discord.RichPresenceEnabled);
            Assert.True(File.Exists(path + ".schema3.bak"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void NavigationIncludesCommunityPages()
    {
        var viewModel = File.ReadAllText(FindApp("MainViewModel.cs"));
        var window = File.ReadAllText(FindApp("MainWindow.xaml"));
        var pages = File.ReadAllText(FindApp("Pages.xaml"));
        Assert.Contains("new(\"Community Hub\"", viewModel);
        Assert.Contains("Value=\"Community Hub\"", window);
        Assert.Contains("x:Key=\"CommunityHubPage\"", pages);
        Assert.Contains("x:Key=\"AnnouncementsPage\"", pages);
        Assert.Contains("x:Key=\"EventsPage\"", pages);
        Assert.Contains("Privacy and Integrations", viewModel);
        Assert.DoesNotContain("new BitmapCache", File.ReadAllText(FindApp("HolidayLightsOverlay.cs")));
    }

    private static string EasternZone()
    {
        foreach (var id in new[] { "America/New_York", "Eastern Standard Time" })
        {
            try { _ = TimeZoneInfo.FindSystemTimeZoneById(id); return id; }
            catch (TimeZoneNotFoundException) { }
        }
        throw new InvalidOperationException("No Eastern time zone is available.");
    }

    private static string FindApp(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "NanoFS25Updater.App", name);
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
        throw new FileNotFoundException(name);
    }
}
