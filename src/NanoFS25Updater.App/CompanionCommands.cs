using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.App;

public sealed partial class MainViewModel
{
    public ObservableCollection<CompatibilityFinding> CompatibilityFindings { get; } = [];
    public ObservableCollection<InspectorFinding> InspectorFindings { get; } = [];
    public ObservableCollection<GameLogEntry> GameLogEntries { get; } = [];
    public ObservableCollection<GameLogGroup> GameLogGroups { get; } = [];
    public ObservableCollection<ServerComparisonRow> ServerComparisonRows { get; } = [];
    public ObservableCollection<RecoveryItem> RecoveryItems { get; } = [];
    public string[] GameLogSeverities { get; } = ["All", "Error", "Warning", "Info"];
    public string[] ComparisonProfileNames => (_settings.Profiles ?? [_settings.Server]).Select(p => p.DisplayName ?? p.Id).ToArray();

    [ObservableProperty] private string compatibilitySummary = "Run a compatibility check after scanning local mods.";
    [ObservableProperty] private bool compatibilityEmpty = true;
    [ObservableProperty] private string inspectorPath = "";
    [ObservableProperty] private string inspectorSummary = "Select a local ZIP to inspect it without extracting or rewriting the archive.";
    [ObservableProperty] private string inspectorTitle = "—";
    [ObservableProperty] private string inspectorVersion = "—";
    [ObservableProperty] private string inspectorAuthor = "—";
    [ObservableProperty] private string inspectorChecksum = "—";
    [ObservableProperty] private string inspectorDependencies = "None declared";
    [ObservableProperty] private bool inspectorEmpty = true;
    [ObservableProperty] private string gameLogPath = "";
    [ObservableProperty] private string gameLogSummary = "Locate the FS25 log or choose a file. Logs are never uploaded.";
    [ObservableProperty] private string gameLogSearch = "";
    [ObservableProperty] private string gameLogSeverity = "All";
    [ObservableProperty] private string gameLogModFilter = "";
    [ObservableProperty] private bool gameLogEmpty = true;
    [ObservableProperty] private string comparisonLeft = "";
    [ObservableProperty] private string comparisonRight = "";
    [ObservableProperty] private string comparisonSummary = "Compare two configured servers using cached snapshots.";
    [ObservableProperty] private string comparisonShared = "";
    [ObservableProperty] private string recoverySummary = "Open Recovery Center to review restore points and pending journals.";
    [ObservableProperty] private bool recoveryEmpty = true;
    [ObservableProperty] private string launcherSummary = "Launch uses the existing FS25 discovery and launch modes. Multiplayer join stays manual.";
    [ObservableProperty] private string safeModeBanner = "";
    [ObservableProperty] private bool safeModeActive;
    [ObservableProperty] private bool hideDashboardCommunity;
    [ObservableProperty] private bool hideDashboardEvents;
    [ObservableProperty] private bool hideDashboardHealth;
    [ObservableProperty] private bool hideDashboardStorage;
    [ObservableProperty] private string dashboardEvents = "No upcoming events.";
    [ObservableProperty] private string dashboardStorage = "Storage has not been measured yet.";
    [ObservableProperty] private string dashboardDownloads = "No downloads running";

    private GameLogReport? _gameLogReport;
    private SafeModeState _safeMode = SafeModeState.Off;

    internal void ApplySafeMode(SafeModeState state)
    {
        _safeMode = state;
        SafeModeActive = state.Active;
        SafeModeBanner = state.Active ? state.Reason + " Optional integrations, holiday lights, and background automation are paused. Settings and mods are unchanged." : "";
    }

    public bool ShowDashboardCommunity => DashboardCards.Visible(_settings.HiddenDashboardCards, "community");
    public bool ShowDashboardEvents => DashboardCards.Visible(_settings.HiddenDashboardCards, "events");
    public bool ShowDashboardHealth => DashboardCards.Visible(_settings.HiddenDashboardCards, "health");
    public bool ShowDashboardStorage => DashboardCards.Visible(_settings.HiddenDashboardCards, "storage");

    private void LoadDashboardCardSettings()
    {
        var hidden = DashboardCards.NormalizeHidden(_settings.HiddenDashboardCards);
        HideDashboardCommunity = hidden.Contains("community");
        HideDashboardEvents = hidden.Contains("events");
        HideDashboardHealth = hidden.Contains("health");
        HideDashboardStorage = hidden.Contains("storage");
        OnPropertyChanged(nameof(ShowDashboardCommunity));
        OnPropertyChanged(nameof(ShowDashboardEvents));
        OnPropertyChanged(nameof(ShowDashboardHealth));
        OnPropertyChanged(nameof(ShowDashboardStorage));
        OnPropertyChanged(nameof(ComparisonProfileNames));
        var profiles = _settings.Profiles ?? [_settings.Server];
        if (string.IsNullOrWhiteSpace(ComparisonLeft)) ComparisonLeft = profiles[0].DisplayName ?? profiles[0].Id;
        if (string.IsNullOrWhiteSpace(ComparisonRight))
            ComparisonRight = (profiles.Count > 1 ? profiles[1] : profiles[0]).DisplayName ?? profiles[0].Id;
        RefreshDashboardCompanion();
    }

    private IReadOnlyList<string> ReadHiddenDashboardCards()
    {
        var hidden = new List<string>();
        if (HideDashboardCommunity) hidden.Add("community");
        if (HideDashboardEvents) hidden.Add("events");
        if (HideDashboardHealth) hidden.Add("health");
        if (HideDashboardStorage) hidden.Add("storage");
        return DashboardCards.NormalizeHidden(hidden);
    }

    private void RefreshDashboardCompanion()
    {
        DashboardDownloads = TransferSummary;
        DashboardStorage = StorageTotal == "—" ? "Open Storage to measure local disk use." : "Tracked storage " + StorageTotal + " · free " + StorageFree;
        try
        {
            var events = EventRows.Take(3).Select(e => e.Name + " · " + e.When).ToArray();
            DashboardEvents = events.Length == 0 ? "No upcoming events." : string.Join(Environment.NewLine, events);
        }
        catch (Exception) { DashboardEvents = "Events are unavailable."; }
        LauncherSummary = $"{LocalGame}. Launch mode: {LaunchModes.Label(LaunchMode)}. {Readiness}";
    }

    [RelayCommand]
    private async Task RefreshCompatibilityAsync()
    {
        var descriptors = new List<ModDescriptorInfo>();
        if (_profile is { Error: null, ModsDirectory: not null })
        {
            foreach (var row in _mods.Where(m => m.Local is not null))
            {
                var path = Path.Combine(_profile.ModsDirectory, row.FileName);
                if (File.Exists(path))
                    descriptors.Add(await ModDescriptor.ReadAsync(path, row.FileName));
            }
        }
        var report = CompatibilityAnalyzer.Analyze(_mods.ToArray(), descriptors, LocalGameVersion, GameVersion);
        CompatibilityFindings.Clear();
        foreach (var finding in report.Findings) CompatibilityFindings.Add(finding);
        CompatibilitySummary = report.Summary;
        CompatibilityEmpty = report.Findings.Count == 0;
    }

    [RelayCommand]
    private async Task InspectSelectedArchiveAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Inspect a local mod ZIP",
            Filter = "Mod archives (*.zip)|*.zip",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;
        await InspectArchiveAsync(dialog.FileName);
    }

    private async Task InspectArchiveAsync(string path)
    {
        var inspection = await ModInspector.InspectAsync(path);
        InspectorPath = inspection.Path;
        InspectorTitle = inspection.Descriptor.Title ?? inspection.FileName;
        InspectorVersion = inspection.Descriptor.Version ?? "Unknown";
        InspectorAuthor = inspection.Descriptor.Author ?? "Not declared";
        InspectorChecksum = inspection.Sha256 ?? "Unavailable";
        InspectorDependencies = inspection.Descriptor.Dependencies.Count == 0
            ? "None declared"
            : string.Join(", ", inspection.Descriptor.Dependencies);
        InspectorFindings.Clear();
        foreach (var finding in inspection.Findings) InspectorFindings.Add(finding);
        InspectorSummary = $"{inspection.FileName} · {inspection.SizeLabel} · {inspection.EntryCount} entries. Lua files are listed and never executed.";
        InspectorEmpty = false;
    }

    [RelayCommand]
    private async Task LocateGameLogAsync()
    {
        if (_profile is not { Error: null }) throw new UpdaterException("Select an FS25 profile before locating the game log.");
        var log = GameLogAnalyzer.LocateNewest(_profile.Directory)
            ?? throw new UpdaterException("No FS25 log.txt or archived log was found for this profile.");
        GameLogPath = log.FullName;
        await AnalyzeGameLogAsync();
    }

    [RelayCommand]
    private async Task ChooseGameLogAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose an FS25 log",
            Filter = "Log files (*.txt)|*.txt|All files (*.*)|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;
        GameLogPath = dialog.FileName;
        await AnalyzeGameLogAsync();
    }

    [RelayCommand]
    private async Task AnalyzeGameLogAsync()
    {
        if (string.IsNullOrWhiteSpace(GameLogPath)) throw new UpdaterException("Locate or choose a log file first.");
        _gameLogReport = await GameLogAnalyzer.AnalyzeFileAsync(GameLogPath);
        ApplyGameLogFilter();
        GameLogSummary = _gameLogReport.Summary;
    }

    [RelayCommand]
    private void FilterGameLog() => ApplyGameLogFilter();

    private void ApplyGameLogFilter()
    {
        GameLogEntries.Clear();
        GameLogGroups.Clear();
        if (_gameLogReport is null) { GameLogEmpty = true; return; }
        foreach (var group in _gameLogReport.Groups) GameLogGroups.Add(group);
        foreach (var entry in GameLogAnalyzer.Filter(_gameLogReport.Entries, GameLogSearch, GameLogSeverity, GameLogModFilter))
            GameLogEntries.Add(entry);
        GameLogEmpty = GameLogEntries.Count == 0;
    }

    [RelayCommand]
    private async Task ExportGameLogAsync()
    {
        if (_gameLogReport is null) throw new UpdaterException("Analyze a log before exporting a sanitized report.");
        var dialog = new SaveFileDialog
        {
            Title = "Export sanitized game log report",
            Filter = "Text files (*.txt)|*.txt",
            FileName = "NanoFS25Updater-game-log.txt"
        };
        if (dialog.ShowDialog() != true) return;
        await File.WriteAllTextAsync(dialog.FileName, GameLogAnalyzer.ExportRedacted(_gameLogReport));
        Message = "Sanitized game log report saved. The original log was not uploaded.";
    }

    [RelayCommand]
    private async Task CompareServersAsync()
    {
        var profiles = _settings.Profiles ?? [_settings.Server];
        var left = profiles.FirstOrDefault(p => (p.DisplayName ?? p.Id).Equals(ComparisonLeft, StringComparison.OrdinalIgnoreCase)) ?? profiles[0];
        var right = profiles.FirstOrDefault(p => (p.DisplayName ?? p.Id).Equals(ComparisonRight, StringComparison.OrdinalIgnoreCase)) ?? profiles[0];
        var leftSnap = await ManifestStore.ReadAsync(_state.DirectoryPath, left);
        var rightSnap = await ManifestStore.ReadAsync(_state.DirectoryPath, right);
        var report = ServerComparison.Compare(leftSnap, rightSnap, left.DisplayName ?? left.Id, right.DisplayName ?? right.Id);
        ServerComparisonRows.Clear();
        foreach (var row in report.Rows) ServerComparisonRows.Add(row);
        ComparisonSummary = report.Summary;
        ComparisonShared = report.SharedMods.Count == 0
            ? "No shared archives in the cached lists."
            : $"{report.SharedMods.Count} shared · {ByteFormatter.Format(report.SharedBytes)} · left-only {report.LeftOnlyMods.Count} · right-only {report.RightOnlyMods.Count}";
    }

    [RelayCommand]
    private async Task RefreshRecoveryAsync()
    {
        bool pending = false;
        try
        {
            if (_profile is { Error: null, ModsDirectory: not null })
                pending = File.Exists(SyncPaths.Create(_profile.ModsDirectory, _state.DirectoryPath, _settings.Server).Transaction);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException) { }

        if (Backups.Count == 0) await LoadBackupsAsync();
        int damaged = Backups.Count(b => b.Integrity is "Checksum mismatch" or "Missing" or "Invalid" or "Unreadable");
        bool settingsBackup = Directory.EnumerateFiles(_state.DirectoryPath, "settings.json.schema*.bak").Any();
        var report = RecoveryCenter.Build(pending, Backups.ToArray(), settingsBackup, damaged);
        RecoveryItems.Clear();
        foreach (var item in report.Items) RecoveryItems.Add(item);
        RecoverySummary = report.Summary;
        RecoveryEmpty = report.Items.Count == 0;
    }
}
