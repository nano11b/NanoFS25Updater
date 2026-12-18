using System;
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
    public ObservableCollection<ServerHistoryWindowSummary> ServerHistoryWindows { get; } = [];
    public ObservableCollection<ServerChangeEvent> ServerChangeEvents { get; } = [];
    public ObservableCollection<ReadinessCheckItem> ReadinessChecklist { get; } = [];
    [ObservableProperty] private string serverHistoryHonesty = "History records checks while this app is running — not guaranteed server uptime.";
    [ObservableProperty] private bool serverHistoryEmpty = true;
    [ObservableProperty] private bool serverChangesEmpty = true;
    private int? _lastLatencyMs;
    private ServerHistoryStore HistoryStore => new(_state.DirectoryPath);

    private async Task RecordServerObservationAsync(ServerSnapshot? snapshot, bool online, string? note = null)
    {
        try
        {
            var observation = new ServerObservation(
                DateTimeOffset.UtcNow,
                _settings.ActiveProfileId,
                online,
                online ? _lastLatencyMs : null,
                snapshot?.Players,
                snapshot?.Slots,
                snapshot?.Map,
                snapshot?.Version,
                snapshot?.ManifestAvailable == true ? snapshot.Fingerprint : null,
                note);
            await HistoryStore.AppendAsync(observation);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException)
        {
            _log.Write("warning", $"Server history append failed: {ex.Message}");
        }
    }

    private async Task RefreshServerIntelligenceAsync()
    {
        var rows = await HistoryStore.ReadAsync(_settings.ActiveProfileId, limit: 800);
        var now = DateTimeOffset.UtcNow;
        ServerHistoryWindows.Clear();
        foreach (var summary in new[]
                 {
                     ServerHistoryStore.Summarize(rows, "24 hours", now, TimeSpan.FromHours(24)),
                     ServerHistoryStore.Summarize(rows, "7 days", now, TimeSpan.FromDays(7)),
                     ServerHistoryStore.Summarize(rows, "30 days", now, TimeSpan.FromDays(30))
                 })
            ServerHistoryWindows.Add(summary);
        ServerHistoryEmpty = rows.Count == 0;
        ServerHistoryHonesty = rows.Count == 0
            ? "No history yet. Check the server to start recording observations."
            : (ServerHistoryWindows.FirstOrDefault()?.HonestyNote
               ?? "History records checks while this app is running — not guaranteed server uptime.");

        ServerChangeEvents.Clear();
        foreach (var change in ServerHistoryStore.DetectChanges(rows).Take(20))
            ServerChangeEvents.Add(change);
        ServerChangesEmpty = ServerChangeEvents.Count == 0;
        OnPropertyChanged(nameof(ServerHistoryEmpty));
        OnPropertyChanged(nameof(ServerChangesEmpty));
        RefreshReadinessChecklist();
    }

    private void RefreshReadinessChecklist()
    {
        bool configurationReady = _game is not null && _profile is { Error: null, ModsDirectory: not null };
        bool manifestCurrent = _plan is not null && _plan.Server.ManifestAvailable
            && _snapshot?.Fingerprint == _plan.Server.Fingerprint;
        bool planReady = _plan?.Ready == true && Connection == "Feed responding";
        bool needsDownload = _plan?.Mods.Any(m => m.NeedsDownload) == true;
        bool dlcRequired = _plan?.Mods.Any(m => m.Status == ModStatus.PlatformDlc) == true;
        var items = ReadinessCheckItem.Build(
            ReadinessState,
            configurationReady,
            HasFeedAccess(),
            _offline,
            manifestCurrent,
            planReady,
            needsDownload,
            dlcRequired,
            GameDiscovery.IsRunning());
        ReadinessChecklist.Clear();
        foreach (var item in items) ReadinessChecklist.Add(item);
    }

    [RelayCommand]
    private Task RefreshServerIntelligence() => RefreshServerIntelligenceAsync();
}
