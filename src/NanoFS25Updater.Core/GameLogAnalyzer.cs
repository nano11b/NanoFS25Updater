using System.Text;
using System.Text.RegularExpressions;

namespace NanoFS25Updater.Core;

public sealed record GameLogEntry(
    int LineNumber,
    string Severity,
    string Category,
    string Message,
    string Source,
    string? ModHint);

public sealed record GameLogGroup(string Category, string Severity, int Count, string Sample);

public sealed record GameLogReport(
    string Path,
    DateTimeOffset? ModifiedAt,
    int LineCount,
    IReadOnlyList<GameLogEntry> Entries,
    IReadOnlyList<GameLogGroup> Groups,
    string Summary);

/// <summary>
/// Parses supported FS25 log patterns. Reported game lines stay distinct from application notes.
/// Logs are never uploaded.
/// </summary>
public static partial class GameLogAnalyzer
{
    public const long MaxLogBytes = 10 * 1024 * 1024;

    public static FileInfo? LocateNewest(string profileDirectory)
    {
        FileSafety.RejectLinks(profileDirectory);
        string live = Path.Combine(profileDirectory, "log.txt");
        var logs = new List<FileInfo>();
        if (File.Exists(live)) logs.Add(new FileInfo(live));
        string archive = Path.Combine(profileDirectory, "logs");
        if (Directory.Exists(archive))
        {
            FileSafety.RejectLinks(archive);
            logs.AddRange(new DirectoryInfo(archive).EnumerateFiles("log_*.txt").OrderByDescending(f => f.Name).Take(5));
        }
        return logs.OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
    }

    public static async Task<GameLogReport> AnalyzeFileAsync(string path, CancellationToken token = default)
    {
        FileSafety.RejectLinks(path);
        var info = new FileInfo(path);
        if (!info.Exists) throw new UpdaterException("Select an existing FS25 log file.");
        if (info.Length > MaxLogBytes) throw new UpdaterException("The log file is larger than 10 MiB.");

        var entries = new List<GameLogEntry>();
        int lineNumber = 0;
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 64 * 1024, true);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        while (await reader.ReadLineAsync(token) is { } line)
        {
            lineNumber++;
            if (Classify(line, lineNumber) is { } entry) entries.Add(entry);
        }

        var groups = entries
            .GroupBy(e => e.Category + "\n" + e.Severity, StringComparer.OrdinalIgnoreCase)
            .Select(g => new GameLogGroup(g.First().Category, g.First().Severity, g.Count(), g.First().Message))
            .OrderByDescending(g => g.Count)
            .ThenBy(g => g.Category, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var summary = entries.Count == 0
            ? "No supported error or warning patterns were found. This does not prove the game session was healthy."
            : $"{entries.Count} supported finding(s) in {lineNumber} line(s). Game-reported text is shown separately from application notes.";
        return new(info.FullName, info.LastWriteTimeUtc, lineNumber, entries, groups, summary);
    }

    public static IReadOnlyList<GameLogEntry> Filter(
        IEnumerable<GameLogEntry> entries,
        string? search,
        string? severity,
        string? mod)
    {
        var query = (search ?? "").Trim();
        var sev = (severity ?? "").Trim();
        var modQuery = (mod ?? "").Trim();
        return entries.Where(e =>
            (query.Length == 0 || e.Message.Contains(query, StringComparison.OrdinalIgnoreCase)
                || e.Category.Contains(query, StringComparison.OrdinalIgnoreCase))
            && (sev.Length == 0 || sev.Equals("All", StringComparison.OrdinalIgnoreCase)
                || e.Severity.Equals(sev, StringComparison.OrdinalIgnoreCase))
            && (modQuery.Length == 0 || (e.ModHint ?? "").Contains(modQuery, StringComparison.OrdinalIgnoreCase)
                || e.Message.Contains(modQuery, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
    }

    public static string ExportRedacted(GameLogReport report)
    {
        var builder = new StringBuilder();
        builder.AppendLine("NanoFS25Updater sanitized game log report");
        builder.AppendLine("This export contains application-selected log lines. It is not uploaded.");
        builder.AppendLine(ActivityExport.Sanitize(report.Path));
        builder.AppendLine(report.Summary);
        foreach (var entry in report.Entries)
        {
            builder.Append(entry.LineNumber);
            builder.Append('\t');
            builder.Append(entry.Severity);
            builder.Append('\t');
            builder.Append(entry.Category);
            builder.Append('\t');
            builder.AppendLine(ActivityExport.Sanitize(entry.Message));
        }
        return builder.ToString();
    }

    private static GameLogEntry? Classify(string line, int lineNumber)
    {
        var text = line.Trim();
        if (text.Length == 0) return null;
        string? category = null;
        string severity = "Info";
        if (LuaError().IsMatch(text)) { category = "Lua error"; severity = "Error"; }
        else if (XmlError().IsMatch(text)) { category = "XML parsing"; severity = "Error"; }
        else if (MissingFile().IsMatch(text)) { category = "Missing file"; severity = "Error"; }
        else if (LoadFailure().IsMatch(text)) { category = "Mod loading"; severity = "Error"; }
        else if (DuplicateMod().IsMatch(text)) { category = "Duplicate mod"; severity = "Warning"; }
        else if (Dependency().IsMatch(text)) { category = "Dependency"; severity = "Warning"; }
        else if (ArchiveProblem().IsMatch(text)) { category = "Archive"; severity = "Error"; }
        else if (StartupError().IsMatch(text)) { category = "Startup"; severity = "Error"; }
        else if (text.Contains("Warning:", StringComparison.OrdinalIgnoreCase) || text.StartsWith("Warning", StringComparison.OrdinalIgnoreCase))
        { category = "Game warning"; severity = "Warning"; }
        else if (text.Contains("Error:", StringComparison.OrdinalIgnoreCase) || text.StartsWith("Error", StringComparison.OrdinalIgnoreCase))
        { category = "Game error"; severity = "Error"; }
        if (category is null) return null;
        return new(lineNumber, severity, category, text, "Game log", ModHint(text));
    }

    private static string? ModHint(string text)
    {
        var match = ModName().Match(text);
        return match.Success ? match.Groups["name"].Value : null;
    }

    [GeneratedRegex(@"lua(?:\s+call)?\s+error|script error|Error: Running LUA", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 80)]
    private static partial Regex LuaError();
    [GeneratedRegex(@"xml.*(pars|load).*fail|Error loading XML|XML Error", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 80)]
    private static partial Regex XmlError();
    [GeneratedRegex(@"could not (find|load|open)|missing (file|texture|i3d)|file not found", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 80)]
    private static partial Regex MissingFile();
    [GeneratedRegex(@"failed to load mod|could not load mod|Error loading mod", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 80)]
    private static partial Regex LoadFailure();
    [GeneratedRegex(@"duplicate mod|already loaded", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 80)]
    private static partial Regex DuplicateMod();
    [GeneratedRegex(@"missing dependenc|required mod|depends on", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 80)]
    private static partial Regex Dependency();
    [GeneratedRegex(@"invalid zip|corrupt(ed)? archive|failed to open archive", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 80)]
    private static partial Regex ArchiveProblem();
    [GeneratedRegex(@"failed to start|startup (error|failed)|could not initialize", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 80)]
    private static partial Regex StartupError();
    [GeneratedRegex(@"(?<name>FS25_[A-Za-z0-9_]{1,80}|[A-Za-z0-9_.-]{1,80}\.zip)", RegexOptions.CultureInvariant, 80)]
    private static partial Regex ModName();
}
