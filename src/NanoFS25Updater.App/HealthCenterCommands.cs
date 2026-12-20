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
    public ObservableCollection<HealthFinding> HealthFindings { get; } = [];
    public ObservableCollection<IntegrityFinding> IntegrityFindings { get; } = [];
    [ObservableProperty] private string healthOverall = HealthStatuses.Unknown;
    [ObservableProperty] private string healthSummary = "Run a health check to inspect configuration, disk, cache, and recovery state.";
    [ObservableProperty] private HealthFinding? selectedHealthFinding;
    [ObservableProperty] private bool healthEmpty = true;
    [ObservableProperty] private string integritySummary = "Integrity scan has not run.";

    private async Task RefreshHealthAsync()
    {
        bool cacheReadable = true;
        bool backupsReadable = true;
        bool pending = false;
        try
        {
            var shared = SharedModCache.UnderAppData(_state.DirectoryPath).Root;
            cacheReadable = Directory.Exists(shared) || Directory.Exists(_state.DirectoryPath);
            if (_profile is { Error: null, ModsDirectory: not null })
            {
                var paths = SyncPaths.Create(_profile.ModsDirectory, _state.DirectoryPath, _settings.Server);
                backupsReadable = !Directory.Exists(paths.Backups) || Directory.Exists(paths.Backups);
                pending = File.Exists(paths.Transaction);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException)
        {
            cacheReadable = false;
        }

        int errors = 0;
        try { errors = _log.Read().Count(e => e.Category == "error"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException) { }

        var snapshot = new HealthSnapshot(
            SettingsReadable: true,
            SettingsMigrated: _settings.SchemaVersion >= AppState.CurrentSchemaVersion,
            GameDetected: _game is not null,
            ModsDirectoryReady: _profile is { Error: null, ModsDirectory: not null },
            ModsWritable: _profile?.Writable == true || !_writeChecked,
            ProfileValid: !string.IsNullOrWhiteSpace(_settings.Server.Id) && _settings.Server.BaseUrl is not null,
            ServerReachable: Connection == "Feed responding",
            Offline: _offline,
            CacheReadable: cacheReadable,
            BackupsReadable: backupsReadable,
            PendingRecovery: pending,
            FreeBytes: _profile?.FreeBytes ?? FileSafety.FreeSpace(_state.DirectoryPath),
            UpdateServerReachable: !AppUpdateStatus.Contains("could not", StringComparison.OrdinalIgnoreCase)
                && !AppUpdateStatus.Contains("failed", StringComparison.OrdinalIgnoreCase),
            RecentCriticalErrors: errors,
            BackgroundHealthy: !_failed,
            SettingsError: null,
            ModsError: _profile?.Error,
            SafeModeActive: SafeModeActive,
            IntegrationStatus: SafeModeActive ? null : CommunityStatus,
            CommunityConfigured: !string.IsNullOrWhiteSpace(SelectedCommunityId),
            DiscordCredentialPresent: DiscordCredentials.HasWebhook);
        var report = HealthCenter.Evaluate(snapshot);
        HealthFindings.Clear();
        foreach (var finding in report.Findings) HealthFindings.Add(finding);
        HealthOverall = report.Overall;
        HealthEmpty = HealthFindings.Count == 0;
        HealthSummary = $"{report.Overall} · {report.IssueCount} item(s) need review.";
        RefreshDashboardIntelligence();
        await Task.CompletedTask;
    }

    [RelayCommand]
    private Task RefreshHealth() => RefreshHealthAsync();

    [RelayCommand]
    private async Task RepairHealthAsync(HealthFinding? finding)
    {
        finding ??= SelectedHealthFinding;
        if (finding?.RepairAction is not { } action || !HealthCenter.IsSafeRepair(action))
        {
            Message = "Select a health item that offers a repair action.";
            return;
        }
        if (action == "restore-defaults")
        {
            if (!Confirm("Restore default settings? A copy of the current settings file is kept first. Profiles, credentials, caches, and backups are not deleted.", "Restore defaults"))
                return;
        }
        if (action is "recover-transaction" or "restore-defaults")
        {
            if (!Confirm("Create a recovery point and continue with this repair?", "Confirm repair"))
                return;
            await CreateRecoveryPointAsync();
        }

        await RunAsync(async token =>
        {
            switch (action)
            {
                case "revalidate-directory":
                    await DetectAsync(true);
                    Message = _profile?.Error ?? "Directories revalidated.";
                    break;
                case "rebuild-inventory":
                    if (_profile is not { Error: null, ModsDirectory: not null })
                        throw new UpdaterException(_profile?.Error ?? "Select a mods folder first.");
                    await CheckInternalAsync(true);
                    Message = "Inventory index rebuilt from the mods folder.";
                    break;
                case "refresh-metadata":
                    await CheckInternalAsync(false);
                    Message = "Server metadata refreshed.";
                    break;
                case "reverify-cache":
                    await CheckInternalAsync(true);
                    Message = "Cached archives were reverified against the current comparison.";
                    break;
                case "retry-transfers":
                    if (!AllowRetryFailed && !AllowAutomationFileChanges)
                        throw new UpdaterException("Retrying transfers needs authorization in Automation permissions, or start Synchronize yourself.");
                    await SyncAsync();
                    break;
                case "recover-transaction":
                    if (_profile is not { Error: null, ModsDirectory: not null })
                        throw new UpdaterException("Select a mods folder before recovery.");
                    await Task.Run(() => CreateSync().CheckAsync(token), token);
                    Message = File.Exists(SyncPaths.Create(_profile.ModsDirectory, _state.DirectoryPath, _settings.Server).Transaction)
                        ? "Recovery did not clear the journal. Review backups before retrying."
                        : "Interrupted installation recovered and verified.";
                    break;
                case "restore-defaults":
                    var backup = _state.SettingsPath + ".pre-repair.bak";
                    if (File.Exists(_state.SettingsPath))
                    {
                        FileSafety.RejectLinks(_state.SettingsPath);
                        File.Copy(_state.SettingsPath, backup, overwrite: true);
                    }
                    _settings = AppState.Normalize(_settings with
                    {
                        AutoCheck = true,
                        AutoSync = false,
                        Notifications = true,
                        Download = new(),
                        SyncSchedule = new(),
                        AutomationPermissions = new(),
                        ConfigurationPreset = ConfigurationPresets.Custom,
                        LaunchMode = LaunchModes.LaunchGame
                    });
                    await _state.SaveAsync(_settings, token);
                    LoadSettings();
                    await DetectAsync(false);
                    Message = "Default automation and download settings restored. Server profiles, credentials, caches, and backups were kept.";
                    break;
            }
            await RefreshHealthAsync();
            if (action != "restore-defaults")
            {
                bool verified = HealthFindings.FirstOrDefault(f => f.Id == finding.Id)?.Status == HealthStatuses.Healthy
                    || action is "refresh-metadata" or "reverify-cache" or "rebuild-inventory" or "revalidate-directory";
                if (!verified && HealthOverall is HealthStatuses.Critical or HealthStatuses.RequiresAttention)
                    Message += " Repair finished; Health Center still reports issues.";
            }
        });
    }

    [RelayCommand]
    private Task RunIntegrityScanAsync() => RunAsync(async token =>
    {
        if (_profile is not { Error: null, ModsDirectory: not null })
            throw new UpdaterException(_profile?.Error ?? "Select a mods folder first.");
        var paths = SyncPaths.Create(_profile.ModsDirectory, _state.DirectoryPath, _settings.Server);
        var required = _plan?.Mods.Where(m => m.Remote is { IsDlc: false, FileName: not null }).Select(m => m.FileName!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = await IntegrityMonitor.ScanAsync(_profile.ModsDirectory, paths.Hashes, null, required, completeScan: true, token);
        IntegrityFindings.Clear();
        foreach (var finding in result.Findings) IntegrityFindings.Add(finding);
        IntegritySummary = result.Clean
            ? $"Complete scan examined {result.FilesExamined} archive(s); no unexpected changes."
            : $"Complete scan found {result.Findings.Count} issue(s) in {result.FilesExamined} archive(s). Personal files are not replaced automatically.";
        if (!result.Clean)
            SendNotification("Unexpected archive changes", IntegritySummary);
        Message = IntegritySummary;
        _log.Write("verify", IntegritySummary);
    });

    private async Task CreateRecoveryPointAsync()
    {
        try
        {
            var folder = Path.Combine(_state.DirectoryPath, "recovery-points");
            Directory.CreateDirectory(folder);
            var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmss");
            if (File.Exists(_state.SettingsPath))
                File.Copy(_state.SettingsPath, Path.Combine(folder, $"settings-{stamp}.json"), overwrite: false);
            await Task.CompletedTask;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException)
        {
            _log.Write("warning", "A recovery point could not be created.");
        }
    }
}
