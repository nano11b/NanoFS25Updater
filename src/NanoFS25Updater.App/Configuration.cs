using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Xml;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.App;

public sealed partial class MainViewModel
{
    public string[] Themes { get; } = ["System", "Light", "Dark"];
    public string[] Channels { get; } = ["stable", "beta"];
    [ObservableProperty] private string gameDirectory = "";
    [ObservableProperty] private string profilePath = "";
    [ObservableProperty] private string serverAddress = "";
    [ObservableProperty] private string settingsDisplayName = "";
    [ObservableProperty] private string settingsGroup = "";
    [ObservableProperty] private string settingsIconKey = "server";
    [ObservableProperty] private string theme = "Dark";
    [ObservableProperty] private string releaseSource = "";
    [ObservableProperty] private string releaseChannel = "stable";
    [ObservableProperty] private string appUpdateStatus = "No application update checked";
    [ObservableProperty] private string credentialStatus = "Feed code required";
    [ObservableProperty] private string statsInterval = "60";
    [ObservableProperty] private string manifestInterval = "900";
    [ObservableProperty] private string mapInterval = "300";
    [ObservableProperty] private string concurrency = "2";
    [ObservableProperty] private string bandwidth = "0";
    [ObservableProperty] private bool tray;
    [ObservableProperty] private bool minimizeToTray;
    [ObservableProperty] private bool startup;
    [ObservableProperty] private bool autoCheck = true;
    [ObservableProperty] private bool autoSync;
    [ObservableProperty] private bool notifications = true;
    [ObservableProperty] private bool holidayLights;
    [ObservableProperty] private bool cachePack = true;
    [ObservableProperty] private bool preferIndividual = true;
    [ObservableProperty] private bool appUpdateAuto = true;
    [ObservableProperty] private string backupRetentionDays = "0";
    [ObservableProperty] private int wizardStep;
    [ObservableProperty] private string wizardTitle = "";
    [ObservableProperty] private string wizardBody = "";
    [ObservableProperty] private string wizardAction = "Continue";

    public string WizardPosition => $"Step {WizardStep + 1} of 7";
    public Visibility WizardGame => WizardStep == 1 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WizardProfile => WizardStep == 2 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CodeInputVisibility => Uri.TryCreate(ServerAddress.Trim(), UriKind.Absolute, out var address) &&
        (_settings.Server with { BaseUrl = address }).CommunityFeed is not null ? Visibility.Collapsed : Visibility.Visible;
    public Visibility WizardConnect => WizardStep == 3 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WizardSync => WizardStep is 4 or 5 or 6 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WizardLaunch => WizardStep == 6 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WizardBack => WizardStep > 0 ? Visibility.Visible : Visibility.Collapsed;

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private void LoadSettings()
    {
        _loadingSettings = true;
        GameDirectory = _settings.GameDirectory ?? "";
        ProfilePath = _settings.GameProfile ?? "";
        SettingsDisplayName = _settings.Server.DisplayName ?? "Impulse101 - NYC";
        SettingsGroup = _settings.Server.Group ?? "";
        SettingsIconKey = string.IsNullOrWhiteSpace(_settings.Server.IconKey) ? "server" : _settings.Server.IconKey;
        ServerName = TextNormalization.DecodeEntities(_settings.Server.DisplayName)
            ?? _settings.Server.DisplayName
            ?? "Impulse101 - NYC";
        ServerAddress = _settings.Server.BaseUrl.GetLeftPart(UriPartial.Authority);
        Theme = _settings.Theme;
        Tray = _settings.Tray;
        MinimizeToTray = _settings.MinimizeToTray;
        AutoCheck = _settings.AutoCheck;
        AutoSync = _settings.AutoSync;
        Notifications = _settings.Notifications;
        HolidayLights = _settings.HolidayLights;
        LoadAutomationSettings();
        LoadIntelligenceSettings();
        LoadDiscordSettings();
        LoadDashboardCardSettings();
        RefreshHolidayLights();
        CachePack = _settings.Download.CachePack;
        PreferIndividual = _settings.Server.PreferIndividual;
        StatsInterval = _settings.Server.StatsSeconds.ToString();
        ManifestInterval = _settings.Server.ManifestSeconds.ToString();
        MapInterval = _settings.Server.MapSeconds.ToString();
        Concurrency = _settings.Download.Concurrency.ToString();
        Bandwidth = _settings.Download.LimitKiBPerSecond.ToString();
        BackupRetentionDays = _settings.BackupRetentionDays.ToString();
        ReleaseSource = _settings.Release.Manifest?.AbsoluteUri ?? "";
        ReleaseChannel = _settings.Release.Channel;
        AppUpdateAuto = _settings.Release.AutoCheck;
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        Startup = key?.GetValue("NanoFS25Updater") is string;
        ApplyTheme();
        TrayChanged?.Invoke();
        RefreshFeedStatus();
        OnPropertyChanged(nameof(Transport));
        _loadingSettings = false;
        _connectionTested = false;
        CaptureSettingsBaseline();
        RefreshAddressState();
        ShowSavedConnectionStatus();
        RefreshSettingsView();
        RefreshServerProfileChoices();
    }

    private async Task DetectAsync(bool validate)
    {
        _writeChecked = validate;
        var gameInput = Empty(GameDirectory);
        var profileInput = Empty(ProfilePath);
        var custom = _settings.Server.ModsDirectory;
        var detection = await Task.Run(() =>
        {
            var games = _discovery.Installations(gameInput);
            var game = gameInput is not null
                ? games.FirstOrDefault(g => g.Directory.Equals(Path.GetFullPath(gameInput), StringComparison.OrdinalIgnoreCase)) : games.FirstOrDefault();
            var choices = _discovery.Profiles(profileInput);
            var usable = choices.Where(p => File.Exists(p.SettingsFile)).ToArray();
            GameProfile profile = profileInput is not null ? GameDiscovery.InspectProfile(profileInput, validate, validate)
                : usable.Length == 1 ? GameDiscovery.InspectProfile(usable[0].SettingsFile, validate, validate)
                : usable.Length > 1 ? usable[0] with { Error = "Multiple FS25 profiles were found. Select the one you use.", ModsDirectory = null }
                : GameDiscovery.InspectProfile(choices[0].Directory);
            if (custom is not null) profile = GameDiscovery.InspectMods(profile.Directory, profile.SettingsFile, custom, true, validate);
            return (game, profile);
        });
        if (_profile?.ModsDirectory != detection.profile.ModsDirectory) ClearPlan();
        _game = detection.game;
        _profile = detection.profile;
        LocalGame = _game is null ? "Farming Simulator 25 not detected"
            : $"{_game.PlatformName} · Farming Simulator 25" + (_game.PlatformLaunchPreferred ? " · launch from the platform client if the game does not start" : "");
        LocalGameVersion = _game?.Version ?? "Unavailable";
        UpdateGameVersionNote();
        LocalMods = _profile.ModsDirectory ?? "Mods folder unavailable";
        LocalHealth = _profile.Error ?? $"{(_profile.Override ? "Custom override" : "Profile default")} · {Bytes(_profile.FreeBytes)} free · "
            + (_profile.Writable ? "Writable" : "Write access unchecked");
        Locations.Clear();
        Locations.Add(new("Game installation", _game?.Directory ?? "Not detected", "game"));
        Locations.Add(new("Launch method", _game?.Method ?? "Unavailable", ""));
        Locations.Add(new("FS25 user-data directory", _profile.Directory, "profile"));
        Locations.Add(new("Configuration file", _profile.SettingsFile, "configuration"));
        Locations.Add(new("Active mods directory", LocalMods, "mods"));
        Locations.Add(new("Storage and access", LocalHealth, ""));
        LastSync = "Never";
        if (_profile is { Error: null, ModsDirectory: not null })
        {
            var last = await JsonFile.ReadAsync<DateTimeOffset>(CreateSync().Paths.LastSync);
            if (last != default) LastSync = last.LocalDateTime.ToString("g");
        }
        SetReadiness();
        RefreshSettingsView();
        _log.Write("detection", $"Game detected: {_game is not null}. Mods folder usable: {_profile.Error is null}.");
    }

    [RelayCommand] private Task RedetectAsync() => RunAsync(async _ =>
    {
        await DetectAsync(true);
        Message = _profile?.Error ?? "Local configuration checked.";
        SettingsStatusFailed = _profile?.Error is not null;
        SettingsStatus = Message;
    });

    [RelayCommand] private async Task BrowseAsync(string? target)
    {
        if (Busy) return;
        if (target == "configuration")
        {
            var file = new OpenFileDialog { Title = "Select FS25 game settings", Filter = "XML configuration (*.xml)|*.xml", CheckFileExists = true };
            if (file.ShowDialog() != true) return;
            ProfilePath = file.FileName;
        }
        else
        {
            var picker = new OpenFolderDialog { Title = target == "game" ? "Select the FS25 installation" : "Select the FS25 user-data profile" };
            if (picker.ShowDialog() != true) return;
            if (target == "game") GameDirectory = picker.FolderName;
            else ProfilePath = picker.FolderName;
        }
        await RedetectAsync();
    }

    [RelayCommand] private void OpenLocation(string? target)
    {
        var path = target switch
        {
            "game" => _game?.Directory, "profile" or "configuration" => _profile?.Directory, "mods" => _profile?.ModsDirectory,
            "data" => _state.DirectoryPath, "backups" => _backupsFolder, _ => null
        };
        if (path is null || !Directory.Exists(path)) { Message = "The selected directory is unavailable."; return; }
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException) { Message = "Windows could not open the selected directory."; }
    }

    [RelayCommand] private async Task EditOverrideAsync(string? action)
    {
        if (Busy || _profile is null || !File.Exists(_profile.SettingsFile)) { Message = "Select an existing gameSettings.xml first."; return; }
        string? folder = null;
        if (action == "choose")
        {
            var picker = new OpenFolderDialog { Title = "Select the new active mods folder" };
            if (picker.ShowDialog() != true) return;
            folder = picker.FolderName;
        }
        if (!Confirm(action == "restore" ? "Restore the backed-up game settings file?" :
            "Update the active mods directory in gameSettings.xml? This saves a backup first.", "FS25 game settings")) return;
        await RunAsync(async token =>
        {
            var editor = new ProfileEditor();
            var profile = _profile;
            await Task.Run(() =>
            {
                if (action == "restore") editor.Restore(profile);
                else editor.Apply(profile, folder);
            }, token);
            ClearPlan();
            await DetectAsync(true);
            Message = "The game configuration was updated and checked.";
        });
    }

    private bool CanSaveSettings() => HasUnsavedSettings && !Busy;

    [RelayCommand(CanExecute = nameof(CanSaveSettings))] private Task SaveAsync() => RunAsync(async token =>
    {
        SettingsStatus = "";
        SettingsStatusFailed = false;
        Message = "Saving settings…";
        try
        {
            await PersistAsync(token);
            CaptureSettingsBaseline();
            await DetectAsync(true);
            Message = "Settings saved.";
            SettingsStatus = "Settings saved.";
            SettingsStatusFailed = false;
            SettingsAddressInvalid = false;
            SettingsAddressError = "";
        }
        catch (Exception error)
        {
            SettingsStatusFailed = true;
            SettingsStatus = error is UpdaterException ? error.Message : "Settings could not be saved.";
            if (error is UpdaterException && SettingsStatus.Contains("HTTP or HTTPS", StringComparison.Ordinal))
            {
                SettingsAddressInvalid = true;
                SettingsAddressError = SettingsStatus;
            }
            throw;
        }
    });

    [RelayCommand] private void CopyPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            SettingsStatusFailed = true;
            SettingsStatus = "There is no path to copy.";
            Message = SettingsStatus;
            return;
        }
        try
        {
            Clipboard.SetText(path);
            SettingsStatusFailed = false;
            SettingsStatus = "Path copied.";
            Message = SettingsStatus;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidOperationException)
        {
            SettingsStatusFailed = true;
            SettingsStatus = "The path could not be copied.";
            Message = SettingsStatus;
        }
    }

    [RelayCommand] private Task TestConnectionAsync() => RunAsync(async token =>
    {
        _connectionTested = true;
        if (!TryServerAddress(ServerAddress, out var address))
        {
            SettingsConnectionStatus = "Invalid address";
            SettingsConnectionDetail = "Enter an HTTP or HTTPS address with only a hostname and optional port.";
            SettingsAddressInvalid = true;
            SettingsAddressError = SettingsConnectionDetail;
            SettingsStatusFailed = true;
            SettingsStatus = SettingsConnectionDetail;
            Message = SettingsConnectionDetail;
            return;
        }

        SettingsAddressInvalid = false;
        SettingsAddressError = "";
        var profile = _settings.Server with { BaseUrl = address! };
        string? code = EnteredCode is { Length: > 0 } entered ? entered : _state.ReadCode(profile);
        if (profile.CommunityFeed is null && string.IsNullOrWhiteSpace(code) && !HasFeedAccessFor(profile))
        {
            SettingsConnectionStatus = "Unsuccessful";
            SettingsConnectionDetail = "Enter the server feed access code in Settings or set NANOFS25_FEED_CODE.";
            SettingsStatusFailed = true;
            SettingsStatus = SettingsConnectionDetail;
            Message = SettingsConnectionDetail;
            return;
        }

        SettingsConnectionStatus = "Checking";
        SettingsConnectionDetail = "Checking the server status feed…";
        try
        {
            var snapshot = await _updater.Probe(profile, code).GetSnapshotAsync(token);
            SettingsConnectionStatus = "Connected";
            SettingsConnectionDetail = string.IsNullOrWhiteSpace(snapshot.Name)
                ? "The status feed responded."
                : $"The status feed responded for {snapshot.Name}.";
            SettingsStatusFailed = false;
            SettingsStatus = SettingsConnectionDetail;
            Message = SettingsConnectionDetail;
            _log.Write("settings", "Server connection test succeeded.");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception error)
        {
            (SettingsConnectionStatus, SettingsConnectionDetail) = DescribeConnectionFailure(error);
            SettingsStatusFailed = true;
            SettingsStatus = SettingsConnectionDetail;
            Message = SettingsConnectionDetail;
            _log.Write("settings", $"Server connection test: {SettingsConnectionStatus}.");
        }
    });

    private async Task PersistAsync(CancellationToken token)
    {
        if (!Uri.TryCreate(ServerAddress.Trim(), UriKind.Absolute, out var address) || address.Scheme is not ("http" or "https")
            || address.UserInfo.Length != 0 || address.AbsolutePath != "/" || address.Query.Length != 0 || address.Fragment.Length != 0)
            throw new UpdaterException("Enter an HTTP or HTTPS address with only a hostname and optional port.");
        Uri? release = null;
        if (Empty(ReleaseSource) is { } source && (!Uri.TryCreate(source, UriKind.Absolute, out release)
            || release.Scheme != "https" || release.UserInfo.Length > 0 || release.Fragment.Length > 0))
            throw new UpdaterException("Enter an HTTPS application-update manifest URL.");
        var displayName = string.IsNullOrWhiteSpace(SettingsDisplayName) ? _settings.Server.DisplayName : SettingsDisplayName.Trim();
        var group = (SettingsGroup ?? "").Trim();
        if (group.Length > 40) group = group[..40];
        var iconKey = string.IsNullOrWhiteSpace(SettingsIconKey) ? "server" : SettingsIconKey.Trim().ToLowerInvariant();
        var server = _settings.Server with
        {
            DisplayName = displayName,
            Group = group,
            IconKey = iconKey,
            BaseUrl = address, PreferIndividual = PreferIndividual, StatsSeconds = Number(StatsInterval, 30, 3600, "Status refresh"),
            ManifestSeconds = Number(ManifestInterval, 60, 86400, "Manifest refresh"), MapSeconds = Number(MapInterval, 60, 86400, "Map refresh")
        };
        var profiles = (_settings.Profiles ?? []).ToList();
        var index = profiles.FindIndex(p => p.Id.Equals(server.Id, StringComparison.OrdinalIgnoreCase));
        if (index >= 0) profiles[index] = server;
        else profiles.Insert(0, server);
        var settings = _settings with
        {
            SchemaVersion = AppState.CurrentSchemaVersion,
            ActiveProfileId = server.Id,
            Profiles = profiles,
            GameDirectory = Empty(GameDirectory), GameProfile = Empty(ProfilePath), Server = server, Theme = Theme, Tray = Tray,
            MinimizeToTray = MinimizeToTray, AutoCheck = AutoCheck, AutoSync = AutoSync, Notifications = Notifications,
            HolidayLights = HolidayLights,
            BackupRetentionDays = Number(BackupRetentionDays, 0, 3650, "Backup retention days"),
            SyncSchedule = ReadAutomationSettings(),
            Download = new(Number(Concurrency, 1, 6, "Parallel downloads"), Number(Bandwidth, 0, 1024 * 1024, "Bandwidth limit"), CachePack,
                AdaptiveConcurrency, _settings.Download.MinConcurrency, _settings.Download.MaxConcurrency, _settings.Download.RetryAttempts),
            Release = new(release, ReleaseChannel, AppUpdateAuto),
            AutomationPermissions = ReadPermissions(),
            ConfigurationPreset = ConfigurationPresets.Normalize(ConfigurationPreset),
            LaunchMode = LaunchModes.Normalize(LaunchMode),
            IntegrityMonitorEnabled = IntegrityMonitorEnabled,
            CacheRetentionDays = Number(CacheRetentionDays, 0, 3650, "Cache retention days"),
            NotificationPreferences = NotificationPreferences.Normalize(_settings.NotificationPreferences with { QuietHoursEnabled = QuietHoursEnabled, DiscordEnabled = DiscordWebhookEnabled }),
            Discord = ReadDiscordSettings(),
            ActiveCommunityId = string.IsNullOrWhiteSpace(SelectedCommunityId) ? _settings.ActiveCommunityId : SelectedCommunityId,
            HiddenDashboardCards = ReadHiddenDashboardCards()
        };
        if (!string.IsNullOrWhiteSpace(EnteredWebhook)) DiscordCredentials.SaveWebhook(EnteredWebhook);
        EnteredWebhook = null;
        if (server.CommunityFeed is null && EnteredCode is { Length: > 0 } code) _state.SaveCode(server, code);
        EnteredCode = null;
        await _state.SaveAsync(settings, token);
        if (_settings.GameProfile != settings.GameProfile || _settings.Server.BaseUrl != settings.Server.BaseUrl)
        {
            ClearPlan(); _snapshot = null; _previous = null; MapImage = null; Connection = "Unchecked"; _nextMap = default;
        }
        _settings = settings;
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (Startup) key.SetValue("NanoFS25Updater", $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue("NanoFS25Updater", false);
        RefreshFeedStatus();
        TrayChanged?.Invoke();
        OnPropertyChanged(nameof(Transport));
        Schedule();
    }

    [RelayCommand] private Task ClearCodeAsync() => RunAsync(_ =>
    {
        _state.SaveCode(_settings.Server, "");
        EnteredCode = null;
        ClearPlan();
        Connection = "Unchecked";
        RefreshFeedStatus();
        Message = "Locally saved feed code cleared.";
        return Task.CompletedTask;
    });

    [RelayCommand] private async Task NextWizardAsync()
    {
        if (Busy) return;
        switch (WizardStep)
        {
            case 1:
                await RedetectAsync();
                if (_game is null) { Message = "Browse to your Farming Simulator 25 installation."; return; }
                break;
            case 2:
                await RedetectAsync();
                if (_failed || _profile is not { Error: null, ModsDirectory: not null }) return;
                break;
            case 3:
                await SaveAsync();
                if (_failed || !HasFeedAccess()) { if (!_failed) Message = "Enter the code supplied by your server administrator."; return; }
                await CheckAsync();
                if (Connection != "Feed responding" || _plan?.Server.ManifestAvailable != true) return;
                break;
            case 4:
                if (_plan?.Server.ManifestAvailable != true) { await CheckAsync(); return; }
                break;
            case 5:
                await SyncAsync();
                if (_failed || _paused || _plan is null || _plan.Mods.Any(m => m.NeedsDownload)) return;
                break;
            case 6:
                await FinishWizardAsync();
                return;
        }
        WizardStep++;
        SetWizard();
    }

    [RelayCommand] private void PreviousWizard()
    {
        if (Busy || WizardStep == 0) return;
        WizardStep--;
        SetWizard();
    }

    [RelayCommand] private Task FinishWizardAsync() => RunAsync(async token =>
    {
        if (WizardStep == 6)
        {
            await PersistAsync(token);
            CaptureSettingsBaseline();
        }
        _settings = _settings with { SetupComplete = true };
        await _state.SaveAsync(_settings, token);
        Navigate("Dashboard");
        if (WizardStep < 6) Message = "You can complete setup from Settings.";
    });

    private void SetWizard()
    {
        (WizardTitle, WizardBody, WizardAction) = WizardStep switch
        {
            0 => ("Get your farm ready", "Find your game, connect to the dedicated server, and install the exact mod ZIPs it uses.", "Get started"),
            1 => ("Locate Farming Simulator 25", "Check the detected installation or choose the folder containing FarmingSimulator2025.exe.", "Confirm game"),
            2 => ("Locate the active mods folder", "Select the FS25 profile you use to play. The updater reads gameSettings.xml to find its mods directory.", "Confirm profile"),
            3 => ("Connect to the server", _settings.Server.CommunityFeed is null
                ? "Enter the feed access code supplied by your server administrator. Windows encrypts it for your account."
                : "Impulse 101 provides its server list publicly. Connect to check which mods you need.", "Connect and check"),
            4 => ("Review required mods", "Check which archives need attention. If individual ZIPs are unavailable, the full pack may be larger than the missing files.", "Continue to sync"),
            5 => ("Synchronize server mods", "The updater verifies the archives and backs up files before replacing them.", "Synchronize now"),
            _ => (_plan?.Ready == true ? "Ready to play" : "Review readiness", "In Multiplayer → Join Game, find your server. Required DLC must be installed through your game platform.", "Finish setup")
        };
        foreach (var name in new[] { nameof(WizardPosition), nameof(WizardGame), nameof(WizardProfile), nameof(WizardConnect), nameof(WizardSync),
            nameof(WizardLaunch), nameof(WizardBack) }) OnPropertyChanged(name);
    }

    private void RefreshFeedStatus()
    {
        CredentialStatus = _settings.Server.CommunityFeed is not null ? "Public community feed available"
            : HasFeedAccess() ? "Feed access configured" : "Feed code required";
        OnPropertyChanged(nameof(CodeInputVisibility));
    }

    partial void OnThemeChanged(string value)
    {
        ApplyTheme();
        NoteSettingsEdited();
    }

    partial void OnGameDirectoryChanged(string value) => NoteSettingsEdited();
    partial void OnProfilePathChanged(string value) => NoteSettingsEdited();
    partial void OnSettingsDisplayNameChanged(string value) => NoteSettingsEdited();
    partial void OnSettingsGroupChanged(string value) => NoteSettingsEdited();
    partial void OnSettingsIconKeyChanged(string value) => NoteSettingsEdited();
    partial void OnServerAddressChanged(string value)
    {
        OnPropertyChanged(nameof(CodeInputVisibility));
        RefreshAddressState();
        NoteSettingsEdited();
        if (_connectionTested)
        {
            _connectionTested = false;
            ShowSavedConnectionStatus();
        }
    }
    partial void OnReleaseSourceChanged(string value) => NoteSettingsEdited();
    partial void OnReleaseChannelChanged(string value) => NoteSettingsEdited();
    partial void OnStatsIntervalChanged(string value) => NoteSettingsEdited();
    partial void OnManifestIntervalChanged(string value) => NoteSettingsEdited();
    partial void OnMapIntervalChanged(string value) => NoteSettingsEdited();
    partial void OnConcurrencyChanged(string value) => NoteSettingsEdited();
    partial void OnBandwidthChanged(string value) => NoteSettingsEdited();
    partial void OnTrayChanged(bool value) => NoteSettingsEdited();
    partial void OnMinimizeToTrayChanged(bool value) => NoteSettingsEdited();
    partial void OnStartupChanged(bool value) => NoteSettingsEdited();
    partial void OnAutoCheckChanged(bool value) => NoteSettingsEdited();
    partial void OnAutoSyncChanged(bool value) => NoteSettingsEdited();
    partial void OnNotificationsChanged(bool value) => NoteSettingsEdited();
    partial void OnHolidayLightsChanged(bool value)
    {
        NoteSettingsEdited();
        RefreshHolidayLights();
    }
    partial void OnCachePackChanged(bool value) => NoteSettingsEdited();
    partial void OnBackupRetentionDaysChanged(string value) => NoteSettingsEdited();

    public bool ShowHolidayLights => SafeMode.AllowsHolidayLights(_safeMode, HolidaySeason.LightsActive(HolidayLights, DateTimeOffset.Now));

    private void RefreshHolidayLights() => OnPropertyChanged(nameof(ShowHolidayLights));
    partial void OnPreferIndividualChanged(bool value) => NoteSettingsEdited();
    partial void OnAppUpdateAutoChanged(bool value) => NoteSettingsEdited();

    public void NoteFeedCodeEdited() => NoteSettingsEdited();

    public bool ConfirmLeaveSettings()
    {
        if (!HasUnsavedSettings) return true;
        return Confirm("Settings have unsaved changes. Leave without saving?", "Unsaved settings");
    }

    private void NoteSettingsEdited()
    {
        if (_loadingSettings || _settingsBaseline is null) return;
        HasUnsavedSettings = SettingsFingerprint() != _settingsBaseline;
        RefreshSaveState();
    }

    private void CaptureSettingsBaseline()
    {
        _settingsBaseline = SettingsFingerprint();
        HasUnsavedSettings = false;
        RefreshSaveState();
    }

    private void RefreshSaveState()
    {
        if (SaveCommand is not null) SaveCommand.NotifyCanExecuteChanged();
    }

    private string SettingsFingerprint() => string.Join("\u001f",
        GameDirectory, ProfilePath, ServerAddress, SettingsDisplayName, SettingsGroup, SettingsIconKey,
        Theme, ReleaseSource, ReleaseChannel,
        StatsInterval, ManifestInterval, MapInterval, Concurrency, Bandwidth,
        Tray, MinimizeToTray, Startup, AutoCheck, AutoSync, Notifications, HolidayLights, CachePack, PreferIndividual, AppUpdateAuto,
        BackupRetentionDays, SyncScheduleMode, SyncScheduleHour, SyncScheduleDays, MaintenanceStartHour, MaintenanceEndHour,
        SelectedServerProfileId, EnteredCode is { Length: > 0 } ? "code" : "");

    private void RefreshSettingsView()
    {
        if (_game is null)
        {
            GameDetectionStatus = string.IsNullOrWhiteSpace(GameDirectory)
                ? "Not detected"
                : "The selected folder is not a recognized Farming Simulator 25 installation.";
        }
        else
        {
            GameDetectionStatus = $"Detected · {_game.PlatformName}"
                + (_game.Version is { Length: > 0 } version ? $" · {version}" : "")
                + (_game.PlatformLaunchPreferred ? " · launch from the platform client if the game does not start" : "")
                + (_game.Method is { Length: > 0 } method ? $" · {method}" : "");
        }

        DetectedGamePath = _game?.Directory ?? "";
        ShowDetectedGamePath = string.IsNullOrWhiteSpace(GameDirectory) && DetectedGamePath.Length > 0;
        CanOpenGame = _game?.Directory is { } gamePath && Directory.Exists(gamePath);

        ProfileDetectionStatus = _profile is null ? "Not checked"
            : _profile.Error ?? "Profile settings readable";
        ConfigurationFilePath = _profile?.SettingsFile ?? "";
        ConfigurationFileDisplay = ConfigurationFilePath.Length > 0 ? ConfigurationFilePath : "Not available";
        CanOpenProfile = _profile?.Directory is { } profilePath && Directory.Exists(profilePath);

        ActiveModsPath = _profile?.ModsDirectory ?? "";
        ActiveModsDisplay = ActiveModsPath.Length > 0 ? ActiveModsPath : "Not available";
        ModsDetectionStatus = _profile is null ? "Not checked"
            : _profile.Error ?? (_profile.Override ? "Custom override" : "Profile default");
        CanOpenMods = _profile?.ModsDirectory is { } modsPath && Directory.Exists(modsPath);

        StorageFreeSpace = Bytes(_profile?.FreeBytes);
        StorageProfile = _profile is null ? "Not selected"
            : string.IsNullOrWhiteSpace(ProfilePath) ? _profile.Directory
            : Path.GetFileName(Path.TrimEndingDirectorySeparator(_profile.Directory));
        if (string.IsNullOrWhiteSpace(StorageProfile)) StorageProfile = _profile?.Directory ?? "Not selected";
        StorageAccess = _profile is { Error: null, ModsDirectory: not null } ? "Accessible" : "Unavailable";
        StorageWrite = !_writeChecked ? "Unchecked" : _profile?.Writable == true ? "Writable" : "Not writable";
        RefreshAddressState();
    }

    private void RefreshAddressState()
    {
        if (TryServerAddress(ServerAddress, out var address))
        {
            SettingsProtocol = address!.Scheme.ToUpperInvariant();
            if (!SettingsStatusFailed || SettingsAddressError.Length == 0)
            {
                SettingsAddressInvalid = false;
                SettingsAddressError = "";
            }
        }
        else if (string.IsNullOrWhiteSpace(ServerAddress))
        {
            SettingsProtocol = "Not set";
            SettingsAddressInvalid = false;
            SettingsAddressError = "";
        }
        else
        {
            SettingsProtocol = "Invalid address";
            SettingsAddressInvalid = true;
            SettingsAddressError = "Enter an HTTP or HTTPS address with only a hostname and optional port.";
        }
    }

    private void ShowSavedConnectionStatus()
    {
        (SettingsConnectionStatus, SettingsConnectionDetail) = Connection switch
        {
            "Feed responding" => ("Connected", "The last server check responded."),
            "Check failed" => ("Unsuccessful", "The last server check failed."),
            "Checking" => ("Checking", "A server check is in progress."),
            "Code required" => ("Unsuccessful", "Enter the server feed access code in Settings."),
            "Offline · last successful check" => ("Unavailable", "The server could not be reached. The last successful check is shown."),
            "Unchecked" => ("Not tested", "The server has not been checked."),
            _ => (Connection, Connection)
        };
    }

    private static bool TryServerAddress(string text, out Uri? address)
    {
        address = null;
        return Uri.TryCreate(text.Trim(), UriKind.Absolute, out address)
            && address.Scheme is "http" or "https"
            && address.UserInfo.Length == 0
            && address.AbsolutePath == "/"
            && address.Query.Length == 0
            && address.Fragment.Length == 0;
    }

    private bool HasFeedAccessFor(ServerProfile profile) => _state.HasFeedAccess(profile);

    private static (string Status, string Detail) DescribeConnectionFailure(Exception error) => error switch
    {
        IOException io when io.Message.Contains("timed out", StringComparison.OrdinalIgnoreCase)
            || io.Message.Contains("did not respond in time", StringComparison.OrdinalIgnoreCase)
            => ("Timeout", io.Message),
        IOException io => ("Unavailable", string.IsNullOrWhiteSpace(io.Message) ? "The server connection could not be established." : io.Message),
        UpdaterException updater => ("Unsuccessful", updater.Message),
        XmlException => ("Unsuccessful", "A configuration or server response contains malformed XML."),
        UnauthorizedAccessException => ("Unsuccessful", "Windows denied access while checking the server."),
        _ => ("Unsuccessful", "The server connection could not be checked.")
    };
    private void ApplyTheme()
    {
        bool dark = Theme == "Dark";
        if (Theme == "System")
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            dark = key?.GetValue("AppsUseLightTheme") is 0;
        }
        // Named map avoids index drift when tokens are added for the 1.3.0 redesign.
        var colors = dark
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Canvas"] = "#121A16", ["Sidebar"] = "#0E241C", ["Surface"] = "#1C2921", ["Elevated"] = "#24352B",
                ["Ink"] = "#F1F5F2", ["Muted"] = "#A9BAAF", ["Line"] = "#314338", ["Quiet"] = "#1A2A22",
                ["Accent"] = "#2F6B4A", ["StatusBrush"] = "#22362C", ["Gold"] = "#E8C36A", ["ErrorBrush"] = "#E57373",
                ["SuccessBrush"] = "#82C995", ["WarningBrush"] = "#E9B85D", ["InfoBrush"] = "#82B5DB", ["FocusBrush"] = "#E8C36A",
                ["PrimaryText"] = "#F5FFF2", ["SidebarText"] = "#E0EBE0", ["SidebarMuted"] = "#BBD1BD",
                ["NavHover"] = "#2A4336", ["NavSelected"] = "#355343"
            }
            : new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Canvas"] = "#F2F4EE", ["Sidebar"] = "#142A20", ["Surface"] = "#FFFFFF", ["Elevated"] = "#F7FAF4",
                ["Ink"] = "#182820", ["Muted"] = "#566458", ["Line"] = "#D5DED0", ["Quiet"] = "#E7EEE1",
                ["Accent"] = "#21523A", ["StatusBrush"] = "#E8F0E4", ["Gold"] = "#98631B", ["ErrorBrush"] = "#9B2C2C",
                ["SuccessBrush"] = "#2F6B45", ["WarningBrush"] = "#9A6B1F", ["InfoBrush"] = "#2F6F8F", ["FocusBrush"] = "#21523A",
                ["PrimaryText"] = "#F5FFF2", ["SidebarText"] = "#E0EBE0", ["SidebarMuted"] = "#BBD1BD",
                ["NavHover"] = "#2F4838", ["NavSelected"] = "#355343"
            };
        foreach (var pair in colors)
            Application.Current.Resources[pair.Key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(pair.Value));
    }
    private static int Number(string text, int min, int max, string name) => int.TryParse(text, out var value) && value >= min && value <= max
        ? value : throw new UpdaterException($"{name} must be between {min:N0} and {max:N0}.");
}
