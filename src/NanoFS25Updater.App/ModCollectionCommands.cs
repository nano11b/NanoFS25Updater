using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using NanoFS25Updater.Core;

namespace NanoFS25Updater.App;

public sealed partial class MainViewModel
{
    public ObservableCollection<ModCollection> ModCollections { get; } = [];
    [ObservableProperty] private string? selectedModCollectionId;
    [ObservableProperty] private string newModCollectionName = "";
    [ObservableProperty] private string modCollectionCompatibility = "Select a collection to compare against the library index.";
    [ObservableProperty] private bool modCollectionsEmpty = true;

    private ModCollectionStore CollectionStore => new(_state.DirectoryPath);

    private async Task RefreshModCollectionsAsync()
    {
        var collections = await CollectionStore.LoadAsync();
        ModCollections.Clear();
        foreach (var collection in collections) ModCollections.Add(collection);
        ModCollectionsEmpty = ModCollections.Count == 0;
        if (SelectedModCollectionId is not null
            && !ModCollections.Any(c => c.Id.Equals(SelectedModCollectionId, StringComparison.OrdinalIgnoreCase)))
            SelectedModCollectionId = null;
        UpdateCollectionCompatibility();
        OnPropertyChanged(nameof(ModCollectionsEmpty));
    }

    private void UpdateCollectionCompatibility()
    {
        var selected = ModCollections.FirstOrDefault(c =>
            SelectedModCollectionId is not null
            && c.Id.Equals(SelectedModCollectionId, StringComparison.OrdinalIgnoreCase));
        if (selected is null)
        {
            ModCollectionCompatibility = ModCollectionsEmpty
                ? "Create a collection to track a named set of archives."
                : "Select a collection to compare against the library index.";
            return;
        }
        var compat = ModCollectionStore.Compatibility(selected, ModLibraryRows);
        ModCollectionCompatibility = $"{selected.Name}: {compat.Summary}";
    }

    partial void OnSelectedModCollectionIdChanged(string? value) => UpdateCollectionCompatibility();

    [RelayCommand]
    private async Task CreateModCollectionAsync()
    {
        if (Busy) return;
        var created = ModCollectionStore.Create(NewModCollectionName);
        var collections = (await CollectionStore.LoadAsync()).ToList();
        collections.Add(created);
        await CollectionStore.SaveAsync(collections);
        NewModCollectionName = "";
        SelectedModCollectionId = created.Id;
        await RefreshModCollectionsAsync();
        Message = $"Created collection “{created.Name}”.";
        _log.Write("library", $"Created mod collection {created.Id}.");
    }

    [RelayCommand]
    private async Task DeleteModCollectionAsync()
    {
        if (Busy || string.IsNullOrWhiteSpace(SelectedModCollectionId)) return;
        var target = ModCollections.FirstOrDefault(c =>
            c.Id.Equals(SelectedModCollectionId, StringComparison.OrdinalIgnoreCase));
        if (target is null) return;
        if (!Confirm($"Remove collection “{target.Name}”? Archives on disk are not deleted.", "Remove collection"))
            return;
        var collections = (await CollectionStore.LoadAsync())
            .Where(c => !c.Id.Equals(target.Id, StringComparison.OrdinalIgnoreCase))
            .ToList();
        await CollectionStore.SaveAsync(collections);
        SelectedModCollectionId = null;
        await RefreshModCollectionsAsync();
        Message = $"Removed collection “{target.Name}”.";
        _log.Write("library", $"Removed mod collection {target.Id}.");
    }

    [RelayCommand]
    private async Task AddLibrarySelectionToCollectionAsync(string? fileName)
    {
        if (Busy || string.IsNullOrWhiteSpace(SelectedModCollectionId))
        {
            Message = "Select a collection first.";
            return;
        }
        if (string.IsNullOrWhiteSpace(fileName) || !FileSafety.IsModFile(fileName))
        {
            Message = "Choose a library archive with a ZIP filename.";
            return;
        }
        var collections = (await CollectionStore.LoadAsync()).ToList();
        var index = collections.FindIndex(c => c.Id.Equals(SelectedModCollectionId, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return;
        collections[index] = ModCollectionStore.AddFiles(collections[index], [fileName]);
        await CollectionStore.SaveAsync(collections);
        await RefreshModCollectionsAsync();
        Message = $"Added {fileName} to “{collections[index].Name}”.";
    }

    [RelayCommand]
    private async Task CaptureLibraryIntoCollectionAsync()
    {
        if (Busy || string.IsNullOrWhiteSpace(SelectedModCollectionId))
        {
            Message = "Select a collection first.";
            return;
        }
        var files = ModLibraryRows
            .Select(e => e.FileName)
            .Where(f => f is not null && FileSafety.IsModFile(f))
            .Cast<string>()
            .ToList();
        if (files.Count == 0)
        {
            Message = "Refresh the library index before capturing archives.";
            return;
        }
        var collections = (await CollectionStore.LoadAsync()).ToList();
        var index = collections.FindIndex(c => c.Id.Equals(SelectedModCollectionId, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return;
        collections[index] = ModCollectionStore.WithFiles(collections[index], files);
        await CollectionStore.SaveAsync(collections);
        await RefreshModCollectionsAsync();
        Message = $"Captured {files.Count} archive(s) into “{collections[index].Name}”.";
        _log.Write("library", $"Captured library into collection {collections[index].Id}.");
    }

    [RelayCommand]
    private void ExportModCollection()
    {
        var target = ModCollections.FirstOrDefault(c =>
            SelectedModCollectionId is not null
            && c.Id.Equals(SelectedModCollectionId, StringComparison.OrdinalIgnoreCase));
        if (target is null)
        {
            Message = "Select a collection to export.";
            return;
        }
        var dialog = new SaveFileDialog
        {
            Title = "Export mod collection",
            Filter = "JSON collection (*.json)|*.json",
            FileName = $"nanofs25-collection-{target.Id}.json",
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog() != true) return;
        File.WriteAllText(dialog.FileName, ModCollectionStore.Export(target));
        Message = "Mod collection exported.";
        _log.Write("library", $"Exported mod collection {target.Id}.");
    }

    [RelayCommand]
    private async Task ImportModCollectionAsync()
    {
        if (Busy) return;
        var dialog = new OpenFileDialog
        {
            Title = "Import mod collection",
            Filter = "JSON collection (*.json)|*.json",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var json = await File.ReadAllTextAsync(dialog.FileName);
            var imported = ModCollectionStore.Import(json);
            var collections = (await CollectionStore.LoadAsync()).ToList();
            if (collections.Any(c => c.Id.Equals(imported.Id, StringComparison.OrdinalIgnoreCase)))
                imported = imported with { Id = "collection-" + Guid.NewGuid().ToString("N")[..10] };
            collections.Add(imported);
            await CollectionStore.SaveAsync(collections);
            SelectedModCollectionId = imported.Id;
            await RefreshModCollectionsAsync();
            Message = $"Imported collection “{imported.Name}” ({imported.Count} archive(s)).";
            _log.Write("library", $"Imported mod collection {imported.Id}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException)
        {
            Message = ex is UpdaterException update ? update.Message : "The collection file could not be imported.";
        }
    }
}
