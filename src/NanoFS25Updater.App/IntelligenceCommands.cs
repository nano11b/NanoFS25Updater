using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.App;

public sealed partial class MainViewModel
{
    public ObservableCollection<ScheduledJob> ScheduledJobs { get; } = [];
    public ObservableCollection<CoordinatedJob> SchedulerRecent { get; } = [];
    public ObservableCollection<DashboardRecommendation> RecommendedActions { get; } = [];
    public ObservableCollection<ManifestModDelta> ManifestDeltas { get; } = [];
    public ObservableCollection<SyncPlanItem> IntelligentPlanItems { get; } = [];
    public ObservableCollection<AnalyticsWindow> AnalyticsWindows { get; } = [];
    public ObservableCollection<LaunchCheck> LaunchChecks { get; } = [];
    [ObservableProperty] private string schedulerSummary = "No scheduled jobs yet. Jobs run only while the updater is open.";
    [ObservableProperty] private bool schedulerEmpty = true;
    [ObservableProperty] private string scheduledJobName = "Daily health check";
    [ObservableProperty] private string scheduledJobKind = "health-check";
    [ObservableProperty] private string scheduledJobRecurrence = "daily";
    [ObservableProperty] private string scheduledJobHour = "4";
    [ObservableProperty] private bool recommendationsEmpty = true;
    [ObservableProperty] private string intelligentPlanSummary = "";
    [ObservableProperty] private string manifestHistorySummary = "Check the server to record a manifest snapshot.";
    [ObservableProperty] private string analyticsSummary = "Local analytics stay on this computer.";
    [ObservableProperty] private string configurationPreset = ConfigurationPresets.Custom;
    [ObservableProperty] private string presetPreview = ConfigurationPresets.Describe(ConfigurationPresets.Custom);
    [ObservableProperty] private string launchMode = LaunchModes.LaunchGame;
    [ObservableProperty] private string launchSummary = "Launch uses the selected preparation mode.";
    [ObservableProperty] private bool adaptiveConcurrency;
    [ObservableProperty] private bool integrityMonitorEnabled;
    [ObservableProperty] private string cacheRetentionDays = "0";
    [ObservableProperty] private bool quietHoursEnabled;
    [ObservableProperty] private string upcomingOperation = "No upcoming scheduled operation";
    [ObservableProperty] private string dashboardHealth = HealthStatuses.Unknown;
    public string[] ScheduledJobKinds { get; } = ["health-check", "server-check", "integrity", "cache", "sync"];
    public string[] ScheduledJobRecurrences { get; } = ["daily", "weekly", "custom"];
    public string[] ConfigurationPresetNames { get; } = ConfigurationPresets.All;
    public string[] LaunchModeNames { get; } = LaunchModes.All;

    private ManifestChangeHistoryStore ManifestHistory => new(_state.DirectoryPath);

    private void LoadIntelligenceSettings()
    {
        ConfigurationPreset = ConfigurationPresets.Normalize(_settings.ConfigurationPreset);
        PresetPreview = ConfigurationPresets.Describe(ConfigurationPreset);
        LaunchMode = LaunchModes.Normalize(_settings.LaunchMode);
        AdaptiveConcurrency = _settings.Download.AdaptiveConcurrency;
        IntegrityMonitorEnabled = _settings.IntegrityMonitorEnabled;
        CacheRetentionDays = _settings.CacheRetentionDays.ToString();
        QuietHoursEnabled = _settings.NotificationPreferences.QuietHoursEnabled;
    }

    private async Task RefreshSchedulerAsync()
    {
        var jobs = await JobStore.LoadAsync();
        var now = DateTimeOffset.Now;
        ScheduledJobs.Clear();
        foreach (var job in jobs)
        {
            var next = job.NextRun ?? MaintenanceScheduler.NextRun(job, now);
            ScheduledJobs.Add(job with { NextRun = next });
        }
        SchedulerEmpty = ScheduledJobs.Count == 0;
        SchedulerSummary = SchedulerEmpty
            ? "No scheduled jobs yet. The updater does not install Windows tasks or wake the computer."
            : $"{ScheduledJobs.Count} job(s) · {ScheduledJobs.Count(j => j.Enabled)} enabled.";
        UpcomingOperation = ScheduledJobs.Where(j => j.Enabled).OrderBy(j => j.NextRun).Select(j =>
            $"{j.Name} · next {j.NextRun?.LocalDateTime:g}").FirstOrDefault() ?? "No upcoming scheduled operation";
        SchedulerRecent.Clear();
        foreach (var row in _jobs.Recent) SchedulerRecent.Add(row);
        OnPropertyChanged(nameof(SchedulerEmpty));
    }

    [RelayCommand]
    private Task RefreshScheduler() => RefreshSchedulerAsync();

    [RelayCommand]
    private async Task AddScheduledJobAsync()
    {
        int hour = int.TryParse(ScheduledJobHour, out var parsed) ? parsed : 4;
        var job = ScheduledJob.Normalize(new ScheduledJob
        {
            Name = ScheduledJobName,
            Kind = ScheduledJobKind,
            Recurrence = ScheduledJobRecurrence,
            Hour = hour,
            Enabled = false,
            ProfileId = _settings.ActiveProfileId,
            NextRun = MaintenanceScheduler.NextRun(new ScheduledJob { Hour = hour, Recurrence = ScheduledJobRecurrence }, DateTimeOffset.Now)
        });
        var jobs = (await JobStore.LoadAsync()).ToList();
        jobs.Add(job);
        await JobStore.SaveAsync(jobs);
        await RefreshSchedulerAsync();
        Message = "Scheduled job saved disabled. Enable it after reviewing the kind and time.";
    }

    [RelayCommand]
    private async Task ToggleScheduledJobAsync(ScheduledJob? job)
    {
        if (job is null) return;
        var jobs = (await JobStore.LoadAsync()).Select(j => j.Id == job.Id ? j with { Enabled = !j.Enabled } : j).ToList();
        await JobStore.SaveAsync(jobs);
        await RefreshSchedulerAsync();
    }

    private async Task RunDueScheduledJobsAsync()
    {
        var jobs = (await JobStore.LoadAsync()).ToList();
        if (jobs.Count == 0) return;
        var context = new SchedulerGateContext(
            DateTimeOffset.Now,
            GameDiscovery.IsRunning(),
            Busy,
            _offline,
            _profile is { Error: null, ModsDirectory: not null },
            _settings.Server is not null,
            true,
            _sessionStarted);
        bool changed = false;
        for (int i = 0; i < jobs.Count; i++)
        {
            var decision = MaintenanceScheduler.Evaluate(jobs[i], context);
            if (decision.Outcome != "Due") continue;
            if (jobs[i].Kind == "sync" && !ReadPermissions().AllowScheduledSync)
            {
                jobs[i] = MaintenanceScheduler.AfterRun(jobs[i], DateTimeOffset.Now, "Skipped: scheduled sync is not authorized.", decision.IsCatchUp);
                changed = true;
                continue;
            }
            string result = "Succeeded";
            try
            {
                switch (jobs[i].Kind)
                {
                    case "server-check": await CheckInternalAsync(false); break;
                    case "integrity": await RunIntegrityScanAsync(); break;
                    case "cache": RefreshStorage(); result = StorageCleanupPreview; break;
                    case "sync": await SyncAsync(); break;
                    default: await RefreshHealthAsync(); break;
                }
            }
            catch (Exception error)
            {
                result = error is UpdaterException ? error.Message : "Failed";
            }
            jobs[i] = MaintenanceScheduler.AfterRun(jobs[i], DateTimeOffset.Now, result, decision.IsCatchUp);
            changed = true;
        }
        if (changed) await JobStore.SaveAsync(jobs);
        await RefreshSchedulerAsync();
    }

    private async Task RefreshIntelligentPlanAsync()
    {
        IntelligentPlanItems.Clear();
        if (_plan is null)
        {
            IntelligentPlanSummary = "Check the server to build a synchronization plan.";
            return;
        }
        HashSet<string>? cacheFiles = null;
        try
        {
            if (_profile is { ModsDirectory: not null })
            {
                var paths = SyncPaths.Create(_profile.ModsDirectory, _state.DirectoryPath, _settings.Server);
                if (Directory.Exists(paths.Cache))
                    cacheFiles = Directory.EnumerateFiles(paths.Cache, "*.zip").Select(Path.GetFileName).Where(n => n is not null).Cast<string>()
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
            }
        }
        catch (Exception ex) when (ex is IOException or UpdaterException) { }

        var planned = SyncPlanner.Build(_plan, null, cacheFiles, _profile?.FreeBytes, GameDiscovery.IsRunning(), _offline);
        foreach (var item in planned.Items) IntelligentPlanItems.Add(item);
        IntelligentPlanSummary =
            $"{planned.DownloadCount} download · {planned.ReuseCount} reuse · {planned.ReplaceCount} replace · {planned.UntouchedCount} leave · "
            + $"{ByteFormatter.Format(planned.KnownDownloadBytes)} known download · staging {ByteFormatter.Format(planned.EstimatedStagingBytes)}"
            + (planned.Warnings.Count == 0 ? "" : " · " + string.Join(" ", planned.Warnings.Take(3)));
        await Task.CompletedTask;
    }

    private async Task RecordManifestHistoryAsync(ServerSnapshot snapshot)
    {
        try
        {
            var previous = (await ManifestHistory.ReadAsync(_settings.ActiveProfileId)).FirstOrDefault();
            await ManifestHistory.RecordAsync(_settings.ActiveProfileId, snapshot);
            var comparison = ManifestChangeHistoryStore.Compare(
                previous is null ? null : new ServerSnapshot(previous.ProfileId, null, previous.GameVersion, previous.Map, null, null, null, previous.Mods, true, previous.ObservedAt),
                snapshot,
                _plan);
            ManifestDeltas.Clear();
            foreach (var delta in comparison.Deltas.Take(40)) ManifestDeltas.Add(delta);
            ManifestHistorySummary = comparison.Summary;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException)
        {
            _log.Write("warning", "Manifest history could not be recorded.");
        }
    }

    private void RefreshDashboardIntelligence()
    {
        bool needsDownload = _plan?.Mods.Any(m => m.NeedsDownload) == true;
        var recs = DashboardRecommendations.Build(
            needsDownload,
            IntegrityFindings.Any(f => f.Kind == "unexpected-change"),
            string.IsNullOrWhiteSpace(_settings.Server.DisplayName) || _settings.Server.BaseUrl is null,
            (_profile?.FreeBytes ?? long.MaxValue) < 2L * 1024 * 1024 * 1024,
            !string.IsNullOrWhiteSpace(GameVersionNote),
            _plan?.Mods.Any(m => m.Status == ModStatus.PlatformDlc) == true,
            HealthFindings.Any(f => f.Id == "recovery" && f.Status != HealthStatuses.Healthy),
            ChangeSummary.Contains("added", StringComparison.OrdinalIgnoreCase),
            HealthOverall == HealthStatuses.Critical);
        RecommendedActions.Clear();
        foreach (var rec in recs) RecommendedActions.Add(rec);
        RecommendationsEmpty = RecommendedActions.Count == 0;
        DashboardHealth = HealthOverall;
        OnPropertyChanged(nameof(RecommendationsEmpty));
    }

    [RelayCommand]
    private void OpenRecommendation(DashboardRecommendation? recommendation)
    {
        if (recommendation is null) return;
        Navigate(recommendation.Page);
    }

    [RelayCommand]
    private void PreviewPreset(string? preset)
    {
        ConfigurationPreset = ConfigurationPresets.Normalize(preset ?? ConfigurationPreset);
        var preview = ConfigurationPresets.Preview(ConfigurationPreset, AutoCheck, AutoSync, Notifications, SyncScheduleMode);
        PresetPreview = preview.Summary + " " + string.Join(" ", preview.Changes);
        if (preview.RequiresApproval)
            PresetPreview += " Applying Automated mode still requires your approval and does not turn on automatic file changes by itself.";
    }

    [RelayCommand]
    private async Task ApplyPresetAsync()
    {
        var preview = ConfigurationPresets.Preview(ConfigurationPreset, AutoCheck, AutoSync, Notifications, SyncScheduleMode);
        if (preview.RequiresApproval &&
            !Confirm("Apply Automated mode? This enables checks and a daily schedule preview. Automatic synchronization stays off until you authorize file changes.", "Apply preset"))
            return;
        if (ConfigurationPreset == ConfigurationPresets.Custom)
        {
            Message = "Custom mode keeps the current settings.";
            return;
        }
        var values = ConfigurationPresets.ApplyValues(ConfigurationPreset);
        AutoCheck = values.AutoCheck;
        AutoSync = values.AutoSync;
        Notifications = values.Notifications;
        SyncScheduleMode = values.ScheduleMode;
        _settings = _settings with
        {
            AutoCheck = AutoCheck,
            AutoSync = AutoSync,
            Notifications = Notifications,
            SyncSchedule = ReadAutomationSettings() with { Mode = values.ScheduleMode },
            ConfigurationPreset = ConfigurationPreset
        };
        await _state.SaveAsync(_settings);
        Message = $"Applied {ConfigurationPreset} preset. Existing server profiles and credentials were preserved.";
    }

    [RelayCommand]
    private async Task RefreshAnalyticsAsync()
    {
        var store = new LocalAnalyticsStore(_state.DirectoryPath);
        var samples = await store.ReadAsync();
        var now = DateTimeOffset.UtcNow;
        AnalyticsWindows.Clear();
        foreach (var metric in new[] { "startup-ms", "server-latency-ms", "sync-ms", "download-bytes", "cache-hit" })
        {
            AnalyticsWindows.Add(LocalAnalyticsStore.Summarize(samples, metric, metric + " · 24 hours", now, TimeSpan.FromHours(24)));
            AnalyticsWindows.Add(LocalAnalyticsStore.Summarize(samples, metric, metric + " · 7 days", now, TimeSpan.FromDays(7)));
            AnalyticsWindows.Add(LocalAnalyticsStore.Summarize(samples, metric, metric + " · 30 days", now, TimeSpan.FromDays(30)));
            AnalyticsWindows.Add(LocalAnalyticsStore.Summarize(samples, metric, metric + " · all retained", now, null));
        }
        AnalyticsSummary = samples.Count == 0
            ? "No local analytics recorded yet. Measurements stay on this computer."
            : $"{samples.Count} local sample(s). No telemetry is transmitted.";
    }

    [RelayCommand]
    private async Task PrepareLaunchAsync()
    {
        var mode = LaunchModes.Normalize(LaunchMode);
        if (mode is LaunchModes.CheckAndLaunch or LaunchModes.SynchronizeAndLaunch or LaunchModes.PrepareServer)
        {
            if (HasFeedAccess()) await CheckInternalAsync(false);
        }
        if (mode is LaunchModes.SynchronizeAndLaunch or LaunchModes.PrepareServer && _plan?.Mods.Any(m => m.NeedsDownload) == true)
        {
            if (!Confirm("Synchronize authorized server mods before continuing?", "Synchronize and Launch"))
                return;
            await SyncAsync();
            if (HasFeedAccess()) await CheckInternalAsync(true);
        }
        bool pending = false;
        try
        {
            if (_profile is { ModsDirectory: not null })
                pending = File.Exists(SyncPaths.Create(_profile.ModsDirectory, _state.DirectoryPath, _settings.Server).Transaction);
        }
        catch (UpdaterException) { }
        var prep = LaunchWorkflow.Prepare(
            mode,
            _game is not null,
            _profile is { Error: null, ModsDirectory: not null },
            Connection == "Feed responding",
            _plan is not null && _snapshot?.Fingerprint == _plan.Server.Fingerprint,
            _plan?.Ready == true,
            _plan?.Mods.Any(m => m.NeedsDownload) == true,
            _plan?.Mods.Any(m => m.Status == ModStatus.PlatformDlc) == true,
            pending,
            Busy && _syncing,
            !string.IsNullOrWhiteSpace(GameVersionNote),
            bypassOptional: mode == LaunchModes.LaunchWithoutChecks);
        LaunchChecks.Clear();
        foreach (var check in prep.Checks) LaunchChecks.Add(check);
        LaunchSummary = prep.Warnings.Count == 0 ? "Pre-launch checks passed." : string.Join(" ", prep.Warnings);
        if (mode == LaunchModes.PrepareServer)
        {
            Message = LaunchSummary;
            return;
        }
        if (!prep.CanLaunch && mode != LaunchModes.LaunchWithoutChecks)
        {
            if (!Confirm(LaunchSummary + "\n\nLaunch anyway with unresolved warnings?", "Launch Farming Simulator 25"))
                return;
        }
        await LaunchAsync();
    }

    [RelayCommand]
    private async Task ExportActivityReportAsync()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export sanitized activity report",
            Filter = "Text (*.txt)|*.txt",
            FileName = $"NanoFS25Updater-activity-{DateTime.Now:yyyyMMdd-HHmmss}.txt"
        };
        if (dialog.ShowDialog() != true) return;
        var text = ActivityExport.BuildReport(_log.Read().Select(e => (e.Time, e.Category, e.Message)));
        await File.WriteAllTextAsync(dialog.FileName, text);
        Message = "Sanitized activity report exported.";
    }

    partial void OnConfigurationPresetChanged(string value) => PreviewPreset(value);
    partial void OnLaunchModeChanged(string value) => NoteSettingsEdited();
    partial void OnAdaptiveConcurrencyChanged(bool value) => NoteSettingsEdited();
    partial void OnIntegrityMonitorEnabledChanged(bool value) => NoteSettingsEdited();
    partial void OnCacheRetentionDaysChanged(string value) => NoteSettingsEdited();
    partial void OnQuietHoursEnabledChanged(bool value) => NoteSettingsEdited();
}
