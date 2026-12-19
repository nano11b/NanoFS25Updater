using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.UnitTests;

public sealed class IntelligentAutomationTests
{
    private static AutomationContext Context(
        string trigger = AutomationTriggers.Startup,
        bool gameRunning = false,
        bool offline = false,
        bool busy = false) => new(
        new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.FromHours(-5)),
        trigger,
        "impulse101",
        ServerAvailable: !offline,
        gameRunning,
        FreeBytes: 8L * 1024 * 1024 * 1024,
        PendingBytes: 10_000,
        NetworkType: "unknown",
        SyncBusy: busy,
        NotificationsEnabled: true,
        Offline: offline,
        DiskReady: true,
        SyncStatus: "Ready",
        ManifestChanged: false,
        NewModsAvailable: false,
        AppUpdateAvailable: false,
        ConnectivityRestored: false,
        GameJustClosed: false,
        FailedDownloadsEligible: false);

    [Fact]
    public void DisabledRuleDoesNotRun()
    {
        var rule = new AutomationRule { Enabled = false, Trigger = AutomationTriggers.Startup, Action = AutomationActions.CheckServer };
        var decision = AutomationEngine.Evaluate(rule, Context(), new AutomationPermissions());
        Assert.False(decision.ShouldRun);
    }

    [Fact]
    public void FileChangingActionRequiresAuthorization()
    {
        var rule = new AutomationRule
        {
            Enabled = true,
            Trigger = AutomationTriggers.Startup,
            Action = AutomationActions.SynchronizeAuthorized
        };
        var denied = AutomationEngine.Evaluate(rule, Context(), new AutomationPermissions());
        Assert.False(denied.ShouldRun);
        Assert.True(denied.RequiresAuthorization);

        var allowed = AutomationEngine.Evaluate(rule, Context(), new AutomationPermissions
        {
            AllowFileChanges = true,
            AllowScheduledSync = true
        });
        Assert.True(allowed.ShouldRun);
    }

    [Fact]
    public void GameRunningBlocksFileChanges()
    {
        var rule = new AutomationRule
        {
            Enabled = true,
            Trigger = AutomationTriggers.GameClosed,
            Action = AutomationActions.SynchronizeAuthorized
        };
        var decision = AutomationEngine.Evaluate(rule, Context(AutomationTriggers.GameClosed, gameRunning: true),
            new AutomationPermissions { AllowFileChanges = true, AllowScheduledSync = true });
        Assert.False(decision.ShouldRun);
    }

    [Fact]
    public void CooldownPreventsImmediateRerun()
    {
        var now = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.FromHours(-5));
        var rule = new AutomationRule
        {
            Enabled = true,
            Trigger = AutomationTriggers.Startup,
            Action = AutomationActions.CheckServer,
            LastExecution = now.AddSeconds(-5)
        };
        var decision = AutomationEngine.Evaluate(rule, Context() with { NowLocal = now }, new AutomationPermissions());
        Assert.False(decision.ShouldRun);
        Assert.Contains("Cooldown", decision.Reason);
    }

    [Fact]
    public void RepeatedFailuresDisableTheRule()
    {
        var rule = new AutomationRule { Enabled = true, ConsecutiveFailures = 2 };
        var updated = AutomationEngine.AfterRun(rule, DateTimeOffset.UtcNow, success: false, "timeout");
        Assert.False(updated.Enabled);
        Assert.Equal(3, updated.ConsecutiveFailures);
    }

    [Fact]
    public void InFlightRuleIsNotReentered()
    {
        var rule = new AutomationRule { Id = "abc", Enabled = true, Trigger = AutomationTriggers.Startup };
        var decision = AutomationEngine.Evaluate(rule, Context(), new AutomationPermissions(),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "abc" });
        Assert.False(decision.ShouldRun);
    }

    [Fact]
    public void JobCoordinatorBlocksConflictingModsJobs()
    {
        var jobs = new JobCoordinator();
        Assert.True(jobs.TryBegin("sync", "sync", "Sync", out _));
        Assert.False(jobs.TryBegin("verify", "verify", "Verify", out var reason));
        Assert.Contains("Sync", reason);
        jobs.Finish("sync", "Succeeded");
        Assert.True(jobs.TryBegin("verify", "verify", "Verify", out _));
    }

    [Fact]
    public void MissedScheduleAllowsOnlyOneCatchUp()
    {
        var now = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.FromHours(-5));
        var job = ScheduledJob.Normalize(new ScheduledJob
        {
            Enabled = true,
            Recurrence = "daily",
            Hour = 4,
            LastRun = now.AddDays(-3),
            NextRun = now.AddDays(-2),
            CatchUpUsed = false
        });
        var context = new SchedulerGateContext(now, false, false, false, true, true, true, now.AddHours(-1));
        var first = MaintenanceScheduler.Evaluate(job, context);
        Assert.Equal("Due", first.Outcome);
        Assert.True(first.IsCatchUp);
        var after = MaintenanceScheduler.AfterRun(job, now, "Succeeded", catchUp: true);
        after = after with { NextRun = now.AddMinutes(-1), LastRun = now.AddDays(-3) };
        var second = MaintenanceScheduler.Evaluate(after, context);
        Assert.Equal("Skipped", second.Outcome);
    }

    [Fact]
    public void QuietHoursSkipNonHealthJobs()
    {
        var now = new DateTimeOffset(2026, 12, 19, 23, 0, 0, TimeSpan.FromHours(-5));
        var job = ScheduledJob.Normalize(new ScheduledJob
        {
            Enabled = true,
            Kind = "sync",
            QuietStartHour = 22,
            QuietEndHour = 7,
            NextRun = now.AddMinutes(-1)
        });
        var decision = MaintenanceScheduler.Evaluate(job,
            new SchedulerGateContext(now, false, false, false, true, true, false, now));
        Assert.Equal("Skipped", decision.Outcome);
        Assert.Contains("Quiet", decision.Reason);
    }

    [Fact]
    public void DstSafeNextDailyUsesLocalOffset()
    {
        var now = new DateTimeOffset(2026, 3, 8, 1, 30, 0, TimeSpan.FromHours(-5));
        var next = MaintenanceScheduler.NextRun(new ScheduledJob { Recurrence = "daily", Hour = 4 }, now);
        Assert.Equal(4, next.Hour);
        Assert.True(next > now);
    }

    [Fact]
    public void SyncPlannerPrefersCacheReuseAndLeavesPersonalFiles()
    {
        var remote = new RemoteMod("req", "Required", "1.0.0.0", "abc", "SHA256", "FS25_Required.zip", 100);
        var personal = new LocalMod("FS25_Personal.zip", "Personal", "1.0.0.0", 50, 0, 0, "def", null, null);
        var snapshot = new ServerSnapshot("Server", "FS25", "1.0", "Map", 1, 16, null, [remote], true, DateTimeOffset.UtcNow);
        var plan = new SyncPlan(snapshot,
        [
            new(remote, null, ModStatus.Missing),
            new(null, personal, ModStatus.Personal)
        ]);
        var planned = SyncPlanner.Build(plan, null, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "FS25_Required.zip" },
            10_000_000, gameRunning: false, offline: false);
        Assert.Contains(planned.Items, i => i.FileName == "FS25_Required.zip" && i.Action == "reuse-cache");
        Assert.Contains(planned.Items, i => i.FileName == "FS25_Personal.zip" && i.Action == "leave");
        Assert.True(planned.CanInstall);
    }

    [Fact]
    public void ManifestComparisonDoesNotInventChangelogText()
    {
        var previous = new ServerSnapshot("S", "FS25", "1.0", "Old", 1, 8, null,
            [new RemoteMod("a", "A", "1.0.0.0", "h1", "SHA256", "A.zip", 10)], true, DateTimeOffset.UtcNow.AddHours(-1));
        var current = new ServerSnapshot("S", "FS25", "1.1", "New", 1, 8, null,
            [new RemoteMod("a", "A", "2.0.0.0", "h2", "SHA256", "A.zip", 12),
             new RemoteMod("b", "B", "1.0.0.0", "h3", "SHA256", "B.zip", 8)], true, DateTimeOffset.UtcNow);
        var comparison = ManifestChangeHistoryStore.Compare(previous, current);
        Assert.Equal(1, comparison.Added);
        Assert.Equal(1, comparison.Updated);
        Assert.DoesNotContain("changelog", comparison.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Observed", comparison.Summary);
    }

    [Fact]
    public void HealthCenterFlagsPendingRecoveryAndLowDisk()
    {
        var report = HealthCenter.Evaluate(new HealthSnapshot(
            true, true, true, true, true, true, true, false, true, true, true,
            100_000_000, true, 0, true, null, null));
        Assert.Equal(HealthStatuses.Critical, report.Overall);
        Assert.Contains(report.Findings, f => f.Id == "recovery" && f.RepairAction == "recover-transaction");
        Assert.Contains(report.Findings, f => f.Id == "disk" && f.Status == HealthStatuses.Critical);
    }

    [Fact]
    public void AdaptiveConcurrencyStaysWithinLimits()
    {
        Assert.Equal(1, AdaptiveDownload.SuggestConcurrency(4, 1, 6, 100, consecutiveFailures: 3, adaptive: true));
        Assert.InRange(AdaptiveDownload.SuggestConcurrency(2, 1, 6, 20_000_000, 0, true), 1, 6);
        Assert.Equal(2, AdaptiveDownload.SuggestConcurrency(2, 1, 6, 20_000_000, 0, adaptive: false));
        Assert.False(AdaptiveDownload.CanResume(false, true, true));
        Assert.Equal(TimeSpan.FromSeconds(1), AdaptiveDownload.RetryDelay(0, 0));
    }

    [Fact]
    public void NotificationPolicyHonorsQuietHoursAndDedupe()
    {
        var prefs = new NotificationPreferences { QuietHoursEnabled = true, QuietStartHour = 22, QuietEndHour = 7 };
        var night = new DateTimeOffset(2026, 12, 19, 23, 0, 0, TimeSpan.Zero);
        Assert.False(NotificationPolicy.ShouldEmit(prefs, night, "server-changes", "t", "b", new Dictionary<string, DateTimeOffset>(), TimeSpan.FromMinutes(10)));
        var recent = new Dictionary<string, DateTimeOffset> { ["general\nt\nb"] = night };
        Assert.False(NotificationPolicy.ShouldEmit(new NotificationPreferences(), night, "general", "t", "b", recent, TimeSpan.FromMinutes(10)));
        Assert.Equal("Health Center", NotificationPolicy.PageFor("integrity"));
    }

    [Fact]
    public void PresetPreviewDoesNotEnableAutoSync()
    {
        var preview = ConfigurationPresets.Preview(ConfigurationPresets.Automated, true, false, true, "interval");
        Assert.True(preview.RequiresApproval);
        var values = ConfigurationPresets.ApplyValues(ConfigurationPresets.Automated);
        Assert.False(values.AutoSync);
    }

    [Fact]
    public void LaunchWithoutChecksStillReportsWarnings()
    {
        var prep = LaunchWorkflow.Prepare(LaunchModes.LaunchWithoutChecks, true, true, false, false, false, true, true, false, false, true, true);
        Assert.True(prep.CanLaunch);
        Assert.Contains(prep.Warnings, w => w.Contains("skipped", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(prep.Warnings, w => w.Contains("direct multiplayer", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void DashboardRecommendationsUseRealConditions()
    {
        var recs = DashboardRecommendations.Build(true, false, false, true, false, true, false, true, false);
        Assert.Contains(recs, r => r.Id == "sync");
        Assert.Contains(recs, r => r.Id == "disk");
        Assert.Contains(recs, r => r.Id == "dlc");
        Assert.Empty(DashboardRecommendations.Build(false, false, false, false, false, false, false, false, false));
    }

    [Fact]
    public void ActivityExportRedactsUrlsAndPaths()
    {
        var text = ActivityExport.Sanitize("see https://secret.example/code=abc and C:\\Users\\Sam\\mods");
        Assert.DoesNotContain("https://", text);
        Assert.DoesNotContain("C:\\Users", text);
    }

    [Fact]
    public void SchemaThreeNormalizeKeepsAutomationDefaultsOff()
    {
        var settings = AppState.Normalize(new AppSettings { SchemaVersion = 2, AutoSync = false });
        Assert.Equal(3, settings.SchemaVersion);
        Assert.False(settings.AutomationPermissions.AllowFileChanges);
        Assert.False(settings.NotificationPreferences.DiscordEnabled);
        Assert.Equal(LaunchModes.LaunchGame, settings.LaunchMode);
    }

    [Fact]
    public async Task SettingsMigrationWritesBackup()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nano-migrate-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "settings.json");
            await File.WriteAllTextAsync(path, """{"schemaVersion":2,"theme":"Dark","autoCheck":true}""");
            var state = new AppState(dir);
            var loaded = await state.LoadAsync();
            Assert.Equal(3, loaded.SchemaVersion);
            Assert.True(File.Exists(path + ".schema2.bak"));
            Assert.Equal("Dark", loaded.Theme);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task IntegrityMonitorDetectsMissingRequiredFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nano-integrity-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var result = await IntegrityMonitor.ScanAsync(dir, Path.Combine(dir, "hashes.json"), null,
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "FS25_Required.zip" }, completeScan: true);
            Assert.Contains(result.Findings, f => f.Kind == "missing");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void CleanupPreviewProtectsReferencedPaths()
    {
        var preview = StorageAnalytics.Preview(
            ["/cache/a.zip", "/cache/keep.zip"],
            new HashSet<string> { "/cache/keep.zip" },
            DateTimeOffset.UtcNow,
            path => (true, 10, DateTimeOffset.UtcNow.AddDays(-40), false));
        Assert.Single(preview.Targets);
        Assert.Equal("/cache/a.zip", preview.Targets[0].Path);
        var ready = StorageAnalytics.Revalidate(preview.Targets, new HashSet<string>(), path => (true, 10, false));
        Assert.Single(ready);
        var changed = StorageAnalytics.Revalidate(preview.Targets, new HashSet<string>(), path => (true, 11, false));
        Assert.Empty(changed);
    }

    [Fact]
    public void MonitoringHonestyLabelsStayExplicit()
    {
        var history = ServerMonitoring.Summarize(
        [
            new ServerObservation(DateTimeOffset.UtcNow, "impulse101", true, 40, 2, 16, "Map", "1.0", "fp", null)
        ], TimeSpan.FromHours(2));
        Assert.Contains("not guaranteed server uptime", history.HonestyNote);
        Assert.Contains("not in-game ping", history.HonestyNote);
        Assert.True(ServerMonitoring.AdaptiveIntervalSeconds(60, 3, false) > 60);
    }

    [Fact]
    public void NavigationIncludesNewPages()
    {
        var viewModel = File.ReadAllText(FindApp("MainViewModel.cs"));
        var window = File.ReadAllText(FindApp("MainWindow.xaml"));
        var pages = File.ReadAllText(FindApp("Pages.xaml"));
        Assert.Contains("Health Center", viewModel);
        Assert.Contains("Value=\"Health Center\"", window);
        Assert.Contains("x:Key=\"AutomationPage\"", pages);
        Assert.Contains("x:Key=\"SchedulerPage\"", pages);
        Assert.Contains("x:Key=\"StatisticsPage\"", pages);
        Assert.DoesNotContain("new BitmapCache", File.ReadAllText(FindApp("HolidayLightsOverlay.cs")));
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
