using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.App;

public sealed record Navigation(string Name, string Icon, string Group = "");
public sealed record NavigationGroup(string Key, IReadOnlyList<Navigation> Items);
public sealed record LocationRow(string Name, string Value, string Target);
public sealed record DownloadRow(string Name, string Stage, string Transfer, string Speed, string Eta, double Progress);

public sealed partial class MainViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly GameDiscovery _discovery;
    private readonly UpdaterServices _updater;
    private readonly ActivityLog _log;
    private readonly ApplicationUpdates _updates;
    private AppSettings _settings = new();
    private GameInstallation? _game;
    private GameProfile? _profile;
    private SyncPlan? _plan;
    private ServerSnapshot? _snapshot;
    private ServerSnapshot? _previous;
    private CancellationTokenSource? _work;
    private DateTimeOffset _nextFull, _nextStatus, _nextMap;
    private bool _polling, _syncing, _paused, _failed, _syncFailed;
    private int _networkFailures;
    private readonly ObservableCollection<ModComparison> _mods = [];
    private readonly Dictionary<string, TransferProgress> _transfers = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(4) };
    // Keep CollectionViewSource alive: discarding it lets WPF detach the view and Refresh() throws NRE.
    private readonly CollectionViewSource _activeDownloadsSource = new();
    private readonly CollectionViewSource _pendingDownloadsSource = new();
    private readonly CollectionViewSource _failedDownloadsSource = new();
    private readonly CollectionViewSource _downloadHistorySource = new();
    private readonly Dictionary<string, DateTimeOffset> _notificationDedupe = new(StringComparer.OrdinalIgnoreCase);

    public MainViewModel(AppState state, GameDiscovery discovery, UpdaterServices updater, ActivityLog log, ApplicationUpdates updates)
    {
        _state = state;
        _discovery = discovery;
        _updater = updater;
        _log = log;
        _updates = updates;
        Mods = CollectionViewSource.GetDefaultView(_mods);
        Mods.Filter = item => item is ModComparison row && Matches(row);
        _activeDownloadsSource.Source = Transfers;
        ActiveDownloads = _activeDownloadsSource.View;
        ActiveDownloads.Filter = item => item is DownloadRow row && row.Stage is "Downloading" or "Installing" or "Paused";
        _pendingDownloadsSource.Source = Transfers;
        PendingDownloads = _pendingDownloadsSource.View;
        PendingDownloads.Filter = item => item is DownloadRow row && row.Stage == "Queued";
        _failedDownloadsSource.Source = Transfers;
        FailedDownloads = _failedDownloadsSource.View;
        FailedDownloads.Filter = item => item is DownloadRow row && IsFailedTransfer(row.Stage);
        _downloadHistorySource.Source = Transfers;
        DownloadHistory = _downloadHistorySource.View;
        DownloadHistory.Filter = item => item is DownloadRow row
            && !IsActiveTransfer(row.Stage) && !IsFailedTransfer(row.Stage);
        FilteredBackups = CollectionViewSource.GetDefaultView(Backups);
        FilteredBackups.Filter = item => item is BackupRecord row && MatchesBackup(row);
        FilteredActivity = CollectionViewSource.GetDefaultView(Activity);
        FilteredActivity.Filter = item => item is ActivityLog.Event row
            && ActivityStatuses.Matches(row.Category, row.Message, ActivityFilter, ActivitySearch);
        EnsureServerBrowserView();
        EnsureModLibraryView();
        _timer.Tick += async (_, _) => await PollAsync();
    }

    public event Action<string, string>? Notify;
    public event Action? TrayChanged, ExitRequested;
    public bool CanHide => _settings.Tray && _settings.MinimizeToTray;
    public bool TrayEnabled => _settings.Tray;
    public string VersionLabel => $"Version {ApplicationUpdates.CurrentVersion}";
    public string DiagnosticsOs => Environment.OSVersion.VersionString;
    public string PublisherVersion => $"Seven Labs · {VersionLabel}";
    public string? EnteredCode { private get; set; }
    public IReadOnlyList<Navigation> NavigationItems { get; } =
    [
        new("Dashboard", "\uE80F", "Home"),
        new("Game Launcher", "\uE7FC", "Home"),
        new("Servers", "\uE8F1", "Servers"),
        new("Server", "\uE968", "Servers"),
        new("Server Comparison", "\uE8AB", "Servers"),
        new("Mod Manager", "\uE8A9", "Mods"),
        new("Mod Library", "\uE8CE", "Mods"),
        new("Compatibility", "\uE9D5", "Mods"),
        new("Downloads", "\uE896", "Mods"),
        new("Community Hub", "\uE716", "Community"),
        new("Announcements", "\uE789", "Community"),
        new("Events", "\uE787", "Community"),
        new("Automation", "\uE945", "Automation"),
        new("Scheduler", "\uE787", "Automation"),
        new("Notifications", "\uEA8F", "Automation"),
        new("Game Log Analyzer", "\uE9F9", "Tools"),
        new("Mod Inspector", "\uE721", "Tools"),
        new("Health Center", "\uE95E", "Tools"),
        new("Backups", "\uE8B7", "Management"),
        new("Recovery Center", "\uE777", "Management"),
        new("Storage", "\uEDA2", "Management"),
        new("Activity", "\uE823", "Management"),
        new("Statistics", "\uE9D2", "Management"),
        new("Settings", "\uE713", "Application"),
        new("Help and Support", "\uE897", "Application"),
        new("About", "\uE946", "Application")
    ];
    public IReadOnlyList<NavigationGroup> NavigationGroups { get; } =
    [
        new("Home", [new("Dashboard", "\uE80F", "Home"), new("Game Launcher", "\uE7FC", "Home")]),
        new("Servers", [
            new("Servers", "\uE8F1", "Servers"), new("Server", "\uE968", "Servers"),
            new("Server Comparison", "\uE8AB", "Servers")
        ]),
        new("Mods", [
            new("Mod Manager", "\uE8A9", "Mods"), new("Mod Library", "\uE8CE", "Mods"),
            new("Compatibility", "\uE9D5", "Mods"), new("Downloads", "\uE896", "Mods")
        ]),
        new("Community", [
            new("Community Hub", "\uE716", "Community"), new("Announcements", "\uE789", "Community"),
            new("Events", "\uE787", "Community")
        ]),
        new("Automation", [
            new("Automation", "\uE945", "Automation"), new("Scheduler", "\uE787", "Automation"),
            new("Notifications", "\uEA8F", "Automation")
        ]),
        new("Tools", [
            new("Game Log Analyzer", "\uE9F9", "Tools"), new("Mod Inspector", "\uE721", "Tools"),
            new("Health Center", "\uE95E", "Tools")
        ]),
        new("Management", [
            new("Backups", "\uE8B7", "Management"), new("Recovery Center", "\uE777", "Management"),
            new("Storage", "\uEDA2", "Management"), new("Activity", "\uE823", "Management"),
            new("Statistics", "\uE9D2", "Management")
        ]),
        new("Application", [
            new("Settings", "\uE713", "Application"), new("Help and Support", "\uE897", "Application"),
            new("About", "\uE946", "Application")
        ])
    ];
    // Flat list kept for smoke tests and any code that still enumerates NavigationItems.
    public string[] Filters { get; } =
    [
        "All mods", "Needs attention", "Missing", "Updates", "Verified", "Corrupted",
        "Personal", "No longer required", "Unverified and DLC"
    ];
    public string[] SettingsCategories { get; } =
    [
        "General", "Appearance", "Farming Simulator 25", "Server Profiles", "Downloads",
        "Synchronization", "Backups and Storage", "Notifications", "Privacy and Integrations",
        "Application Updates", "Advanced", "Diagnostics"
    ];
    public string[] ActivityFilters { get; } = ["All events", "Errors", "Warnings", "Info"];
    public ICollectionView Mods { get; }
    public ObservableCollection<DownloadRow> Transfers { get; } = [];
    public ICollectionView ActiveDownloads { get; }
    public ICollectionView PendingDownloads { get; }
    public ICollectionView FailedDownloads { get; }
    public ICollectionView DownloadHistory { get; }
    public ObservableCollection<BackupRecord> Backups { get; } = [];
    public ICollectionView FilteredBackups { get; }
    public ObservableCollection<ActivityLog.Event> Activity { get; } = [];
    public ICollectionView FilteredActivity { get; }
    public ObservableCollection<LocationRow> Locations { get; } = [];
    public ObservableCollection<ModComparison> Attention { get; } = [];
    public ObservableCollection<string> ConnectionHistory { get; } = [];

    [ObservableProperty] private string page = "Dashboard";
    [ObservableProperty] private bool sidebarExpanded = true;
    [ObservableProperty] private bool busy;
    [ObservableProperty] private string message = "Checking your FS25 installation…";
    [ObservableProperty] private string readiness = "Configuration required";
    [ObservableProperty] private ReadinessState readinessState = ReadinessState.ConfigurationRequired;
    [ObservableProperty] private string serverStatus = "Server not checked";
    [ObservableProperty] private string syncStatus = "Configuration required";
    [ObservableProperty] private string downloadStatus = "No active downloads";
    [ObservableProperty] private string gameInstallStatus = "Detecting";
    [ObservableProperty] private string applicationUpdateStatus = "Application update not checked";
    [ObservableProperty] private StatusTone readinessTone = StatusTone.Warning;
    [ObservableProperty] private StatusTone serverTone = StatusTone.Neutral;
    [ObservableProperty] private StatusTone syncTone = StatusTone.Warning;
    [ObservableProperty] private StatusTone downloadTone = StatusTone.Neutral;
    [ObservableProperty] private StatusTone gameInstallTone = StatusTone.Neutral;
    [ObservableProperty] private StatusTone applicationUpdateTone = StatusTone.Neutral;
    [ObservableProperty] private string connection = "Unchecked";
    [ObservableProperty] private string serverName = "Impulse101 - NYC";
    [ObservableProperty] private string mapName = "Waiting for server";
    [ObservableProperty] private string players = "—";
    [ObservableProperty] private string gameVersion = "—";
    [ObservableProperty] private string localGameVersion = "—";
    [ObservableProperty] private string gameVersionNote = "";
    private bool _offline;
    [ObservableProperty] private string inGameTime = "—";
    [ObservableProperty] private string lastCheck = "Never";
    [ObservableProperty] private string serverLatency = "Not measured";
    [ObservableProperty] private string feedFreshness = "Unchecked";
    [ObservableProperty] private bool serverDataStale;
    [ObservableProperty] private string lastSync = "Never";
    [ObservableProperty] private string required = "—";
    [ObservableProperty] private string verified = "—";
    [ObservableProperty] private string missing = "—";
    [ObservableProperty] private string outdated = "—";
    [ObservableProperty] private string pendingSize = "Unknown";
    [ObservableProperty] private string localGame = "Detecting FS25";
    [ObservableProperty] private string localMods = "Select your FS25 profile";
    [ObservableProperty] private string localHealth = "Unchecked";
    [ObservableProperty] private string changeSummary = "Check for updates to compare your local mods.";
    [ObservableProperty] private string mapStatus = "Preview unavailable";
    [ObservableProperty] private ImageSource? mapImage;
    [ObservableProperty] private string transferSummary = "No downloads running";
    [ObservableProperty] private double totalProgress;
    [ObservableProperty] private bool indeterminate;
    [ObservableProperty] private bool showTransferProgress;
    [ObservableProperty] private bool modsEmpty = true;
    [ObservableProperty] private int transferRevision;
    [ObservableProperty] private string search = "";
    [ObservableProperty] private string filter = "All mods";
    [ObservableProperty] private ModComparison? selectedMod;
    [ObservableProperty] private BackupRecord? selectedBackup;
    [ObservableProperty] private string backupSearch = "";
    [ObservableProperty] private string backupSummary = "No backups loaded";
    [ObservableProperty] private bool backupsEmpty = true;
    [ObservableProperty] private string activitySearch = "";
    [ObservableProperty] private string activityFilter = "All events";
    [ObservableProperty] private bool activityEmpty = true;
    [ObservableProperty] private string settingsCategory = "General";
    [ObservableProperty] private string bannerTitle = "";
    [ObservableProperty] private string bannerText = "";
    [ObservableProperty] private string bannerKind = "Info";
    [ObservableProperty] private bool bannerVisible;
    [ObservableProperty] private string serverCapability = "Check the server to discover public download routes.";
    [ObservableProperty] private bool hasUnsavedSettings;
    [ObservableProperty] private bool settingsActionsEnabled = true;
    [ObservableProperty] private bool settingsStatusFailed;
    [ObservableProperty] private string settingsStatus = "";
    [ObservableProperty] private string gameDetectionStatus = "Not checked";
    [ObservableProperty] private string detectedGamePath = "";
    [ObservableProperty] private bool showDetectedGamePath;
    [ObservableProperty] private string profileDetectionStatus = "Not checked";
    [ObservableProperty] private string configurationFilePath = "";
    [ObservableProperty] private string configurationFileDisplay = "Not available";
    [ObservableProperty] private string activeModsPath = "";
    [ObservableProperty] private string activeModsDisplay = "Not available";
    [ObservableProperty] private string modsDetectionStatus = "Not checked";
    [ObservableProperty] private string storageFreeSpace = "Unknown";
    [ObservableProperty] private string storageProfile = "Not selected";
    [ObservableProperty] private string storageAccess = "Unchecked";
    [ObservableProperty] private string storageWrite = "Unchecked";
    [ObservableProperty] private string settingsProtocol = "Not set";
    [ObservableProperty] private string settingsConnectionStatus = "Not tested";
    [ObservableProperty] private string settingsConnectionDetail = "The server has not been checked.";
    [ObservableProperty] private bool settingsAddressInvalid;
    [ObservableProperty] private string settingsAddressError = "";
    [ObservableProperty] private bool canOpenGame;
    [ObservableProperty] private bool canOpenProfile;
    [ObservableProperty] private bool canOpenMods;
    private bool _loadingSettings;
    private bool _writeChecked;
    private bool _connectionTested;
    private string? _settingsBaseline;
    private string? _backupsFolder;

    public string Transport => _settings.Server.CommunityFeed is not null ? "Server status over HTTPS · mod downloads over HTTP"
        : _settings.Server.BaseUrl.Scheme == "https" ? "HTTPS with certificate validation"
        : "Unencrypted HTTP · checksums confirm compatibility only";

    public void NoteStartup(string milestone) => _log.Write("startup", milestone);

    public void ReportShellRenderFailure()
    {
        ShowBanner(
            "Display problem",
            "The updater window opened but the interface did not render. Try disabling Holiday lighting under Settings → Appearance, or restart Windows graphics drivers.",
            "Error");
    }

    public async Task InitializeAsync()
    {
        var startupClock = System.Diagnostics.Stopwatch.StartNew();
        _sessionStarted = DateTimeOffset.Now;
        _log.Write("startup", "Updater started.");
        try
        {
            _settings = await _state.LoadAsync();
            _log.Write("startup", "Settings loaded.");
            ApplySafeMode(SafeMode.Detect(Environment.GetCommandLineArgs()));
            LoadSettings();
            LoadDashboardCardSettings();
            if (SafeModeActive) ShowBanner("Safe mode", SafeModeBanner, "Warning");
            _log.Write("startup", $"Theme initialized ({Theme}).");
            await DetectAsync(false);
            _log.Write("startup", "Game and profile detection finished.");
            await LoadCachedMapAsync(CancellationToken.None);
            await LoadHistoryAsync();
            await RefreshAutomationAsync();
            await RefreshSchedulerAsync();
            await RefreshHealthAsync();
            if (SafeMode.AllowsCommunityRefresh(_safeMode)) await LoadCommunityAsync();
            else CommunityStatus = "Community refresh is paused while safe mode is active.";
            _previous = await ReadPreviousManifestAsync();
            if (!_settings.SetupComplete) { Navigate("Setup"); Message = "Follow setup to locate FS25 and connect to your server."; }
            else if (_settings.AutoCheck && HasFeedAccess()) await CheckAsync();
            if (_settings.Release is { AutoCheck: true, Manifest: not null }) await CheckApplicationUpdateAsync(false);
            if (!_startupAutomationRan && SafeMode.AllowsBackgroundAutomation(_safeMode))
            {
                _startupAutomationRan = true;
                await RunAutomationTriggerAsync(AutomationTriggers.Startup);
            }
            _log.Write("startup", $"Initial page loaded ({Page}).");
            _log.Write("startup", "Background services started.");
            _log.Write("startup", "Startup completed.");
            await new LocalAnalyticsStore(_state.DirectoryPath).RecordAsync("startup-ms", startupClock.Elapsed.TotalMilliseconds, "ms");
        }
        catch (Exception error)
        {
            Fail(error, "Could not initialize the updater.");
            ShowBanner("Startup problem", Message, "Error");
            _log.Write("startup", "Startup failed: " + (error.GetBaseException().Message ?? "unknown"));
        }
        _timer.Start();
    }

    public async Task WaitForIdleAsync()
    {
        _timer.Stop();
        _work?.Cancel();
        while (Busy) await Task.Delay(100);
    }

    public void Stop()
    {
        _timer.Stop();
        _work?.Cancel();
        _jobs.CancelAll("Application shutting down.");
        DiscordPresenceClient.Dispose();
    }

    [RelayCommand] private void Navigate(string? next)
    {
        if (string.IsNullOrWhiteSpace(next)) return;
        if (Page == "Settings" && next != "Settings" && !ConfirmLeaveSettings()) return;
        Page = next;
        if (next == "Setup") { WizardStep = 0; SetWizard(); }
        if (next == "Activity") RefreshActivity();
        if (next == "Servers") RefreshServerBrowser();
        if (next == "Server") _ = RefreshServerIntelligenceAsync();
        if (next == "Mod Library") _ = RefreshModLibraryAsync();
        if (next == "Storage") RefreshStorage();
        if (next == "Notifications") _ = RefreshNotificationCenterAsync();
        if (next == "Dashboard") { RefreshReadinessChecklist(); RefreshDashboardIntelligence(); RefreshDashboardCompanion(); }
        if (next == "Game Launcher") RefreshDashboardCompanion();
        if (next == "Compatibility") _ = RefreshCompatibilityAsync();
        if (next == "Server Comparison") _ = CompareServersAsync();
        if (next == "Recovery Center") _ = RefreshRecoveryAsync();
        if (next == "Backups" && !Busy) _ = LoadBackupsAsync();
        if (next == "Health Center") _ = RefreshHealthAsync();
        if (next == "Automation") _ = RefreshAutomationAsync();
        if (next == "Scheduler") _ = RefreshSchedulerAsync();
        if (next == "Statistics") _ = RefreshAnalyticsAsync();
        if (next == "Server") _ = RefreshIntelligentPlanAsync();
        if (next == "Community Hub") { RefreshDirectory(); RefreshMultiplayerPrep(); }
        if (next == "Announcements") _ = RefreshAnnouncementsAsync(false);
        if (next == "Events") _ = RefreshEventsAsync();
    }

    [RelayCommand] private void ShowMods(string? filter)
    {
        if (!string.IsNullOrWhiteSpace(filter) && Filters.Contains(filter)) Filter = filter;
        Navigate("Mod Manager");
    }

    [RelayCommand] private void SelectSettingsCategory(string? category)
    {
        if (string.IsNullOrWhiteSpace(category) || !SettingsCategories.Contains(category)) return;
        SettingsCategory = category;
    }

    [RelayCommand] private void DismissBanner()
    {
        BannerVisible = false;
        BannerTitle = "";
        BannerText = "";
    }

    [RelayCommand] private void OpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("https" or "http"))
        {
            Message = "The link is unavailable.";
            return;
        }
        try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        { Message = "Windows could not open the link."; }
    }

    public bool ShowSettingsGeneral => SettingsCategory is "General";
    public bool ShowSettingsAppearance => SettingsCategory is "Appearance";
    public bool ShowSettingsGame => SettingsCategory is "Farming Simulator 25";
    public bool ShowSettingsProfile => SettingsCategory is "Farming Simulator 25";
    public bool ShowSettingsMods => SettingsCategory is "Backups and Storage";
    public bool ShowSettingsServer => SettingsCategory is "Server Profiles";
    public bool ShowSettingsDownloads => SettingsCategory is "Downloads";
    public bool ShowSettingsSync => SettingsCategory is "Synchronization";
    public bool ShowSettingsNotifications => SettingsCategory is "Notifications";
    public bool ShowSettingsPrivacy => SettingsCategory is "Privacy and Integrations";
    public bool ShowSettingsUpdates => SettingsCategory is "Application Updates";
    public bool ShowSettingsAdvanced => SettingsCategory is "Advanced";
    public bool ShowSettingsDiagnostics => SettingsCategory is "Diagnostics";
    public bool BannerIsWarning => BannerKind == "Warning";
    public bool BannerIsError => BannerKind == "Error";
    public bool BannerIsInfo => BannerKind is not ("Warning" or "Error");

    [RelayCommand] private void ToggleSidebar() => SidebarExpanded = !SidebarExpanded;
    [RelayCommand] private Task CheckAsync() => CheckInternalAsync(false);
    [RelayCommand] private Task VerifyAsync() => CheckInternalAsync(true);

    private Task CheckInternalAsync(bool force) => RunAsync(async token =>
    {
        if (!HasFeedAccess())
        {
            Connection = "Code required";
            Message = "Enter the server feed access code in Settings.";
            return;
        }
        Connection = "Checking";
        Message = "Checking the dedicated server…";
        var server = _updater.Server(_settings);
        ServerSnapshot snapshot;
        var clock = Stopwatch.StartNew();
        try
        {
            snapshot = await server.GetSnapshotAsync(token);
            _offline = false;
            RecordLatency(clock.Elapsed, live: true);
        }
        catch (IOException)
        {
            if (await ShowCachedAsync(token)) return;
            throw;
        }
        SetSnapshot(snapshot, true);
        Schedule();
        await SaveManifestAsync(snapshot, token);
        if (_profile is { Error: null, ModsDirectory: not null })
        {
            Message = "Comparing installed ZIP files…";
            var plan = await Task.Run(() => CreateSync().CompareSnapshotAsync(snapshot, token, force), token);
            SetPlan(plan);
            Message = plan.Ready ? "The active mod list is verified."
                : !snapshot.ManifestAvailable ? "The server returned an incomplete active list."
                : $"{plan.Mods.Count(m => m.NeedsDownload)} archives need synchronization.";
        }
        else Message = _profile?.Error ?? "Select an FS25 profile in Settings.";
        _log.Write("check", "Server status and local comparison refreshed.");
        await RefreshMapAsync(server, token);
    }, serverWork: true);

    [RelayCommand] private Task CheckServerAsync()
    {
        if (Busy)
        {
            Message = "Wait for the current operation to finish before checking the server again.";
            return Task.CompletedTask;
        }
        return RunAsync(async token =>
        {
            Connection = "Checking";
            var server = _updater.Server(_settings);
            var clock = Stopwatch.StartNew();
            var snapshot = await server.GetSnapshotAsync(token);
            RecordLatency(clock.Elapsed, live: true);
            SetSnapshot(snapshot, false);
            var catalogTask = server.GetDownloadsAsync(token);
            var careerTask = server.GetSavegameSummaryAsync(token);
            var vehiclesTask = server.GetSavegameSummaryAsync(token, SavegameSection.Vehicles);
            var economyTask = server.GetSavegameSummaryAsync(token, SavegameSection.Economy);
            await Task.WhenAll(catalogTask, careerTask, vehiclesTask, economyTask);
            var catalog = await catalogTask;
            var optional = await careerTask;
            ServerCapability = $"{catalog.Individuals.Count} public ZIP links · "
                + (catalog.Pack is null ? "No full pack configured" : "Full pack fallback configured");
            if (optional?.MapTitle is { Length: > 0 } title) ServerCapability += $" · Savegame map {title}";
            if ((await vehiclesTask)?.VehicleCount is { } vehicles) ServerCapability += $" · {vehicles} savegame vehicles";
            if ((await economyTask)?.EconomyEntries is { } entries) ServerCapability += $" · {entries} economy entries";
            Message = "Server status refreshed.";
            await RefreshMapAsync(server, token);
        }, serverWork: true);
    }

    private void SetSnapshot(ServerSnapshot snapshot, bool compare)
    {
        _snapshot = snapshot;
        _networkFailures = 0;
        Connection = "Feed responding";
        ServerName = TextNormalization.DecodeEntities(snapshot.Name) ?? snapshot.Name;
        MapName = TextNormalization.DecodeEntities(snapshot.Map) ?? "Map unavailable";
        Players = snapshot.Players is { } count ? $"{count} / {snapshot.Slots?.ToString() ?? "?"}" : "Unavailable";
        GameVersion = snapshot.Version ?? "Unavailable";
        UpdateGameVersionNote();
        LastCheck = snapshot.CheckedAt.LocalDateTime.ToString("g");
        RefreshFreshness(snapshot.CheckedAt, offline: false);
        NoteConnectionHistory($"Connected · {snapshot.Name} · {LastCheck}");
        RefreshMultiplayerPrep();
        _ = UpdatePresenceAsync();
        _ = RecordServerObservationAsync(snapshot, online: true, note: "live check");
        if (double.TryParse(snapshot.DayTime, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
            out var time) && time is >= 0 and < 86_400_000) InGameTime = TimeSpan.FromMilliseconds(time).ToString(@"hh\:mm");
        else InGameTime = snapshot.DayTime ?? "Unavailable";
        if (!compare || !snapshot.ManifestAvailable) return;
        if (_previous is { } previous && previous.Fingerprint != snapshot.Fingerprint)
        {
            var before = previous.Mods.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
            var now = snapshot.Mods.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
            ChangeSummary = $"{now.Keys.Count(key => !before.ContainsKey(key))} added · "
                + $"{now.Values.Count(m => before.TryGetValue(m.Id, out var old) && (old.ServerHash != m.ServerHash || old.Version != m.Version))} updated · "
                + $"{before.Keys.Count(key => !now.ContainsKey(key))} removed";
            SendNotification("Server mod updates detected", ChangeSummary);
            _log.Write("manifest", ChangeSummary);
        }
        _lastFingerprint = snapshot.Fingerprint;
        _ = RecordManifestHistoryAsync(snapshot);
        _previous = snapshot;
    }

    private void ClearPlan()
    {
        _plan = null;
        SelectedMod = null;
        _mods.Clear();
        Attention.Clear();
        Required = Verified = Missing = Outdated = "—";
        PendingSize = "Unknown";
        ChangeSummary = "Check for updates to compare your local mods.";
        RefreshModsEmpty();
    }

    private void SetPlan(SyncPlan plan)
    {
        _plan = plan;
        _mods.Clear();
        foreach (var row in plan.Mods) _mods.Add(row);
        Attention.Clear();
        foreach (var row in plan.Mods.Where(m => m.NeedsDownload || m.Status is ModStatus.PlatformDlc or ModStatus.UnableToVerify).Take(4))
            Attention.Add(row);
        Required = plan.Server.ManifestAvailable ? plan.Required.ToString() : "—";
        Verified = plan.Compatible.ToString();
        Missing = plan.Mods.Count(m => m.Status == ModStatus.Missing).ToString();
        Outdated = plan.Mods.Count(m => m.Remote is { IsDlc: false } && m.Status is not (ModStatus.Missing or ModStatus.UpToDate or ModStatus.UnableToVerify)).ToString();
        PendingSize = Bytes(plan.PendingBytes);
        if (!ChangeSummary.EndsWith(" removed", StringComparison.Ordinal))
            ChangeSummary = $"{plan.Mods.Count(m => m.NeedsDownload)} ZIP files need attention.";
        RefreshModsEmpty();
        SetReadiness();
    }

    private void SetReadiness()
    {
        bool configurationReady = _game is not null && _profile is { Error: null, ModsDirectory: not null } && Connection != "Code required";
        bool manifestCurrent = _plan is not null && _plan.Server.ManifestAvailable
            && _snapshot?.Fingerprint == _plan.Server.Fingerprint;
        bool planReady = _plan?.Ready == true && Connection == "Feed responding";
        bool needsDownload = _plan?.Mods.Any(m => m.NeedsDownload) == true;
        bool dlcRequired = _plan?.Mods.Any(m => m.Status == ModStatus.PlatformDlc) == true;
        bool gameRunning = GameDiscovery.IsRunning();

        ServerStatus = AppStatuses.Server(Connection, _offline);
        SyncStatus = AppStatuses.Sync(_syncing && Busy, _syncFailed, configurationReady, manifestCurrent, planReady, needsDownload, _offline);
        DownloadStatus = AppStatuses.Downloads(_syncing, Busy, Indeterminate, TransferSummary);
        GameInstallStatus = AppStatuses.GameInstall(_game is not null, _profile is { Error: null, ModsDirectory: not null }, _profile?.Error);
        ApplicationUpdateStatus = AppStatuses.ApplicationUpdate(AppUpdateStatus);

        ReadinessState = ReadinessLogic.Evaluate(
            gameRunning,
            _syncing && Busy,
            configurationReady,
            _syncFailed,
            Connection == "Check failed",
            _offline,
            manifestCurrent,
            planReady,
            needsDownload,
            dlcRequired);
        Readiness = ReadinessLogic.Label(ReadinessState);
        ReadinessTone = ReadinessLogic.Tone(ReadinessState);
        ServerTone = ReadinessLogic.ServerTone(ServerStatus);
        SyncTone = ReadinessLogic.SyncTone(SyncStatus);
        RefreshReadinessChecklist();
        DownloadTone = _syncing && Busy ? StatusTone.Busy : StatusTone.Neutral;
        GameInstallTone = GameInstallStatus == "Game ready" ? StatusTone.Success
            : GameInstallStatus.Contains("unavailable", StringComparison.OrdinalIgnoreCase)
                || GameInstallStatus.Contains("inaccessible", StringComparison.OrdinalIgnoreCase)
                ? StatusTone.Error : StatusTone.Warning;
        ApplicationUpdateTone = AppStatuses.ApplicationUpdateTone(ApplicationUpdateStatus);
        if (Page == "Servers") RefreshServerBrowser();
    }

    private async Task RunAsync(Func<CancellationToken, Task> action, bool serverWork = false)
    {
        if (Busy) return;
        using var work = new CancellationTokenSource();
        Busy = true;
        SettingsActionsEnabled = false;
        _work = work;
        _failed = false;
        SetReadiness();
        try { await action(work.Token); }
        catch (OperationCanceledException)
        {
            if (Connection == "Checking") Connection = "Unchecked";
            Message = _paused ? "Downloads paused. Resume can reuse validated partial transfers." : "Operation cancelled.";
            if (_syncing)
            {
                TransferSummary = Message;
                SetStoppedTransfers(_paused ? "Paused" : "Cancelled");
            }
        }
        catch (Exception error)
        {
            if (serverWork && Connection == "Checking")
            {
                Connection = "Check failed";
                _networkFailures++;
                _nextFull = _nextStatus = DateTimeOffset.UtcNow.AddSeconds(Math.Min(900, 45 * (1 << Math.Min(4, _networkFailures - 1))));
            }
            _failed = true;
            Fail(error, _syncing ? "Synchronization failed." : "The operation could not finish.");
            if (_syncing)
            {
                _syncFailed = true;
                SetStoppedTransfers("Failed");
                SendNotification("Synchronization failed", Message);
            }
        }
        finally { Busy = false; _work = null; SettingsActionsEnabled = true; SetReadiness(); RefreshSaveState(); }
    }

    private void Fail(Exception error, string fallback)
    {
        Message = error switch
        {
            UpdaterException => error.Message,
            System.Xml.XmlException => "A configuration or server response contains malformed XML.",
            IOException => fallback + " Check the connection, local folder access, and free space.",
            UnauthorizedAccessException => "Windows denied access to a required file or directory.",
            _ => fallback + $" ({error.GetType().Name})"
        };
        var method = error.TargetSite;
        var source = method is null ? "" : $" at {method.DeclaringType?.Name}.{method.Name}";
        _log.Write("error", $"{error.GetType().Name}{source} · {Message}");
    }

    public void ReportUnhandled(Exception error)
    {
        Fail(error, "An unexpected error occurred.");
        ShowBanner("Unexpected error", Message, "Error");
    }

    private async Task PollAsync()
    {
        SetReadiness();
        RefreshHolidayLights();
        _ = UpdatePresenceAsync();
        bool gameRunning = GameDiscovery.IsRunning();
        if (_wasGameRunning && !gameRunning) _ = RunAutomationTriggerAsync(AutomationTriggers.GameClosed);
        _wasGameRunning = gameRunning;
        if (_settings.SetupComplete && !Busy && SafeMode.AllowsBackgroundAutomation(_safeMode))
        {
            try { await RunDueScheduledJobsAsync(); }
            catch (Exception ex) { Fail(ex, "A scheduled job could not finish."); }
        }
        if (_polling || Busy || !_settings.AutoCheck || Page == "Setup" || !_settings.SetupComplete || !HasFeedAccess()) return;
        var localNow = DateTimeOffset.Now;
        if (!SyncScheduleGate.AllowsAutoCheck(_settings.SyncSchedule, localNow)) return;
        _polling = true;
        try
        {
            var now = DateTimeOffset.UtcNow;
            if (now >= _nextFull)
            {
                bool wasOffline = _offline;
                var previousFingerprint = _snapshot?.Fingerprint;
                await CheckAsync();
                if (wasOffline && !_offline) await RunAutomationTriggerAsync(AutomationTriggers.ConnectivityRestored);
                if (previousFingerprint is not null && _snapshot is not null && previousFingerprint != _snapshot.Fingerprint)
                    await RunAutomationTriggerAsync(AutomationTriggers.ManifestChanged);
                _wasOffline = _offline;
                bool diskReady = _profile is { Error: null, ModsDirectory: not null };
                if (SyncScheduleGate.AllowsAutoSync(
                        _settings.AutoSync,
                        _settings.SyncSchedule,
                        localNow,
                        GameDiscovery.IsRunning(),
                        Busy,
                        _offline || _failed,
                        diskReady)
                    && _plan?.Mods.Any(m => m.NeedsDownload) == true)
                    await SyncAsync();
            }
            else if (Page == "Dashboard" && now >= _nextStatus)
            {
                await RunAsync(async token =>
                {
                    Connection = "Checking";
                    var server = _updater.Server(_settings);
                    SetSnapshot(await server.GetSnapshotAsync(token), false);
                    _nextStatus = now.AddSeconds(_settings.Server.StatsSeconds);
                    await RefreshMapAsync(server, token);
                }, serverWork: true);
            }
        }
        catch (Exception ex) { Fail(ex, "Automatic check failed."); }
        finally { _polling = false; }
    }

    private void Schedule()
    {
        var localNow = DateTimeOffset.Now;
        _nextStatus = DateTimeOffset.UtcNow.AddSeconds(_settings.Server.StatsSeconds);
        _nextFull = SyncScheduleGate.NextFullCheck(
            _settings.SyncSchedule,
            localNow,
            _settings.Server.ManifestSeconds).ToUniversalTime();
    }

    partial void OnBusyChanged(bool value)
    {
        SettingsActionsEnabled = !value;
        RefreshTransferViews();
        RefreshSaveState();
    }

    partial void OnConnectionChanged(string value)
    {
        if (!_connectionTested) ShowSavedConnectionStatus();
    }

    partial void OnSearchChanged(string value)
    {
        Mods.Refresh();
        RefreshModsEmpty();
    }

    partial void OnFilterChanged(string value)
    {
        Mods.Refresh();
        RefreshModsEmpty();
    }

    private void RefreshModsEmpty()
    {
        ModsEmpty = !Mods.Cast<object>().Any();
        OnPropertyChanged(nameof(ModsEmptyTitle));
        OnPropertyChanged(nameof(ModsEmptyDetail));
        OnPropertyChanged(nameof(SelectedModDetail));
    }

    public string ModsEmptyTitle => _plan is null ? "No server comparison yet" : "No mods match this filter";
    public string ModsEmptyDetail => _plan is null
        ? "Check for updates to compare your local ZIPs with the server manifest."
        : "Try Needs attention, clear the search, or choose All mods.";
    public string SelectedModDetail => SelectedMod?.Detail ?? "";
    partial void OnSelectedModChanged(ModComparison? value) => OnPropertyChanged(nameof(SelectedModDetail));

    private void RefreshTransferViews()
    {
        ActiveDownloads.Refresh();
        PendingDownloads.Refresh();
        FailedDownloads.Refresh();
        DownloadHistory.Refresh();
        ShowTransferProgress = Busy && (_syncing || Indeterminate || TotalProgress > 0
            || Transfers.Any(row => row is not null && IsActiveTransfer(row.Stage)));
    }

    private static bool IsActiveTransfer(string? stage) =>
        stage is "Downloading" or "Queued" or "Installing" or "Paused";

    private static bool IsFailedTransfer(string? stage) =>
        stage is "Individual download failed" or "Individual download unavailable" or "Cancelled" or "Failed"
        || (stage?.Contains("failed", StringComparison.OrdinalIgnoreCase) == true
            && stage is not ("Downloading" or "Queued" or "Installing" or "Paused"));

    private bool MatchesBackup(BackupRecord row) =>
        string.IsNullOrWhiteSpace(BackupSearch)
        || (row.FileName?.Contains(BackupSearch, StringComparison.OrdinalIgnoreCase) == true)
        || (row.Reason?.Contains(BackupSearch, StringComparison.OrdinalIgnoreCase) == true);

    partial void OnBackupSearchChanged(string value)
    {
        FilteredBackups.Refresh();
        BackupsEmpty = !FilteredBackups.Cast<object>().Any();
    }

    partial void OnActivitySearchChanged(string value)
    {
        FilteredActivity.Refresh();
        ActivityEmpty = !FilteredActivity.Cast<object>().Any();
    }

    partial void OnActivityFilterChanged(string value)
    {
        FilteredActivity.Refresh();
        ActivityEmpty = !FilteredActivity.Cast<object>().Any();
    }

    partial void OnSettingsCategoryChanged(string value)
    {
        OnPropertyChanged(nameof(ShowSettingsGeneral));
        OnPropertyChanged(nameof(ShowSettingsAppearance));
        OnPropertyChanged(nameof(ShowSettingsGame));
        OnPropertyChanged(nameof(ShowSettingsProfile));
        OnPropertyChanged(nameof(ShowSettingsMods));
        OnPropertyChanged(nameof(ShowSettingsServer));
        OnPropertyChanged(nameof(ShowSettingsDownloads));
        OnPropertyChanged(nameof(ShowSettingsSync));
        OnPropertyChanged(nameof(ShowSettingsNotifications));
        OnPropertyChanged(nameof(ShowSettingsPrivacy));
        OnPropertyChanged(nameof(ShowSettingsUpdates));
        OnPropertyChanged(nameof(ShowSettingsAdvanced));
        OnPropertyChanged(nameof(ShowSettingsDiagnostics));
    }

    partial void OnBannerKindChanged(string value)
    {
        OnPropertyChanged(nameof(BannerIsWarning));
        OnPropertyChanged(nameof(BannerIsError));
        OnPropertyChanged(nameof(BannerIsInfo));
    }

    private void RefreshBackupViews()
    {
        FilteredBackups.Refresh();
        BackupsEmpty = !FilteredBackups.Cast<object>().Any();
        var count = Backups.Count;
        var bytes = Backups.Sum(row => row.Size ?? 0);
        BackupSummary = count == 0 ? "No backups stored for this profile"
            : $"{count} backup(s) · {ByteFormatter.Format(bytes)}";
    }

    private void RefreshActivityViews()
    {
        FilteredActivity.Refresh();
        ActivityEmpty = !FilteredActivity.Cast<object>().Any();
    }

    private void ShowBanner(string title, string text, string kind = "Info")
    {
        BannerTitle = title;
        BannerText = text;
        BannerKind = kind;
        BannerVisible = true;
    }

    private bool Matches(ModComparison row) => (string.IsNullOrWhiteSpace(Search) || row.Name.Contains(Search, StringComparison.OrdinalIgnoreCase)
        || row.FileName.Contains(Search, StringComparison.OrdinalIgnoreCase)) && (Filter switch
        {
            "Needs attention" => row.NeedsAttention,
            "Missing" => row.Status == ModStatus.Missing,
            "Updates" => row.Status is ModStatus.Outdated or ModStatus.ChecksumMismatch or ModStatus.VersionMismatch,
            "Verified" => row.Status == ModStatus.UpToDate,
            "Corrupted" => row.Status is ModStatus.Corrupted or ModStatus.InvalidArchive,
            "Personal" => row.Status == ModStatus.Personal,
            "No longer required" => row.Status == ModStatus.NoLongerRequired,
            "Unverified and DLC" => row.Status is ModStatus.UnableToVerify or ModStatus.PlatformDlc,
            _ => true
        });

    private async Task<ServerSnapshot?> ReadPreviousManifestAsync() =>
        await ManifestStore.ReadAsync(_state.DirectoryPath, _settings.Server);

    private async Task SaveManifestAsync(ServerSnapshot snapshot, CancellationToken token)
    {
        try { await ManifestStore.WriteAsync(_state.DirectoryPath, _settings.Server, snapshot, token); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException)
        { _log.Write("manifest", "The server manifest could not be cached."); }
    }

    private async Task<bool> ShowCachedAsync(CancellationToken token)
    {
        var cached = await ManifestStore.ReadAsync(_state.DirectoryPath, _settings.Server, token);
        if (cached is null) return false;
        _offline = true;
        SetSnapshot(cached, false);
        Connection = "Offline · last successful check";
        LastCheck = cached.CheckedAt.LocalDateTime.ToString("g") + " (cached)";
        RefreshFreshness(cached.CheckedAt, offline: true);
        ServerLatency = "Unavailable";
        _lastLatencyMs = null;
        NoteConnectionHistory($"Offline · cached {LastCheck}");
        _ = RecordServerObservationAsync(cached, online: false, note: "offline · cached");
        if (_profile is { Error: null, ModsDirectory: not null })
        {
            var plan = await Task.Run(() => CreateSync().CompareSnapshotAsync(cached, token), token);
            SetPlan(plan);
        }
        Message = "The server could not be reached. Showing the last successful check. Synchronization stays disabled until the server responds.";
        _log.Write("offline", "Server check failed. Cached manifest was shown.");
        return true;
    }

    private void RecordLatency(TimeSpan elapsed, bool live)
    {
        _lastLatencyMs = live ? (int)Math.Clamp(Math.Round(elapsed.TotalMilliseconds), 0, int.MaxValue) : null;
        ServerLatency = live ? ServerFreshness.FormatLatency(elapsed) : "Unavailable";
        if (live)
            _ = new LocalAnalyticsStore(_state.DirectoryPath).RecordAsync("server-latency-ms", elapsed.TotalMilliseconds, "ms", _settings.ActiveProfileId);
    }

    private void RefreshFreshness(DateTimeOffset checkedAt, bool offline)
    {
        FeedFreshness = ServerFreshness.Label(checkedAt, offline: offline);
        ServerDataStale = offline || ServerFreshness.IsStale(checkedAt);
    }

    private void NoteConnectionHistory(string entry)
    {
        ConnectionHistory.Insert(0, entry);
        while (ConnectionHistory.Count > 12) ConnectionHistory.RemoveAt(ConnectionHistory.Count - 1);
    }

    private void UpdateGameVersionNote()
    {
        GameVersionNote = ModVersions.DescribeGameVersion(LocalGameVersion is "—" or "Unavailable" ? null : LocalGameVersion, _snapshot?.Version) ?? "";
    }

    private Synchronizer CreateSync()
    {
        if (_profile is not { ModsDirectory: { } folder, Error: null }) throw new UpdaterException(_profile?.Error ?? "Select the active FS25 mods folder.");
        return _updater.Sync(_settings, folder, _game, _profile);
    }
    private bool HasFeedAccess() => _state.HasFeedAccess(_settings.Server);
    private void SendNotification(string title, string text)
    {
        var key = title + "\n" + text;
        var now = DateTimeOffset.UtcNow;
        if (_notificationDedupe.TryGetValue(key, out var previous) && now - previous < TimeSpan.FromMinutes(10))
            return;
        _notificationDedupe[key] = now;
        if (_notificationDedupe.Count > 64)
        {
            foreach (var stale in _notificationDedupe.Where(pair => now - pair.Value > TimeSpan.FromHours(1)).Select(pair => pair.Key).ToArray())
                _notificationDedupe.Remove(stale);
        }
        var kind = text.Contains("fail", StringComparison.OrdinalIgnoreCase)
            || text.Contains("unavailable", StringComparison.OrdinalIgnoreCase) ? "Warning" : "Info";
        ShowBanner(title, text, kind);
        _ = PersistNotificationAsync(title, text, kind);
        if (_settings.Notifications) Notify?.Invoke(title, text);
        _ = PublishDiscordAsync(title, text, NotificationPolicy.CategoryFor(title, kind));
    }

    private async Task PersistNotificationAsync(string title, string text, string kind)
    {
        try { await new NotificationCenterStore(_state.DirectoryPath).AppendAsync(title, text, kind); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException)
        {
            _log.Write("warning", $"Notification center append failed: {ex.Message}");
        }
    }
    private static bool Confirm(string message, string title) => MessageBox.Show(Application.Current.MainWindow,
        message, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
    private static string? Empty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    private static string Bytes(long? amount) => amount is null ? "Unknown" : ByteFormatter.Format(amount);
}
