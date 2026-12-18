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

public sealed record ProfileChoice(string Id, string Label);

public sealed partial class MainViewModel
{
    public ObservableCollection<ProfileChoice> ServerProfileChoices { get; } = [];
    [ObservableProperty] private string selectedServerProfileId = "impulse101";

    private void RefreshServerProfileChoices()
    {
        ServerProfileChoices.Clear();
        foreach (var profile in _settings.Profiles ?? [_settings.Server])
            ServerProfileChoices.Add(new(profile.Id, profile.DisplayName));
        SelectedServerProfileId = _settings.ActiveProfileId;
        OnPropertyChanged(nameof(ServerProfileChoices));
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

        _settings = AppState.Normalize(_settings with { ActiveProfileId = next.Id, Server = next });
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
            profile.MapSeconds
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
