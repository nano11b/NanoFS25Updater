using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.App;

public sealed record ProfileChoice(string Id, string Label, bool Favorite = false, string Group = "", bool IsDefault = false);

public sealed partial class MainViewModel
{
    public ObservableCollection<ProfileChoice> ServerProfileChoices { get; } = [];
    [ObservableProperty] private string selectedServerProfileId = "impulse101";
    [ObservableProperty] private string newServerProfileName = "";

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
    }

    public string DefaultServerProfileId =>
        string.IsNullOrWhiteSpace(_settings.DefaultProfileId) ? _settings.ActiveProfileId : _settings.DefaultProfileId;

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
