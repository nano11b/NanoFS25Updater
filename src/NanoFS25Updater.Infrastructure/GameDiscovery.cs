using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;
using NanoFS25Updater.Core;

namespace NanoFS25Updater.Infrastructure;

public enum Platform { Steam, Giants, Epic, Xbox, MicrosoftStore }
public sealed record GameInstallation(string Directory, string? Executable, Platform Platform, string? LaunchUri, string? Version = null)
{
    public string Method => LaunchUri ?? Executable ?? Platform.ToString();
    public string PlatformName => Platform switch
    {
        Platform.MicrosoftStore => "Microsoft Store",
        Platform.Giants => "GIANTS",
        _ => Platform.ToString()
    };
    public bool PlatformLaunchPreferred => Platform is Platform.Xbox or Platform.MicrosoftStore && LaunchUri is null;
}
public sealed record GameProfile(string Directory, string SettingsFile, string? ModsDirectory, bool Override, bool Writable, long? FreeBytes, string? Error);

public sealed partial class GameDiscovery
{
    public const string GameName = "FarmingSimulator2025";
    public const string SteamId = "2300320";

    public IReadOnlyList<GameInstallation> Installations(string? selected = null)
    {
        var result = new List<GameInstallation>();
        if (selected is not null && FromDirectory(selected) is { } game) result.Add(game);
        if (OperatingSystem.IsWindows()) DiscoverWindows(result);
        return result.DistinctBy(x => x.Directory, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    [SupportedOSPlatform("windows")]
    private static void DiscoverWindows(List<GameInstallation> result)
    {
        var steamRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam")
        };
        if (RegistryValue(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath") is { } steam) steamRoots.Add(steam);
        foreach (var steamRoot in steamRoots)
        {
            var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { steamRoot };
            var config = TryText(Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf"));
            if (config is not null)
            {
                foreach (Match match in SteamPath().Matches(config))
                    libraries.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
            }
            foreach (var library in libraries)
            {
                var apps = Path.Combine(library, "steamapps");
                var manifest = TryText(Path.Combine(apps, $"appmanifest_{SteamId}.acf"));
                if (manifest is null) continue;
                string folder = InstallFolder().Match(manifest).Groups[1].Value;
                if (!FileSafety.IsSimpleName(folder)) continue;
                if (FromDirectory(Path.Combine(apps, "common", folder), Platform.Steam, $"steam://rungameid/{SteamId}") is { } game)
                    result.Add(game);
            }
        }

        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        foreach (var branch in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
        {
            try
            {
                using var keys = hive.OpenSubKey(branch);
                if (keys is null) continue;
                foreach (var key in keys.GetSubKeyNames())
                {
                    using var item = keys.OpenSubKey(key);
                    if (item?.GetValue("DisplayName") is not string name || !name.Contains("Farming Simulator 25", StringComparison.OrdinalIgnoreCase)) continue;
                    if (item.GetValue("InstallLocation") is string path && FromDirectory(path) is { } game) result.Add(game);
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
        }

        var epic = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (Directory.Exists(epic))
        {
            try
            {
                foreach (var manifest in Directory.EnumerateFiles(epic, "*.item").Take(1000))
                {
                    var info = TryText(manifest);
                    if (info is null) continue;
                    try
                    {
                        using var json = JsonDocument.Parse(info);
                        var properties = json.RootElement;
                        if (Read(properties, "DisplayName")?.StartsWith("Farming Simulator 25", StringComparison.OrdinalIgnoreCase) != true
                            || Read(properties, "InstallLocation") is not { } path || Read(properties, "AppName") is not { } app) continue;
                        if (FromDirectory(path, Platform.Epic, $"com.epicgames.launcher://apps/{Uri.EscapeDataString(app)}?action=launch&silent=true") is { } game)
                            result.Add(game);
                    }
                    catch (JsonException) { continue; }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        foreach (var prefix in new[] { "", "GIANTS Software" })
            if (FromDirectory(Path.Combine(Environment.GetFolderPath(folder), prefix, "Farming Simulator 25")) is { } game) result.Add(game);

        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Fixed && d.IsReady))
        {
            var xbox = Path.Combine(drive.RootDirectory.FullName, "XboxGames", "Farming Simulator 25", "Content");
            if (FromDirectory(xbox, Platform.Xbox) is { } game) result.Add(game);
        }

        DiscoverStore(result);
    }

    [SupportedOSPlatform("windows")]
    private static void DiscoverStore(List<GameInstallation> result)
    {
        var roots = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ModifiableWindowsApps")
        };
        foreach (var root in roots)
        {
            try
            {
                if (!Directory.Exists(root)) continue;
                FileSafety.RejectLinks(root);
                foreach (var directory in Directory.EnumerateDirectories(root).Take(400))
                {
                    var name = Path.GetFileName(directory);
                    if (name.Contains("FarmingSimulator", StringComparison.OrdinalIgnoreCase)
                        || name.Contains("Farming Simulator 25", StringComparison.OrdinalIgnoreCase))
                    {
                        if (FromDirectory(directory, Platform.MicrosoftStore) is { } game) result.Add(game);
                        var content = Path.Combine(directory, "Content");
                        if (FromDirectory(content, Platform.MicrosoftStore) is { } nested) result.Add(nested);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException) { }
        }
    }

    public static Platform Classify(string directory, Platform platform)
    {
        if (platform is Platform.Steam or Platform.Epic) return platform;
        var normalized = directory.Replace('/', '\\');
        if (normalized.Contains(@"\XboxGames\", StringComparison.OrdinalIgnoreCase)) return Platform.Xbox;
        if (normalized.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains(@"\ModifiableWindowsApps\", StringComparison.OrdinalIgnoreCase))
            return Platform.MicrosoftStore;
        return platform;
    }

    public static GameInstallation? FromDirectory(string? directory, Platform platform = Platform.Giants, string? launch = null)
    {
        if (string.IsNullOrWhiteSpace(directory)) return null;
        try
        {
            var full = Path.GetFullPath(directory.Trim().Trim('"'));
            var exe = new[] { Path.Combine(full, GameName + ".exe"), Path.Combine(full, "x64", GameName + "Game.exe") }
                .FirstOrDefault(File.Exists);
            if (exe is null) return null;
            var version = GameVersion.Read(exe);
            if (platform == Platform.Giants && File.Exists(Path.Combine(full, "steam_api64.dll"))
                && Directory.GetParent(full)?.Parent?.Name.Equals("steamapps", StringComparison.OrdinalIgnoreCase) == true)
                return new(full, exe, Platform.Steam, $"steam://rungameid/{SteamId}", version);
            platform = Classify(full, platform);
            return new(full, exe, platform, launch, version);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException) { return null; }
    }

    public IReadOnlyList<GameProfile> Profiles(string? selected = null, string? documents = null)
    {
        var roots = new List<string>();
        if (!string.IsNullOrWhiteSpace(selected)) roots.Add(selected);
        roots.Add(Path.Combine(documents ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", GameName));
        foreach (var variable in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
            if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } oneDrive)
                roots.Add(Path.Combine(oneDrive, "Documents", "My Games", GameName));
        return roots.Distinct(StringComparer.OrdinalIgnoreCase).Select(root => InspectProfile(root)).ToArray();
    }

    public static GameProfile InspectProfile(string path, bool createDefault = false, bool validateWrite = false)
    {
        var full = Path.GetFullPath(path);
        var directory = Path.GetExtension(full).Equals(".xml", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(full)! : full;
        var config = directory == full ? Path.Combine(directory, "gameSettings.xml") : full;
        string? mods = null;
        bool enabled = false;
        try
        {
            if (!File.Exists(config)) return new(directory, config, null, false, false, null,
                "Launch FS25 once or select the profile folder or gameSettings.xml.");
            using var source = File.OpenRead(config);
            using var reader = FileSafety.Xml(source);
            var root = XDocument.Load(reader).Root;
            if (root is null || root.Name.LocalName != "gameSettings") throw new UpdaterException("The selected XML is not an FS25 game settings file.");
            var @override = root.Elements().FirstOrDefault(e => e.Name.LocalName == "modsDirectoryOverride");
            enabled = bool.TryParse(@override?.Attribute("active")?.Value, out bool active) && active;
            if (enabled)
            {
                var custom = @override?.Attribute("directory")?.Value;
                if (string.IsNullOrWhiteSpace(custom)) throw new UpdaterException("The enabled mods directory override is empty.");
                mods = Path.GetFullPath(custom, directory);
                if (!Directory.Exists(mods)) throw new UpdaterException("The configured override directory is unavailable.");
            }
            else
            {
                mods = Path.Combine(directory, "mods");
                if (createDefault)
                {
                    FileSafety.RejectLinks(mods);
                    Directory.CreateDirectory(mods);
                }
            }
            return InspectMods(directory, config, mods, enabled, validateWrite);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Xml.XmlException or UpdaterException)
        {
            return new(directory, config, mods, enabled, false, null, ex is UpdaterException ? ex.Message : "The selected game settings or mods folder could not be read.");
        }
    }

    public static GameProfile InspectMods(string directory, string config, string mods, bool enabled, bool validateWrite)
    {
        try
        {
            var full = Path.GetFullPath(mods);
            FileSafety.RejectLinks(full);
            if (!Directory.Exists(full)) return new(directory, config, full, enabled, false, null, "The mods folder does not exist.");
            using (var entries = Directory.EnumerateFileSystemEntries(full).GetEnumerator()) entries.MoveNext();
            if (validateWrite)
            {
                using var probe = new FileStream(Path.Combine(full, ".nano-" + Guid.NewGuid().ToString("N") + ".tmp"),
                    FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            return new(directory, config, full, enabled, validateWrite, FileSafety.FreeSpace(full), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or UpdaterException)
        {
            return new(directory, config, mods, enabled, false, null, ex is UpdaterException ? ex.Message : "The mods folder could not be accessed with the requested permissions.");
        }
    }

    public static bool IsRunning()
    {
        foreach (var name in new[] { "FarmingSimulator2025", "FarmingSimulator2025Game" })
        {
            var processes = Process.GetProcessesByName(name);
            foreach (var process in processes) process.Dispose();
            if (processes.Length > 0) return true;
        }
        return false;
    }

    public static void Launch(GameInstallation installation, GameProfile? profile = null)
    {
        if (IsRunning()) throw new UpdaterException("Farming Simulator 25 is already running.");
        if (installation.LaunchUri is { } uri)
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
            return;
        }

        if (installation.Executable is not { } file || !File.Exists(file) ||
            !Path.GetFileName(file).Equals(GameName + ".exe", StringComparison.OrdinalIgnoreCase) &&
            !Path.GetFileName(file).Equals(GameName + "Game.exe", StringComparison.OrdinalIgnoreCase))
            throw new UpdaterException("Select a valid Farming Simulator 25 installation.");
        FileSafety.RejectLinks(file);
        Process.Start(new ProcessStartInfo(file) { WorkingDirectory = installation.Directory, UseShellExecute = false });
    }

    private static string? Read(JsonElement element, string key) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? TryText(string path)
    {
        try { return File.Exists(path) && new FileInfo(path).Length < 2 * 1024 * 1024 ? File.ReadAllText(path) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
    [SupportedOSPlatform("windows")]
    private static string? RegistryValue(RegistryKey hive, string path, string value)
    {
        try { using var key = hive.OpenSubKey(path); return key?.GetValue(value) as string; }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { return null; }
    }
    [GeneratedRegex("""(?im)^\s*"path"\s+"([^"]+)"\s*$""", RegexOptions.CultureInvariant, 500)]
    private static partial Regex SteamPath();
    [GeneratedRegex("""(?im)^\s*"installdir"\s+"([^"]+)"\s*$""", RegexOptions.CultureInvariant, 500)]
    private static partial Regex InstallFolder();
}
