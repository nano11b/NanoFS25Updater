using System.Text;
using System.Text.Json;

namespace NanoFS25Updater.Core;

public sealed record AnalyticsSample(
    DateTimeOffset At,
    string Metric,
    double Value,
    string? Unit,
    string? ProfileId);

public sealed record AnalyticsWindow(
    string Label,
    int Samples,
    double? Average,
    double? Last,
    double? Sum);

/// <summary>
/// Local-only performance samples. Nothing is transmitted.
/// </summary>
public sealed class LocalAnalyticsStore
{
    private readonly string _path;
    private const int MaxLines = 4_000;

    public LocalAnalyticsStore(string appDataDirectory)
    {
        var root = Path.Combine(Path.GetFullPath(appDataDirectory), "analytics");
        Directory.CreateDirectory(root);
        _path = Path.Combine(root, "samples.jsonl");
    }

    public async Task RecordAsync(string metric, double value, string? unit = null, string? profileId = null, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(metric)) return;
        FileSafety.RejectLinks(_path);
        var sample = new AnalyticsSample(DateTimeOffset.UtcNow, metric.Trim(), value, unit, profileId);
        await File.AppendAllTextAsync(_path, JsonSerializer.Serialize(sample) + "\n", Encoding.UTF8, token);
        await TrimAsync(token);
    }

    public async Task<IReadOnlyList<AnalyticsSample>> ReadAsync(DateTimeOffset? since = null, CancellationToken token = default)
    {
        if (!File.Exists(_path)) return [];
        FileSafety.RejectLinks(_path);
        var list = new List<AnalyticsSample>();
        foreach (var line in await File.ReadAllLinesAsync(_path, token))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                if (JsonSerializer.Deserialize<AnalyticsSample>(line) is { } row
                    && (since is null || row.At >= since))
                    list.Add(row);
            }
            catch (JsonException) { }
        }
        return list;
    }

    public static AnalyticsWindow Summarize(IEnumerable<AnalyticsSample> samples, string metric, string label, DateTimeOffset now, TimeSpan? window)
    {
        var slice = samples.Where(s => s.Metric.Equals(metric, StringComparison.OrdinalIgnoreCase)
            && (window is null || s.At >= now - window)).ToList();
        return new(
            label,
            slice.Count,
            slice.Count == 0 ? null : slice.Average(s => s.Value),
            slice.Count == 0 ? null : slice.OrderByDescending(s => s.At).First().Value,
            slice.Count == 0 ? null : slice.Sum(s => s.Value));
    }

    private async Task TrimAsync(CancellationToken token)
    {
        if (!File.Exists(_path)) return;
        var lines = await File.ReadAllLinesAsync(_path, token);
        if (lines.Length <= MaxLines) return;
        await File.WriteAllLinesAsync(_path, lines.Skip(lines.Length - MaxLines), token);
    }
}
