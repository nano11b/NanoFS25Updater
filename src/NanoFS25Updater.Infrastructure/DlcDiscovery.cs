using System.Text.RegularExpressions;
using NanoFS25Updater.Core;

namespace NanoFS25Updater.Infrastructure;

public static partial class DlcDiscovery
{
    public static IReadOnlyDictionary<string, PlatformMod> Read(GameInstallation? game, GameProfile? profile)
    {
        var result = new Dictionary<string, PlatformMod>(StringComparer.OrdinalIgnoreCase);
        if (game is null || profile is null) return result;
        try
        {
            var log = NewestLog(profile.Directory);
            if (log is null || log.Length > 10 * 1024 * 1024 || log.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-7)) return result;
            FileSafety.RejectLinks(log.FullName);
            foreach (var line in File.ReadLines(log.FullName))
            {
                if (!line.Contains("Available dlc:", StringComparison.OrdinalIgnoreCase)) continue;
                var match = DlcLine().Match(line);
                if (!match.Success) continue;
                var name = match.Groups["name"].Value;
                var asset = name["pdlc_".Length..] + ".dlc";
                var content = new[] { game.Directory, profile.Directory }.Select(path => Path.Combine(path, "pdlc", asset))
                    .Where(File.Exists).Select(path => new FileInfo(path)).ToArray();
                if (content.Length == 0 || content.Any(f => f.LastWriteTimeUtc > log.LastWriteTimeUtc
                    || f.CreationTimeUtc > log.LastWriteTimeUtc || f.Attributes.HasFlag(FileAttributes.ReparsePoint))) continue;
                result[name] = new(match.Groups["version"].Value, match.Groups["hash"].Value);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException or RegexMatchTimeoutException) { }
        return result;
    }

    private static FileInfo? NewestLog(string directory)
    {
        string live = Path.Combine(directory, "log.txt");
        var logs = new List<FileInfo>();
        if (File.Exists(live)) logs.Add(new FileInfo(live));
        string archive = Path.Combine(directory, "logs");
        if (Directory.Exists(archive))
        {
            FileSafety.RejectLinks(archive);
            logs.AddRange(new DirectoryInfo(archive).EnumerateFiles("log_*.txt").OrderByDescending(f => f.Name).Take(5));
        }
        return logs.OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
    }

    [GeneratedRegex(@"Available dlc:\s*\(Hash:\s*(?<hash>[0-9A-Fa-f]{32})\)\s*\(Version:\s*(?<version>[0-9.]{1,35})\)\s*(?<name>pdlc_[A-Za-z0-9_]{1,100})(?:\s|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 100)]
    private static partial Regex DlcLine();
}
