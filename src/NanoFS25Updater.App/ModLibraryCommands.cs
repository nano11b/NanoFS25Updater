using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.App;

public sealed partial class MainViewModel
{
    public ObservableCollection<ModLibraryEntry> ModLibraryRows { get; } = [];
    public ICollectionView FilteredModLibrary { get; private set; } =
        CollectionViewSource.GetDefaultView(new ObservableCollection<ModLibraryEntry>());
    [ObservableProperty] private string modLibrarySearch = "";
    [ObservableProperty] private string modLibraryFilter = "All archives";
    [ObservableProperty] private bool modLibraryEmpty = true;
    [ObservableProperty] private string modLibrarySummary = "Open this page to index local ZIPs and cached server listings.";
    public string[] ModLibraryFilters { get; } =
        ["All archives", "Local only", "Server only", "Both", "Verified", "Needs attention"];

    private void EnsureModLibraryView()
    {
        if (FilteredModLibrary.SourceCollection == ModLibraryRows) return;
        FilteredModLibrary = CollectionViewSource.GetDefaultView(ModLibraryRows);
        FilteredModLibrary.Filter = item => item is ModLibraryEntry entry && MatchesModLibrary(entry);
    }

    private bool MatchesModLibrary(ModLibraryEntry entry)
    {
        var filtered = ModLibraryIndex.Filter([entry], ModLibrarySearch, ModLibraryFilter);
        return filtered.Count > 0;
    }

    private async Task RefreshModLibraryAsync()
    {
        EnsureModLibraryView();
        IReadOnlyList<LocalMod>? local = null;
        IReadOnlyList<RemoteMod>? remotes = null;

        if (_plan is not null)
        {
            local = _plan.Mods.Where(m => m.Local is not null).Select(m => m.Local!).ToList();
            remotes = _plan.Mods.Where(m => m.Remote is not null).Select(m => m.Remote!).ToList();
        }
        else
        {
            if (_profile is { Error: null, ModsDirectory: not null })
            {
                try
                {
                    var paths = SyncPaths.Create(_profile.ModsDirectory, _state.DirectoryPath, _settings.Server);
                    local = await JsonFile.ReadAsync<List<LocalMod>>(paths.Hashes);
                }
                catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or UpdaterException)
                {
                    local = null;
                }
            }

            var cached = await ManifestStore.ReadAsync(_state.DirectoryPath, _settings.Server);
            remotes = cached?.Mods;
        }

        var entries = ModLibraryIndex.Build(local, remotes, _settings.Server.DisplayName);
        ModLibraryRows.Clear();
        foreach (var entry in entries) ModLibraryRows.Add(entry);
        FilteredModLibrary.Refresh();
        ModLibraryEmpty = !FilteredModLibrary.Cast<object>().Any();
        int localCount = entries.Count(e => e.Source is "Local" or "Both");
        int remoteCount = entries.Count(e => e.Source is "Server" or "Server DLC" or "Both");
        var cacheStats = SharedModCache.UnderAppData(_state.DirectoryPath).Stats();
        string cacheLabel = cacheStats.ObjectCount == 0
            ? "shared cache empty"
            : $"shared cache {cacheStats.ObjectCount} object(s) · {cacheStats.SizeLabel}";
        ModLibrarySummary = entries.Count == 0
            ? $"No archives indexed yet. Check the active server or verify local ZIPs first. ({cacheLabel})"
            : $"{entries.Count} known archive(s) · {localCount} local · {remoteCount} on server list · {cacheLabel}.";
        OnPropertyChanged(nameof(FilteredModLibrary));
        OnPropertyChanged(nameof(ModLibraryEmpty));
        await RefreshModCollectionsAsync();
    }

    partial void OnModLibrarySearchChanged(string value)
    {
        EnsureModLibraryView();
        FilteredModLibrary.Refresh();
        ModLibraryEmpty = !FilteredModLibrary.Cast<object>().Any();
    }

    partial void OnModLibraryFilterChanged(string value)
    {
        EnsureModLibraryView();
        FilteredModLibrary.Refresh();
        ModLibraryEmpty = !FilteredModLibrary.Cast<object>().Any();
    }

    [RelayCommand]
    private Task RefreshModLibraryList() => RefreshModLibraryAsync();
}
