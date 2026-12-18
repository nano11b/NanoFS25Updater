using System;
using System.Collections.ObjectModel;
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
        var preview = StorageOverview.PreviewSharedCacheCleanup(shared, TimeSpan.FromDays(30));
        StorageCleanupPreview = preview.Summary;
        OnPropertyChanged(nameof(StorageEmpty));
    }

    [RelayCommand]
    private void RefreshStorageView() => RefreshStorage();
}
