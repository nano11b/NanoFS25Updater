using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.App;

public sealed partial class MainViewModel
{
    public ObservableCollection<AppNotification> NotificationCenterItems { get; } = [];
    public ObservableCollection<AutomationRule> AutomationRules { get; } = [];
    public ObservableCollection<AutomationExecution> AutomationHistory { get; } = [];
    [ObservableProperty] private bool notificationCenterEmpty = true;
    [ObservableProperty] private string notificationCenterSummary = "No notifications yet.";
    [ObservableProperty] private string syncScheduleMode = "interval";
    [ObservableProperty] private string syncScheduleHour = "4";
    [ObservableProperty] private string syncScheduleDays = "everyday";
    [ObservableProperty] private string maintenanceStartHour = "";
    [ObservableProperty] private string maintenanceEndHour = "";
    [ObservableProperty] private string syncScheduleDescription = "";
    [ObservableProperty] private AutomationRule? selectedAutomationRule;
    [ObservableProperty] private string automationRuleName = "Check server at startup";
    [ObservableProperty] private string automationTrigger = AutomationTriggers.Startup;
    [ObservableProperty] private string automationAction = AutomationActions.CheckServer;
    [ObservableProperty] private string automationSummary = "No automation rules yet. Rules never run shell commands.";
    [ObservableProperty] private bool automationEmpty = true;
    [ObservableProperty] private bool allowAutomationFileChanges;
    [ObservableProperty] private bool allowScheduledSync;
    [ObservableProperty] private bool allowCacheCleanup;
    [ObservableProperty] private bool allowRetryFailed;
    [ObservableProperty] private string jobStatus = "No background jobs running";
    public string[] SyncScheduleModes { get; } = ["off", "interval", "daily", "weekly"];
    public string[] AutomationTriggersList { get; } = AutomationTriggers.All;
    public string[] AutomationActionsList { get; } = AutomationActions.All;

    private readonly JobCoordinator _jobs = new();
    private readonly HashSet<string> _inFlightRules = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset _sessionStarted = DateTimeOffset.Now;
    private bool _startupAutomationRan;
    private bool _wasOffline;
    private bool _wasGameRunning;
    private string? _lastFingerprint;

    private AutomationRuleStore RuleStore => new(_state.DirectoryPath);
    private ExecutionHistoryStore ExecutionStore => new(_state.DirectoryPath);
    private ScheduledJobStore JobStore => new(_state.DirectoryPath);

    private void LoadAutomationSettings()
    {
        var schedule = SyncScheduleOptions.Normalize(_settings.SyncSchedule);
        SyncScheduleMode = schedule.Mode;
        SyncScheduleHour = schedule.Hour.ToString();
        SyncScheduleDays = schedule.Days;
        MaintenanceStartHour = schedule.MaintenanceStartHour?.ToString() ?? "";
        MaintenanceEndHour = schedule.MaintenanceEndHour?.ToString() ?? "";
        SyncScheduleDescription = SyncScheduleGate.Describe(schedule);
        var permissions = _settings.AutomationPermissions ?? new();
        AllowAutomationFileChanges = permissions.AllowFileChanges;
        AllowScheduledSync = permissions.AllowScheduledSync;
        AllowCacheCleanup = permissions.AllowCacheCleanup;
        AllowRetryFailed = permissions.AllowRetryFailed;
    }

    private SyncScheduleOptions ReadAutomationSettings()
    {
        int hour = int.TryParse(SyncScheduleHour, out var parsedHour) ? parsedHour : 4;
        int? start = int.TryParse(MaintenanceStartHour, out var parsedStart) ? parsedStart : null;
        int? end = int.TryParse(MaintenanceEndHour, out var parsedEnd) ? parsedEnd : null;
        return SyncScheduleOptions.Normalize(new(SyncScheduleMode, hour, SyncScheduleDays, start, end));
    }

    private AutomationPermissions ReadPermissions() => new()
    {
        AllowFileChanges = AllowAutomationFileChanges,
        AllowScheduledSync = AllowScheduledSync,
        AllowCacheCleanup = AllowCacheCleanup,
        AllowRetryFailed = AllowRetryFailed
    };

    private async Task RefreshNotificationCenterAsync()
    {
        var rows = await new NotificationCenterStore(_state.DirectoryPath).ReadAsync();
        NotificationCenterItems.Clear();
        foreach (var row in rows) NotificationCenterItems.Add(row);
        NotificationCenterEmpty = NotificationCenterItems.Count == 0;
        int unread = NotificationPolicy.UnreadCount(NotificationCenterItems);
        NotificationCenterSummary = NotificationCenterEmpty
            ? "No notifications yet. Sync results and server changes appear here."
            : $"{NotificationCenterItems.Count} notification(s) · {unread} unread.";
        OnPropertyChanged(nameof(NotificationCenterEmpty));
    }

    private async Task RefreshAutomationAsync()
    {
        var rules = await RuleStore.LoadAsync();
        if (rules.Count == 0 && _settings.AutomationRules is { Count: > 0 })
            rules = _settings.AutomationRules;
        AutomationRules.Clear();
        foreach (var rule in rules) AutomationRules.Add(rule);
        AutomationEmpty = AutomationRules.Count == 0;
        AutomationSummary = AutomationEmpty
            ? "No automation rules yet. File-changing actions stay off until you authorize them."
            : $"{AutomationRules.Count} rule(s) · {AutomationRules.Count(r => r.Enabled)} enabled.";
        var history = await ExecutionStore.ReadAsync();
        AutomationHistory.Clear();
        foreach (var row in history) AutomationHistory.Add(row);
        RefreshJobStatus();
        OnPropertyChanged(nameof(AutomationEmpty));
    }

    private void RefreshJobStatus()
    {
        var running = _jobs.Running;
        JobStatus = running.Count == 0
            ? "No background jobs running"
            : string.Join(" · ", running.Select(j => j.Name));
    }

    [RelayCommand]
    private Task RefreshNotificationCenter() => RefreshNotificationCenterAsync();

    [RelayCommand]
    private async Task MarkNotificationsReadAsync()
    {
        await new NotificationCenterStore(_state.DirectoryPath).MarkAllReadAsync();
        await RefreshNotificationCenterAsync();
        Message = "Notifications marked as read.";
    }

    [RelayCommand]
    private void OpenNotificationTarget(AppNotification? notification)
    {
        if (notification is null) return;
        var category = NotificationPolicy.CategoryFor(notification.Title, notification.Kind);
        Navigate(NotificationPolicy.PageFor(category));
    }

    [RelayCommand]
    private Task RefreshAutomation() => RefreshAutomationAsync();

    [RelayCommand]
    private async Task AddAutomationRuleAsync()
    {
        var rule = AutomationRule.Normalize(new AutomationRule
        {
            Name = AutomationRuleName,
            Trigger = AutomationTrigger,
            Action = AutomationAction,
            Enabled = false,
            ProfileId = _settings.ActiveProfileId
        });
        var rules = (await RuleStore.LoadAsync()).ToList();
        rules.Add(rule);
        await RuleStore.SaveAsync(rules);
        await RefreshAutomationAsync();
        Message = "Automation rule saved disabled. Enable it after reviewing the action.";
    }

    [RelayCommand]
    private async Task ToggleAutomationRuleAsync(AutomationRule? rule)
    {
        if (rule is null) return;
        var rules = (await RuleStore.LoadAsync()).Select(r =>
            r.Id == rule.Id ? r with { Enabled = !r.Enabled, ConsecutiveFailures = 0, FailureReason = null } : r).ToList();
        await RuleStore.SaveAsync(rules);
        await RefreshAutomationAsync();
        Message = rule.Enabled ? "Rule disabled." : "Rule enabled.";
    }

    [RelayCommand]
    private async Task DeleteAutomationRuleAsync(AutomationRule? rule)
    {
        if (rule is null) return;
        var rules = (await RuleStore.LoadAsync()).Where(r => r.Id != rule.Id).ToList();
        await RuleStore.SaveAsync(rules);
        await RefreshAutomationAsync();
        Message = "Rule deleted.";
    }

    [RelayCommand]
    private async Task TestAutomationRuleAsync(AutomationRule? rule)
    {
        rule ??= SelectedAutomationRule;
        if (rule is null) { Message = "Select a rule to test."; return; }
        var decision = AutomationEngine.Evaluate(rule with { Enabled = true }, BuildAutomationContext(rule.Trigger), ReadPermissions(), _inFlightRules);
        Message = decision.ShouldRun
            ? $"Test: {rule.Name} would run ({decision.Reason})."
            : $"Test: {rule.Name} would not run ({decision.Reason}).";
        await ExecutionStore.AppendAsync(new AutomationExecution(
            Guid.NewGuid().ToString("N"), rule.Id, rule.Name, rule.Trigger, rule.Action,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, decision.ShouldRun ? "Test matched" : "Test skipped",
            decision.ShouldRun ? null : decision.Reason, true));
        await RefreshAutomationAsync();
    }

    [RelayCommand]
    private async Task SaveAutomationPermissionsAsync()
    {
        _settings = _settings with { AutomationPermissions = ReadPermissions() };
        await _state.SaveAsync(_settings);
        Message = "Automation permissions saved. File changes still require a closed game and a live server check.";
    }

    /// <summary>
    /// Desktop dry-run: refresh the plan and summarize without downloading or installing.
    /// </summary>
    [RelayCommand]
    private async Task PreviewSyncAsync()
    {
        if (Busy)
        {
            Message = "Wait for the current operation before previewing synchronization.";
            return;
        }
        if (!HasFeedAccess())
        {
            Message = "Enter the server feed access code in Settings before previewing.";
            return;
        }
        await CheckInternalAsync(false);
        bool configurationReady = _game is not null && _profile is { Error: null, ModsDirectory: not null };
        var summary = SwitchPreview.Summarize(_settings.Server.DisplayName, _plan, configurationReady, _offline);
        await RefreshIntelligentPlanAsync();
        if (!string.IsNullOrWhiteSpace(IntelligentPlanSummary))
            summary += " " + IntelligentPlanSummary;
        Message = "Dry-run: " + summary;
        ShowBanner("Sync preview (dry-run)", summary, _plan?.Ready == true && !_offline ? "Info" : "Warning");
        _log.Write("sync", "Desktop dry-run preview completed.");
        await PersistNotificationAsync("Sync preview (dry-run)", summary, "Info");
    }

    private AutomationContext BuildAutomationContext(string trigger) => new(
        DateTimeOffset.Now,
        trigger,
        _settings.ActiveProfileId,
        Connection == "Feed responding",
        GameDiscovery.IsRunning(),
        _profile?.FreeBytes,
        _plan?.PendingBytes,
        "unknown",
        Busy || _syncing,
        _settings.Notifications,
        _offline,
        _profile is { Error: null, ModsDirectory: not null },
        SyncStatus,
        _lastFingerprint is not null && _snapshot is not null && _lastFingerprint != _snapshot.Fingerprint,
        _plan?.Mods.Any(m => m.Status == ModStatus.Missing) == true,
        AppUpdateStatus.Contains("available", StringComparison.OrdinalIgnoreCase),
        _wasOffline && !_offline,
        _wasGameRunning && !GameDiscovery.IsRunning(),
        Transfers.Any(t => IsFailedTransfer(t.Stage)));

    private async Task RunAutomationTriggerAsync(string trigger)
    {
        var rules = await RuleStore.LoadAsync();
        if (rules.Count == 0) return;
        var context = BuildAutomationContext(trigger);
        foreach (var rule in rules)
        {
            var decision = AutomationEngine.Evaluate(rule, context, ReadPermissions(), _inFlightRules);
            if (!decision.ShouldRun) continue;
            await ExecuteAutomationRuleAsync(rule, trigger, dryRun: false);
        }
    }

    private async Task ExecuteAutomationRuleAsync(AutomationRule rule, string trigger, bool dryRun)
    {
        if (!_jobs.TryBegin(rule.Id, AutomationActions.ChangesFiles(rule.Action) ? "mods" : "background", rule.Name, out var reason))
        {
            Message = reason ?? "Another job is running.";
            return;
        }
        _inFlightRules.Add(rule.Id);
        RefreshJobStatus();
        var started = DateTimeOffset.UtcNow;
        string result = "Succeeded";
        string? failure = null;
        try
        {
            if (dryRun) result = "Test only";
            else await RunAutomationActionAsync(rule.Action);
        }
        catch (Exception error)
        {
            result = "Failed";
            failure = error is UpdaterException ? error.Message : error.GetType().Name;
        }
        finally
        {
            _inFlightRules.Remove(rule.Id);
            _jobs.Finish(rule.Id, result, failure);
            RefreshJobStatus();
        }
        var updated = AutomationEngine.AfterRun(rule, DateTimeOffset.Now, result == "Succeeded", failure);
        var rules = (await RuleStore.LoadAsync()).Select(r => r.Id == rule.Id ? updated : r).ToList();
        await RuleStore.SaveAsync(rules);
        await ExecutionStore.AppendAsync(new AutomationExecution(
            Guid.NewGuid().ToString("N"), rule.Id, rule.Name, trigger, rule.Action,
            started, DateTimeOffset.UtcNow, result, failure, dryRun));
        if (result == "Failed")
            SendNotification("Automation job failed", $"{rule.Name}: {failure}");
        await RefreshAutomationAsync();
    }

    private async Task RunAutomationActionAsync(string action)
    {
        switch (AutomationActions.Normalize(action))
        {
            case AutomationActions.CheckServer:
            case AutomationActions.RefreshManifest:
                await CheckInternalAsync(false);
                break;
            case AutomationActions.VerifyArchives:
                await CheckInternalAsync(true);
                break;
            case AutomationActions.PreparePreview:
                await PreviewSyncAsync();
                break;
            case AutomationActions.SynchronizeAuthorized:
            case AutomationActions.RetryFailed:
                if (!ReadPermissions().Authorizes(action))
                    throw new UpdaterException("Synchronization needs explicit authorization.");
                await SyncAsync();
                break;
            case AutomationActions.CacheMaintenance:
                RefreshStorage();
                if (!AllowCacheCleanup)
                    throw new UpdaterException("Cache cleanup needs explicit authorization.");
                Message = StorageCleanupPreview + " Automatic deletion stays off; confirm cleanup on the Storage page.";
                break;
            case AutomationActions.Notify:
                SendNotification("Automation", "An automation rule sent this notification.");
                break;
            case AutomationActions.ActivityReport:
                RefreshActivity();
                Message = "Activity report refreshed.";
                break;
        }
        await LocalAnalytics.RecordAsync("automation", 1, "run", _settings.ActiveProfileId);
    }

    private LocalAnalyticsStore LocalAnalytics => new(_state.DirectoryPath);

    partial void OnSyncScheduleModeChanged(string value)
    {
        SyncScheduleDescription = SyncScheduleGate.Describe(ReadAutomationSettings());
        NoteSettingsEdited();
    }

    partial void OnSyncScheduleHourChanged(string value)
    {
        SyncScheduleDescription = SyncScheduleGate.Describe(ReadAutomationSettings());
        NoteSettingsEdited();
    }

    partial void OnSyncScheduleDaysChanged(string value)
    {
        SyncScheduleDescription = SyncScheduleGate.Describe(ReadAutomationSettings());
        NoteSettingsEdited();
    }

    partial void OnMaintenanceStartHourChanged(string value)
    {
        SyncScheduleDescription = SyncScheduleGate.Describe(ReadAutomationSettings());
        NoteSettingsEdited();
    }

    partial void OnMaintenanceEndHourChanged(string value)
    {
        SyncScheduleDescription = SyncScheduleGate.Describe(ReadAutomationSettings());
        NoteSettingsEdited();
    }

    partial void OnAllowAutomationFileChangesChanged(bool value) => NoteSettingsEdited();
    partial void OnAllowScheduledSyncChanged(bool value) => NoteSettingsEdited();
    partial void OnAllowCacheCleanupChanged(bool value) => NoteSettingsEdited();
    partial void OnAllowRetryFailedChanged(bool value) => NoteSettingsEdited();
}
