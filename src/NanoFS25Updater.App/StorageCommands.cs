using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NanoFS25Updater.Core;

namespace NanoFS25Updater.App;

public sealed partial class MainViewModel
{
    public ObservableCollection<StorageBucket> StorageBuckets { get; } = [];
    [ObservableProperty] private string storageTotal = "—";
    [ObservableProperty] private string storageFree = "—";
    [ObservableProperty] private string storageCleanupPreview = "Refresh storage to preview shared-cache cleanup.";
    [ObservableProperty] private bool storageEmpty = true;

    private void RefreshStorage()
    {
        string? mods = _profile is { Error: null, ModsDirectory: not null } ? _profile.ModsDirectory : null;
        string? profileCache = null;
        string? backups = null;
        if (mods is not null)
        {
            try
            {
                var paths = SyncPaths.Create(mods, _state.DirectoryPath, _settings.Server);
                profileCache = paths.Cache;
                backups = paths.Backups;
            }
            catch (UpdaterException) { }
        }
        var shared = SharedModCache.UnderAppData(_state.DirectoryPath).Root;
        var overview = StorageOverview.Measure(mods, profileCache, backups, shared, mods ?? _state.DirectoryPath);
        StorageBuckets.Clear();
        foreach (var bucket in overview.Buckets) StorageBuckets.Add(bucket);
        StorageTotal = overview.TotalLabel;
        StorageFree = overview.FreeLabel;
        StorageEmpty = overview.Buckets.All(b => b.Bytes == 0 && b.FileCount == 0);
        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var mod in _mods.Select(m => m.Local?.Sha256).Where(h => !string.IsNullOrWhiteSpace(h)))
            referenced.Add(mod!);
        bool indexReadable = true;
        try
        {
            var index = Path.Combine(shared, "index.json");
            indexReadable = !File.Exists(index) || File.ReadAllText(index).Length >= 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { indexReadable = false; }
        bool pending = false;
        try
        {
            if (_profile is { Error: null, ModsDirectory: not null })
                pending = File.Exists(SyncPaths.Create(_profile.ModsDirectory, _state.DirectoryPath, _settings.Server).Transaction);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException) { }
        var preview = StorageCleanupPlanner.Preview(shared, TimeSpan.FromDays(30), referenced, new HashSet<string>(StringComparer.OrdinalIgnoreCase), pending, indexReadable);
        StorageCleanupPreview = preview.Summary;
        OnPropertyChanged(nameof(StorageEmpty));
    }

    [RelayCommand]
    private void RefreshStorageView() => RefreshStorage();
}
