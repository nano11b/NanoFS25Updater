using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.App;

public sealed partial class MainViewModel
{
    public ObservableCollection<AppNotification> NotificationCenterItems { get; } = [];
    [ObservableProperty] private bool notificationCenterEmpty = true;
    [ObservableProperty] private string notificationCenterSummary = "No notifications yet.";
    [ObservableProperty] private string syncScheduleMode = "interval";
    [ObservableProperty] private string syncScheduleHour = "4";
    [ObservableProperty] private string syncScheduleDays = "everyday";
    [ObservableProperty] private string maintenanceStartHour = "";
    [ObservableProperty] private string maintenanceEndHour = "";
    [ObservableProperty] private string syncScheduleDescription = "";
    public string[] SyncScheduleModes { get; } = ["off", "interval", "daily", "weekly"];

    private void LoadAutomationSettings()
    {
        var schedule = SyncScheduleOptions.Normalize(_settings.SyncSchedule);
        SyncScheduleMode = schedule.Mode;
        SyncScheduleHour = schedule.Hour.ToString();
        SyncScheduleDays = schedule.Days;
        MaintenanceStartHour = schedule.MaintenanceStartHour?.ToString() ?? "";
        MaintenanceEndHour = schedule.MaintenanceEndHour?.ToString() ?? "";
        SyncScheduleDescription = SyncScheduleGate.Describe(schedule);
    }

    private SyncScheduleOptions ReadAutomationSettings()
    {
        int hour = int.TryParse(SyncScheduleHour, out var parsedHour) ? parsedHour : 4;
        int? start = int.TryParse(MaintenanceStartHour, out var parsedStart) ? parsedStart : null;
        int? end = int.TryParse(MaintenanceEndHour, out var parsedEnd) ? parsedEnd : null;
        return SyncScheduleOptions.Normalize(new(SyncScheduleMode, hour, SyncScheduleDays, start, end));
    }

    private async Task RefreshNotificationCenterAsync()
    {
        var rows = await new NotificationCenterStore(_state.DirectoryPath).ReadAsync();
        NotificationCenterItems.Clear();
        foreach (var row in rows) NotificationCenterItems.Add(row);
        NotificationCenterEmpty = NotificationCenterItems.Count == 0;
        int unread = NotificationCenterItems.Count(n => !n.Read);
        NotificationCenterSummary = NotificationCenterEmpty
            ? "No notifications yet. Sync results and server changes appear here."
            : $"{NotificationCenterItems.Count} notification(s) · {unread} unread.";
        OnPropertyChanged(nameof(NotificationCenterEmpty));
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
        Message = "Dry-run: " + summary;
        ShowBanner("Sync preview (dry-run)", summary, _plan?.Ready == true && !_offline ? "Info" : "Warning");
        _log.Write("sync", "Desktop dry-run preview completed.");
        await PersistNotificationAsync("Sync preview (dry-run)", summary, "Info");
    }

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
}
