using System.Text;
using System.Text.Json;

namespace NanoFS25Updater.Core;

public sealed record AppNotification(
    string Id,
    DateTimeOffset At,
    string Title,
    string Body,
    string Kind,
    bool Read);

/// <summary>
/// In-app notification history (JSONL). Tray notifications remain optional and separate.
/// </summary>
public sealed class NotificationCenterStore
{
    private readonly string _path;
    private const int MaxEntries = 400;

    public NotificationCenterStore(string appDataDirectory)
    {
        var root = Path.Combine(Path.GetFullPath(appDataDirectory), "notifications");
        Directory.CreateDirectory(root);
        _path = Path.Combine(root, "center.jsonl");
    }

    public string FilePath => _path;

    public async Task AppendAsync(string title, string body, string kind = "Info", CancellationToken token = default)
    {
        var entry = new AppNotification(
            Guid.NewGuid().ToString("N"),
            DateTimeOffset.UtcNow,
            (title ?? "").Trim(),
            (body ?? "").Trim(),
            string.IsNullOrWhiteSpace(kind) ? "Info" : kind.Trim(),
            false);
        if (entry.Title.Length == 0) return;
        FileSafety.RejectLinks(_path);
        await File.AppendAllTextAsync(_path, JsonSerializer.Serialize(entry) + "\n", Encoding.UTF8, token);
        await TrimAsync(token);
    }

    public async Task<IReadOnlyList<AppNotification>> ReadAsync(int limit = 100, CancellationToken token = default)
    {
        if (!File.Exists(_path)) return [];
        FileSafety.RejectLinks(_path);
        var lines = await File.ReadAllLinesAsync(_path, token);
        var list = new List<AppNotification>();
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                var row = JsonSerializer.Deserialize<AppNotification>(line);
                if (row is not null) list.Add(row);
            }
            catch (JsonException) { }
        }
        return list.OrderByDescending(n => n.At).Take(Math.Clamp(limit, 1, MaxEntries)).ToList();
    }

    public async Task MarkReadAsync(IEnumerable<string> ids, CancellationToken token = default)
    {
        var wanted = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
        if (wanted.Count == 0 || !File.Exists(_path)) return;
        var rows = await ReadAsync(MaxEntries, token);
        var updated = rows.Select(n => wanted.Contains(n.Id) ? n with { Read = true } : n)
            .OrderBy(n => n.At)
            .ToList();
        await RewriteAsync(updated, token);
    }

    public async Task MarkAllReadAsync(CancellationToken token = default)
    {
        var rows = await ReadAsync(MaxEntries, token);
        await RewriteAsync(rows.Select(n => n with { Read = true }).OrderBy(n => n.At).ToList(), token);
    }

    private async Task RewriteAsync(IReadOnlyList<AppNotification> rows, CancellationToken token)
    {
        FileSafety.RejectLinks(_path);
        var builder = new StringBuilder();
        foreach (var row in rows.TakeLast(MaxEntries))
            builder.Append(JsonSerializer.Serialize(row)).Append('\n');
        await File.WriteAllTextAsync(_path, builder.ToString(), Encoding.UTF8, token);
    }

    private async Task TrimAsync(CancellationToken token)
    {
        var rows = await ReadAsync(MaxEntries + 50, token);
        if (rows.Count <= MaxEntries) return;
        await RewriteAsync(rows.Take(MaxEntries).Reverse().ToList(), token);
    }
}
