using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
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
    [ObservableProperty] private bool cachePack = true;
    [ObservableProperty] private bool preferIndividual = true;
    [ObservableProperty] private bool appUpdateAuto = true;
    [ObservableProperty] private int wizardStep;
    [ObservableProperty] private string wizardTitle = "";
    [ObservableProperty] private string wizardBody = "";
    [ObservableProperty] private string wizardAction = "Continue";

    public string WizardPosition => $"Step {WizardStep + 1} of 7";
    public Visibility WizardGame => WizardStep == 1 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WizardProfile => WizardStep == 2 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CodeInputVisibility => Uri.TryCreate(ServerAddress.Trim(), UriKind.Absolute, out var address) &&
        (_settings.Server with { BaseUrl = address }).CommunityFeed is not null ? Visibility.Collapsed : Visibility.Visible;
    partial void OnServerAddressChanged(string value) => OnPropertyChanged(nameof(CodeInputVisibility));
    public Visibility WizardConnect => WizardStep == 3 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WizardSync => WizardStep is 4 or 5 or 6 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WizardLaunch => WizardStep == 6 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WizardBack => WizardStep > 0 ? Visibility.Visible : Visibility.Collapsed;

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private void LoadSettings()
    {
        GameDirectory = _settings.GameDirectory ?? "";
        ProfilePath = _settings.GameProfile ?? "";
        ServerName = _settings.Server.DisplayName;
        ServerAddress = _settings.Server.BaseUrl.GetLeftPart(UriPartial.Authority);
        Theme = _settings.Theme;
        Tray = _settings.Tray;
        MinimizeToTray = _settings.MinimizeToTray;
        AutoCheck = _settings.AutoCheck;
        AutoSync = _settings.AutoSync;
        Notifications = _settings.Notifications;
        CachePack = _settings.Download.CachePack;
        PreferIndividual = _settings.Server.PreferIndividual;
        StatsInterval = _settings.Server.StatsSeconds.ToString();
        ManifestInterval = _settings.Server.ManifestSeconds.ToString();
        MapInterval = _settings.Server.MapSeconds.ToString();
        Concurrency = _settings.Download.Concurrency.ToString();
        Bandwidth = _settings.Download.LimitKiBPerSecond.ToString();
        ReleaseSource = _settings.Release.Manifest?.AbsoluteUri ?? "";
        ReleaseChannel = _settings.Release.Channel;
        AppUpdateAuto = _settings.Release.AutoCheck;
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        Startup = key?.GetValue("NanoFS25Updater") is string;
        ApplyTheme();
        TrayChanged?.Invoke();
        RefreshFeedStatus();
        OnPropertyChanged(nameof(Transport));
    }

    private async Task DetectAsync(bool validate)
    {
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
        _log.Write("detection", $"Game detected: {_game is not null}. Mods folder usable: {_profile.Error is null}.");
    }

    [RelayCommand] private Task RedetectAsync() => RunAsync(async _ =>
    {
        await DetectAsync(true);
        Message = _profile?.Error ?? "Local configuration checked.";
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
            "data" => _state.DirectoryPath, _ => null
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

    [RelayCommand] private Task SaveAsync() => RunAsync(async token =>
    {
        await PersistAsync(token);
        await DetectAsync(true);
        Message = "Settings saved.";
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
        var server = _settings.Server with
        {
            BaseUrl = address, PreferIndividual = PreferIndividual, StatsSeconds = Number(StatsInterval, 30, 3600, "Status refresh"),
            ManifestSeconds = Number(ManifestInterval, 60, 86400, "Manifest refresh"), MapSeconds = Number(MapInterval, 60, 86400, "Map refresh")
        };
        var settings = _settings with
        {
            GameDirectory = Empty(GameDirectory), GameProfile = Empty(ProfilePath), Server = server, Theme = Theme, Tray = Tray,
            MinimizeToTray = MinimizeToTray, AutoCheck = AutoCheck, AutoSync = AutoSync, Notifications = Notifications,
            Download = new(Number(Concurrency, 1, 6, "Parallel downloads"), Number(Bandwidth, 0, 1024 * 1024, "Bandwidth limit"), CachePack),
            Release = new(release, ReleaseChannel, AppUpdateAuto)
        };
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
        if (WizardStep == 6) await PersistAsync(token);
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

    partial void OnThemeChanged(string value) => ApplyTheme();
    private void ApplyTheme()
    {
        bool dark = Theme == "Dark";
        if (Theme == "System")
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            dark = key?.GetValue("AppsUseLightTheme") is 0;
        }
        var colors = dark
            ? new[] { "#171E1A", "#202A23", "#EAF0E7", "#AABCAC", "#39463A", "#2C3B2E", "#C3E4AA", "#263D32", "#DDA95A" }
            : new[] { "#F4F5EF", "#FFFFFF", "#182820", "#566458", "#DCE3D8", "#E7EEE1", "#21523A", "#E8F0E4", "#98631B" };
        var keys = new[] { "Canvas", "Surface", "Ink", "Muted", "Line", "Quiet", "Accent", "StatusBrush", "Gold" };
        for (int i = 0; i < keys.Length; i++)
            Application.Current.Resources[keys[i]] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i]));
    }
    private static int Number(string text, int min, int max, string name) => int.TryParse(text, out var value) && value >= min && value <= max
        ? value : throw new UpdaterException($"{name} must be between {min:N0} and {max:N0}.");
}
