using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.App;

public sealed record ProfileChoice(string Id, string Label, bool Favorite = false, string Group = "", bool IsDefault = false);

/// <summary>Cached overview row for the Servers browser. Live fields apply only to the active profile.</summary>
public sealed record ServerBrowserRow(
    string Id,
    string Name,
    string Status,
    string Map,
    string Players,
    string GameVersion,
    string RequiredMods,
    string Compatibility,
    string PendingSize,
    string LastCheck,
    string LastSync,
    bool Favorite,
    string Group,
    bool IsActive,
    bool IsDefault,
    bool IsStale);

public sealed partial class MainViewModel
{
    public ObservableCollection<ProfileChoice> ServerProfileChoices { get; } = [];
    public ObservableCollection<ServerBrowserRow> ServerBrowserRows { get; } = [];
    public ICollectionView FilteredServerBrowser { get; private set; } = CollectionViewSource.GetDefaultView(new ObservableCollection<ServerBrowserRow>());
    [ObservableProperty] private string selectedServerProfileId = "impulse101";
    [ObservableProperty] private string newServerProfileName = "";
    [ObservableProperty] private string serverBrowserSearch = "";
    [ObservableProperty] private string serverBrowserFilter = "All servers";
    [ObservableProperty] private bool serverBrowserEmpty = true;
    private int _serverBrowserEpoch;
    public string[] ServerBrowserFilters { get; } =
        ["All servers", "Favorites", "Online", "Offline", "Unknown", "Active", "Recently used"];
    public string[] ProfileIconKeys { get; } = ["server", "farm", "star", "map", "wrench"];

    private void RefreshServerProfileChoices()
    {
        ServerProfileChoices.Clear();
        var defaultId = string.IsNullOrWhiteSpace(_settings.DefaultProfileId)
            ? _settings.ActiveProfileId
            : _settings.DefaultProfileId;
        foreach (var profile in (_settings.Profiles ?? [_settings.Server])
                     .OrderBy(p => p.SortOrder)
                     .ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            var label = profile.DisplayName;
            if (profile.Id.Equals(defaultId, StringComparison.OrdinalIgnoreCase))
                label += " (default)";
            if (profile.Favorite) label = "★ " + label;
            ServerProfileChoices.Add(new(
                profile.Id,
                label,
                profile.Favorite,
                profile.Group,
                profile.Id.Equals(defaultId, StringComparison.OrdinalIgnoreCase)));
        }
        SelectedServerProfileId = _settings.ActiveProfileId;
        OnPropertyChanged(nameof(ServerProfileChoices));
        OnPropertyChanged(nameof(DefaultServerProfileId));
        RefreshServerBrowser();
    }

    public string DefaultServerProfileId =>
        string.IsNullOrWhiteSpace(_settings.DefaultProfileId) ? _settings.ActiveProfileId : _settings.DefaultProfileId;

    private void EnsureServerBrowserView()
    {
        if (FilteredServerBrowser.SourceCollection == ServerBrowserRows) return;
        FilteredServerBrowser = CollectionViewSource.GetDefaultView(ServerBrowserRows);
        FilteredServerBrowser.Filter = item => item is ServerBrowserRow row && MatchesServerBrowser(row);
    }

    private bool MatchesServerBrowser(ServerBrowserRow row)
    {
        if (!string.IsNullOrWhiteSpace(ServerBrowserSearch)
            && row.Name.Contains(ServerBrowserSearch, StringComparison.OrdinalIgnoreCase) == false
            && row.Group.Contains(ServerBrowserSearch, StringComparison.OrdinalIgnoreCase) == false
            && row.Id.Contains(ServerBrowserSearch, StringComparison.OrdinalIgnoreCase) == false)
            return false;
        return ServerBrowserFilter switch
        {
            "Favorites" => row.Favorite,
            "Online" => row.Status.Contains("Online", StringComparison.OrdinalIgnoreCase)
                || row.Status.Contains("Connected", StringComparison.OrdinalIgnoreCase),
            "Offline" => row.Status.Contains("Offline", StringComparison.OrdinalIgnoreCase)
                || row.Status.Contains("Unavailable", StringComparison.OrdinalIgnoreCase),
            "Unknown" => row.Status.Contains("Unknown", StringComparison.OrdinalIgnoreCase)
                || row.Status.Contains("Unchecked", StringComparison.OrdinalIgnoreCase)
                || row.Status.Contains("Not checked", StringComparison.OrdinalIgnoreCase),
            "Active" => row.IsActive,
            "Recently used" => row.LastCheck is not ("—" or "Never" or "Not checked"),
            _ => true
        };
    }

    private void RefreshServerBrowser() => _ = RefreshServerBrowserAsync();

    private async Task RefreshServerBrowserAsync()
    {
        var epoch = ++_serverBrowserEpoch;
        EnsureServerBrowserView();
        var defaultId = DefaultServerProfileId;
        var profiles = (_settings.Profiles ?? [_settings.Server])
            .OrderByDescending(p => p.Favorite)
            .ThenBy(p => p.SortOrder)
            .ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var rows = new List<ServerBrowserRow>(profiles.Count);
        foreach (var profile in profiles)
        {
            bool active = profile.Id.Equals(_settings.ActiveProfileId, StringComparison.OrdinalIgnoreCase);
            string status, map, players, gameVersion, required, compatibility, pending, lastCheck, lastSync;
            bool stale;
            if (active)
            {
                status = string.IsNullOrWhiteSpace(Connection) ? "Unchecked" : Connection;
                map = MapName;
                players = Players;
                gameVersion = GameVersion;
                required = Required;
                compatibility = SyncStatus;
                pending = PendingSize;
                lastCheck = LastCheck;
                lastSync = LastSync;
                stale = ServerDataStale;
            }
            else
            {
                // Hydrate from on-disk cache only — never poll inactive profiles here.
                var cached = await ManifestStore.ReadAsync(_state.DirectoryPath, profile);
                var overview = cached is null
                    ? CachedServerOverview.NeverChecked(profile.LastAccessedAt)
                    : CachedServerOverview.FromSnapshot(cached);
                status = overview.Status;
                map = overview.Map;
                players = overview.Players;
                gameVersion = overview.GameVersion;
                required = overview.RequiredMods;
                compatibility = overview.Compatibility;
                pending = overview.PendingSize;
                lastCheck = overview.LastCheck;
                lastSync = "—";
                stale = overview.Stale;
            }

            rows.Add(new(
                profile.Id,
                profile.DisplayName,
                status,
                map,
                players,
                gameVersion,
                required,
                compatibility,
                pending,
                lastCheck,
                lastSync,
                profile.Favorite,
                string.IsNullOrWhiteSpace(profile.Group) ? "Ungrouped" : profile.Group,
                active,
                profile.Id.Equals(defaultId, StringComparison.OrdinalIgnoreCase),
                stale));
        }

        if (epoch != _serverBrowserEpoch) return;
        ServerBrowserRows.Clear();
        foreach (var row in rows) ServerBrowserRows.Add(row);
        ServerBrowserEmpty = !FilteredServerBrowser.Cast<object>().Any();
        FilteredServerBrowser.Refresh();
        OnPropertyChanged(nameof(FilteredServerBrowser));
        OnPropertyChanged(nameof(ServerBrowserEmpty));
    }

    partial void OnServerBrowserSearchChanged(string value)
    {
        EnsureServerBrowserView();
        FilteredServerBrowser.Refresh();
        ServerBrowserEmpty = !FilteredServerBrowser.Cast<object>().Any();
    }

    partial void OnServerBrowserFilterChanged(string value)
    {
        EnsureServerBrowserView();
        FilteredServerBrowser.Refresh();
        ServerBrowserEmpty = !FilteredServerBrowser.Cast<object>().Any();
    }

    [RelayCommand]
    private Task RefreshServerBrowserList() => RefreshServerBrowserAsync();

    [RelayCommand]
    private async Task MoveServerProfileAsync(string? direction)
    {
        if (Busy) return;
        int delta = string.Equals(direction, "up", StringComparison.OrdinalIgnoreCase) ? -1
            : string.Equals(direction, "down", StringComparison.OrdinalIgnoreCase) ? 1
            : 0;
        if (delta == 0 || string.IsNullOrWhiteSpace(SelectedServerProfileId)) return;
        var profiles = ProfileOrdering.Move(_settings.Profiles ?? [_settings.Server], SelectedServerProfileId, delta);
        var active = profiles.First(p => p.Id.Equals(_settings.ActiveProfileId, StringComparison.OrdinalIgnoreCase));
        _settings = AppState.Normalize(_settings with { Profiles = profiles.ToList(), Server = active });
        await _state.SaveAsync(_settings);
        LoadSettings();
        Message = "Server profile order updated.";
        _log.Write("settings", $"Reordered server profile {SelectedServerProfileId} ({direction}).");
    }

    [RelayCommand]
    private async Task ActivateServerFromBrowserAsync(string? profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId)) return;
        if (Busy)
        {
            Message = "Wait for the current operation before switching servers.";
            return;
        }

        SelectedServerProfileId = profileId;
        var name = (_settings.Profiles ?? [_settings.Server])
            .FirstOrDefault(p => p.Id.Equals(profileId, StringComparison.OrdinalIgnoreCase))?.DisplayName
            ?? profileId;
        if (!profileId.Equals(_settings.ActiveProfileId, StringComparison.OrdinalIgnoreCase))
        {
            await SwitchServerProfileAsync();
            if (!profileId.Equals(_settings.ActiveProfileId, StringComparison.OrdinalIgnoreCase))
                return; // switch cancelled (e.g. unsaved settings)
        }
        else
            RefreshServerBrowser();

        Navigate("Dashboard");
        Message = $"Preparing switch preview for {name}…";
        if (HasFeedAccess())
            await CheckInternalAsync(false);
        bool configurationReady = _game is not null && _profile is { Error: null, ModsDirectory: not null };
        var summary = SwitchPreview.Summarize(name, _plan, configurationReady, _offline);
        Message = summary;
        ShowBanner(
            $"Server switch · {name}",
            summary,
            _plan?.Ready == true && !_offline ? "Info" : "Warning");
        _log.Write("settings", $"Switch preview for {profileId}: {summary}");
        RefreshServerBrowser();
    }

    [RelayCommand]
    private async Task FavoriteServerFromBrowserAsync(string? profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId)) return;
        SelectedServerProfileId = profileId;
        await ToggleFavoriteServerProfileAsync();
        RefreshServerBrowser();
    }

    [RelayCommand]
    private async Task SwitchServerProfileAsync()
    {
        if (Busy) { Message = "Wait for the current operation before switching servers."; return; }
        if (string.IsNullOrWhiteSpace(SelectedServerProfileId)
            || SelectedServerProfileId.Equals(_settings.ActiveProfileId, StringComparison.OrdinalIgnoreCase))
            return;
        if (HasUnsavedSettings && !Confirm("Discard unsaved settings and switch server profiles?", "Switch server profile"))
        {
            SelectedServerProfileId = _settings.ActiveProfileId;
            return;
        }

        var next = (_settings.Profiles ?? []).FirstOrDefault(p =>
            p.Id.Equals(SelectedServerProfileId, StringComparison.OrdinalIgnoreCase));
        if (next is null)
        {
            Message = "That server profile is no longer available.";
            RefreshServerProfileChoices();
            return;
        }

        next = next with { LastAccessedAt = DateTimeOffset.UtcNow };
        var profiles = (_settings.Profiles ?? []).Select(p =>
            p.Id.Equals(next.Id, StringComparison.OrdinalIgnoreCase) ? next : p).ToList();
        _settings = AppState.Normalize(_settings with
        {
            ActiveProfileId = next.Id,
            Server = next,
            Profiles = profiles
        });
        await _state.SaveAsync(_settings);
        ClearPlan();
        _snapshot = null;
        _previous = null;
        MapImage = null;
        Connection = "Unchecked";
        _offline = false;
        LoadSettings();
        Message = $"Switched to {next.DisplayName}. Check the server to refresh mods.";
        _log.Write("settings", $"Active server profile set to {next.Id}.");
    }

    [RelayCommand]
    private async Task AddServerProfileAsync()
    {
        if (Busy) return;
        var name = string.IsNullOrWhiteSpace(NewServerProfileName) ? "New server" : NewServerProfileName.Trim();
        if (name.Length > 80) name = name[..80];
        var id = "server-" + Guid.NewGuid().ToString("N")[..8];
        var created = new ServerProfile
        {
            Id = id,
            DisplayName = name,
            BaseUrl = new Uri("https://example.invalid/"),
            SortOrder = (_settings.Profiles?.Count ?? 0)
        };
        var profiles = (_settings.Profiles ?? [_settings.Server]).ToList();
        profiles.Add(created);
        _settings = AppState.Normalize(_settings with
        {
            Profiles = profiles,
            ActiveProfileId = created.Id,
            Server = created
        });
        await _state.SaveAsync(_settings);
        ClearPlan();
        Connection = "Unchecked";
        NewServerProfileName = "";
        LoadSettings();
        Message = $"Added “{created.DisplayName}”. Set the server address and test the connection.";
        _log.Write("settings", $"Added server profile {created.Id}.");
        Navigate("Settings");
        SettingsCategory = "Server Profiles";
    }

    [RelayCommand]
    private async Task RemoveServerProfileAsync()
    {
        if (Busy) return;
        var profiles = (_settings.Profiles ?? [_settings.Server]).ToList();
        if (profiles.Count <= 1)
        {
            Message = "Keep at least one server profile.";
            return;
        }
        var target = profiles.FirstOrDefault(p => p.Id.Equals(SelectedServerProfileId, StringComparison.OrdinalIgnoreCase))
            ?? _settings.Server;
        if (!Confirm(
                $"Remove “{target.DisplayName}” from NanoFS25Updater? Local mods and backups are not deleted.",
                "Remove server profile"))
            return;

        profiles.RemoveAll(p => p.Id.Equals(target.Id, StringComparison.OrdinalIgnoreCase));
        var nextActive = profiles.FirstOrDefault(p =>
                p.Id.Equals(_settings.DefaultProfileId, StringComparison.OrdinalIgnoreCase))
            ?? profiles[0];
        var defaultId = _settings.DefaultProfileId.Equals(target.Id, StringComparison.OrdinalIgnoreCase)
            ? nextActive.Id
            : _settings.DefaultProfileId;
        _settings = AppState.Normalize(_settings with
        {
            Profiles = profiles,
            ActiveProfileId = nextActive.Id,
            DefaultProfileId = defaultId,
            Server = nextActive
        });
        await _state.SaveAsync(_settings);
        ClearPlan();
        _snapshot = null;
        Connection = "Unchecked";
        LoadSettings();
        Message = $"Removed “{target.DisplayName}”. Mods on disk were left unchanged.";
        _log.Write("settings", $"Removed server profile {target.Id}.");
    }

    [RelayCommand]
    private async Task RenameServerProfileAsync()
    {
        if (Busy) return;
        var name = string.IsNullOrWhiteSpace(NewServerProfileName) ? null : NewServerProfileName.Trim();
        if (name is null || name.Length == 0)
        {
            Message = "Enter a new display name first.";
            return;
        }
        if (name.Length > 80) name = name[..80];
        var profiles = (_settings.Profiles ?? [_settings.Server]).ToList();
        var index = profiles.FindIndex(p => p.Id.Equals(SelectedServerProfileId, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            Message = "Select a server profile to rename.";
            return;
        }
        profiles[index] = profiles[index] with { DisplayName = name };
        var active = profiles.First(p => p.Id.Equals(_settings.ActiveProfileId, StringComparison.OrdinalIgnoreCase));
        _settings = AppState.Normalize(_settings with { Profiles = profiles, Server = active });
        await _state.SaveAsync(_settings);
        NewServerProfileName = "";
        LoadSettings();
        Message = $"Renamed profile to “{name}”.";
        _log.Write("settings", $"Renamed server profile {profiles[index].Id}.");
    }

    [RelayCommand]
    private async Task ToggleFavoriteServerProfileAsync()
    {
        if (Busy) return;
        var profiles = (_settings.Profiles ?? [_settings.Server]).ToList();
        var index = profiles.FindIndex(p => p.Id.Equals(SelectedServerProfileId, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return;
        profiles[index] = profiles[index] with { Favorite = !profiles[index].Favorite };
        var active = profiles.First(p => p.Id.Equals(_settings.ActiveProfileId, StringComparison.OrdinalIgnoreCase));
        _settings = AppState.Normalize(_settings with { Profiles = profiles, Server = active });
        await _state.SaveAsync(_settings);
        LoadSettings();
        Message = profiles[index].Favorite
            ? $"Marked “{profiles[index].DisplayName}” as a favorite."
            : $"Removed “{profiles[index].DisplayName}” from favorites.";
    }

    [RelayCommand]
    private async Task SetDefaultServerProfileAsync()
    {
        if (Busy) return;
        var id = SelectedServerProfileId;
        if (string.IsNullOrWhiteSpace(id)
            || !(_settings.Profiles ?? []).Any(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
        {
            Message = "Select a server profile to use as the default.";
            return;
        }
        _settings = AppState.Normalize(_settings with { DefaultProfileId = id });
        await _state.SaveAsync(_settings);
        LoadSettings();
        Message = "Default server profile updated. Upgrades will not overwrite this choice.";
        _log.Write("settings", $"Default server profile set to {id}.");
    }

    [RelayCommand]
    private async Task DuplicateServerProfileAsync()
    {
        if (Busy) return;
        var source = _settings.Server;
        var copyId = source.Id + "-" + Guid.NewGuid().ToString("N")[..6];
        var copy = source with
        {
            Id = copyId,
            DisplayName = source.DisplayName + " (copy)"
        };
        var profiles = (_settings.Profiles ?? [source]).ToList();
        profiles.Add(copy);
        _settings = AppState.Normalize(_settings with
        {
            Profiles = profiles,
            ActiveProfileId = copy.Id,
            Server = copy
        });
        await _state.SaveAsync(_settings);
        ClearPlan();
        Connection = "Unchecked";
        LoadSettings();
        Message = $"Duplicated profile as {copy.DisplayName}. Review the address before connecting.";
        _log.Write("settings", $"Duplicated server profile to {copy.Id}.");
    }

    [RelayCommand]
    private void ExportServerProfile()
    {
        var profile = _settings.Server;
        var dialog = new SaveFileDialog
        {
            Title = "Export server profile",
            Filter = "JSON profile (*.json)|*.json",
            FileName = $"nanofs25-profile-{profile.Id}.json",
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog() != true) return;
        var export = new
        {
            profile.Id,
            profile.DisplayName,
            profile.Provider,
            baseUrl = profile.BaseUrl.GetLeftPart(UriPartial.Authority),
            profile.StatsPath,
            profile.MapPath,
            profile.SavePath,
            profile.ListingPath,
            profile.PackPath,
            profile.PreferIndividual,
            profile.UseGiantsArchiveHash,
            profile.StatsSeconds,
            profile.ManifestSeconds,
            profile.MapSeconds,
            profile.Favorite,
            profile.Group,
            profile.IconKey,
            profile.SortOrder
        };
        File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(export, new JsonSerializerOptions { WriteIndented = true }));
        Message = "Server profile exported without feed codes or credentials.";
        _log.Write("settings", "Exported non-secret server profile.");
    }

    [RelayCommand]
    private async Task ImportServerProfileAsync()
    {
        if (Busy) return;
        var dialog = new OpenFileDialog
        {
            Title = "Import server profile",
            Filter = "JSON profile (*.json)|*.json",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var json = await File.ReadAllTextAsync(dialog.FileName);
            var imported = ProfileImport.Parse(json);
            var profiles = (_settings.Profiles ?? [_settings.Server]).ToList();
            if (profiles.Any(p => p.Id.Equals(imported.Id, StringComparison.OrdinalIgnoreCase)))
                imported = imported with { Id = imported.Id + "-" + Guid.NewGuid().ToString("N")[..4] };
            profiles.Add(imported);
            if (!Confirm(
                    $"Import “{imported.DisplayName}” and switch to it? Feed codes are never imported — enter one in Settings if required.",
                    "Import server profile"))
                return;
            _settings = AppState.Normalize(_settings with
            {
                Profiles = profiles,
                ActiveProfileId = imported.Id,
                Server = imported
            });
            await _state.SaveAsync(_settings);
            ClearPlan();
            _snapshot = null;
            Connection = "Unchecked";
            LoadSettings();
            Message = $"Imported {imported.DisplayName}. Test the connection before synchronizing.";
            _log.Write("settings", $"Imported server profile {imported.Id}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException or JsonException)
        {
            Message = ex is UpdaterException update ? update.Message : "The profile file could not be imported.";
        }
    }
}
