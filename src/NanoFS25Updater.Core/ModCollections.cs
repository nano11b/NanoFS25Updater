using System.Text.Json;

namespace NanoFS25Updater.Core;

/// <summary>
/// Named inventory of archive file names (collection profiles), distinct from server profiles.
/// </summary>
public sealed record ModCollection(
    string Id,
    string Name,
    string Notes,
    IReadOnlyList<string> FileNames,
    DateTimeOffset UpdatedAt)
{
    public int Count => FileNames.Count;
}

public sealed record ModCollectionDocument(IReadOnlyList<ModCollection> Collections);

/// <summary>
/// Persists mod collection profiles under app-data library/collections.json.
/// </summary>
public sealed class ModCollectionStore
{
    private readonly string _path;

    public ModCollectionStore(string appDataDirectory)
    {
        var root = Path.Combine(Path.GetFullPath(appDataDirectory), "library");
        Directory.CreateDirectory(root);
        _path = Path.Combine(root, "collections.json");
    }

    public string FilePath => _path;

    public async Task<IReadOnlyList<ModCollection>> LoadAsync(CancellationToken token = default)
    {
        try
        {
            var document = await JsonFile.ReadAsync<ModCollectionDocument>(_path, token);
            return Normalize(document?.Collections ?? []);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UpdaterException)
        {
            return [];
        }
    }

    public async Task SaveAsync(IEnumerable<ModCollection> collections, CancellationToken token = default)
    {
        var normalized = Normalize(collections);
        await JsonFile.WriteAsync(_path, new ModCollectionDocument(normalized), token);
    }

    public static ModCollection Create(string name, IEnumerable<string>? fileNames = null, string? notes = null)
    {
        var label = string.IsNullOrWhiteSpace(name) ? "New collection" : name.Trim();
        if (label.Length > 80) label = label[..80];
        return new(
            "collection-" + Guid.NewGuid().ToString("N")[..10],
            label,
            (notes ?? "").Trim(),
            NormalizeFiles(fileNames ?? []),
            DateTimeOffset.UtcNow);
    }

    public static ModCollection Rename(ModCollection collection, string name)
    {
        var label = string.IsNullOrWhiteSpace(name) ? collection.Name : name.Trim();
        if (label.Length > 80) label = label[..80];
        return collection with { Name = label, UpdatedAt = DateTimeOffset.UtcNow };
    }

    public static ModCollection WithFiles(ModCollection collection, IEnumerable<string> fileNames) =>
        collection with
        {
            FileNames = NormalizeFiles(fileNames),
            UpdatedAt = DateTimeOffset.UtcNow
        };

    public static ModCollection AddFiles(ModCollection collection, IEnumerable<string> fileNames) =>
        WithFiles(collection, collection.FileNames.Concat(fileNames));

    public static ModCollection RemoveFiles(ModCollection collection, IEnumerable<string> fileNames)
    {
        var remove = new HashSet<string>(fileNames.Where(FileSafety.IsModFile), StringComparer.OrdinalIgnoreCase);
        return WithFiles(collection, collection.FileNames.Where(f => !remove.Contains(f)));
    }

    public static string Export(ModCollection collection) =>
        JsonSerializer.Serialize(new
        {
            collection.Id,
            collection.Name,
            collection.Notes,
            collection.FileNames,
            collection.UpdatedAt
        }, new JsonSerializerOptions { WriteIndented = true });

    public static ModCollection Import(string json)
    {
        Draft draft;
        try
        {
            draft = JsonSerializer.Deserialize<Draft>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            }) ?? throw new UpdaterException("The collection file was empty.");
        }
        catch (JsonException)
        {
            throw new UpdaterException("The collection file is not valid JSON.");
        }

        var name = string.IsNullOrWhiteSpace(draft.Name) ? "Imported collection" : draft.Name.Trim();
        if (name.Length > 80) name = name[..80];
        var id = string.IsNullOrWhiteSpace(draft.Id)
            ? "collection-" + Guid.NewGuid().ToString("N")[..10]
            : draft.Id.Trim();
        return new(
            id,
            name,
            (draft.Notes ?? "").Trim(),
            NormalizeFiles(draft.FileNames ?? []),
            draft.UpdatedAt ?? DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// Summarizes how a collection compares to known library entries (present / missing / attention).
    /// </summary>
    public static ModCollectionCompatibility Compatibility(
        ModCollection collection,
        IEnumerable<ModLibraryEntry> library)
    {
        var byFile = library
            .Where(e => !string.IsNullOrWhiteSpace(e.FileName))
            .GroupBy(e => e.FileName!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        int present = 0, missing = 0, attention = 0;
        foreach (var file in collection.FileNames)
        {
            if (!byFile.TryGetValue(file, out var entry))
            {
                missing++;
                continue;
            }
            present++;
            if (entry.Integrity is "Corrupted" or "Invalid archive" or "Faulted")
                attention++;
        }
        return new(collection.Id, collection.Name, present, missing, attention);
    }

    private static IReadOnlyList<ModCollection> Normalize(IEnumerable<ModCollection> collections) =>
        collections
            .Where(c => !string.IsNullOrWhiteSpace(c.Id) && !string.IsNullOrWhiteSpace(c.Name))
            .GroupBy(c => c.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Select(c => c with
            {
                Name = c.Name.Trim(),
                Notes = (c.Notes ?? "").Trim(),
                FileNames = NormalizeFiles(c.FileNames ?? [])
            })
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static IReadOnlyList<string> NormalizeFiles(IEnumerable<string> files) =>
        files
            .Where(FileSafety.IsModFile)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private sealed record Draft(
        string? Id,
        string? Name,
        string? Notes,
        IReadOnlyList<string>? FileNames,
        DateTimeOffset? UpdatedAt);
}

public sealed record ModCollectionCompatibility(
    string CollectionId,
    string Name,
    int Present,
    int Missing,
    int Attention)
{
    public string Summary =>
        Missing == 0 && Attention == 0
            ? $"{Present} present · ready"
            : $"{Present} present · {Missing} missing · {Attention} need attention";
}
