using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using NanoFS25Updater.Core;
using NanoFS25Updater.ServerProviders;

namespace NanoFS25Updater.Infrastructure;

public sealed record AppSettings
{
    /// <summary>Settings document version. 0 = pre-1.3.0 single-server documents.</summary>
    public int SchemaVersion { get; init; }
    public ServerProfile Server { get; init; } = new();
    /// <summary>Active server profile id. Mirrored into <see cref="Server"/> for 1.2.x compatibility.</summary>
    public string ActiveProfileId { get; init; } = "impulse101";
    /// <summary>
    /// Preferred startup/default profile. Never overwritten by upgrades when already set.
    /// Falls back to <see cref="ActiveProfileId"/> when empty.
    /// </summary>
    public string DefaultProfileId { get; init; } = "";
    /// <summary>All configured server profiles. Null/empty documents migrate from <see cref="Server"/>.</summary>
    public IReadOnlyList<ServerProfile>? Profiles { get; init; }
    public string? GameDirectory { get; init; }
    public string? GameProfile { get; init; }
    public string Theme { get; init; } = "Dark";
    public bool SetupComplete { get; init; }
    public bool Tray { get; init; }
    public bool MinimizeToTray { get; init; }
    public bool AutoCheck { get; init; } = true;
    public bool AutoSync { get; init; }
    public bool Notifications { get; init; } = true;
    public bool HolidayLights { get; init; }
    /// <summary>Optional backup retention in days. 0 keeps recoverable backups indefinitely (default).</summary>
    public int BackupRetentionDays { get; init; }
    /// <summary>Opt-in schedule for automatic sync beyond the interval poll.</summary>
    public SyncScheduleOptions SyncSchedule { get; init; } = new();
    public DownloadOptions Download { get; init; } = new();
    public ReleaseSettings Release { get; init; } = new(ReleaseTrust.DefaultManifest);
    /// <summary>Automation rules stored with settings. Runtime also mirrors them under app-data/automation.</summary>
    public IReadOnlyList<AutomationRule>? AutomationRules { get; init; }
    public AutomationPermissions AutomationPermissions { get; init; } = new();
    public NotificationPreferences NotificationPreferences { get; init; } = new();
    public string ConfigurationPreset { get; init; } = ConfigurationPresets.Custom;
    public string LaunchMode { get; init; } = LaunchModes.LaunchGame;
    public bool IntegrityMonitorEnabled { get; init; }
    public int CacheRetentionDays { get; init; }
    public bool AdaptivePolling { get; init; } = true;
    /// <summary>Active community profile id. Community records themselves live under app-data/community.</summary>
    public string ActiveCommunityId { get; init; } = "impulse101";
    public DiscordIntegrationSettings Discord { get; init; } = new();
    /// <summary>Dashboard cards the user has hidden. Empty keeps the conservative default layout.</summary>
    public IReadOnlyList<string>? HiddenDashboardCards { get; init; }
}

public sealed class AppState
{
    public const string CodeVariable = "NANOFS25_FEED_CODE";
    public string DirectoryPath { get; }
    public string SettingsPath => Path.Combine(DirectoryPath, "settings.json");
    public AppState(string? directory = null)
    {
        DirectoryPath = Path.GetFullPath(directory ?? Environment.GetEnvironmentVariable("NANOFS25_DATA")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Seven Labs", "NanoFS25Updater"));
    }

    public async Task<AppSettings> LoadAsync(CancellationToken token = default)
    {
        try
        {
            bool existed = File.Exists(SettingsPath);
            var raw = await JsonFile.ReadAsync<AppSettings>(SettingsPath, token) ?? new();
            if (existed && raw.SchemaVersion < CurrentSchemaVersion)
                BackupSettingsForMigration(raw.SchemaVersion);
            var normalized = Normalize(raw);
            if (existed && raw.SchemaVersion < CurrentSchemaVersion)
                await SaveAsync(normalized, token);
            return normalized;
        }
        catch (System.Text.Json.JsonException)
        {
            try
            {
                FileSafety.RejectLinks(SettingsPath);
                if (File.Exists(SettingsPath)) File.Copy(SettingsPath, SettingsPath + ".invalid", overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException) { }
            return new();
        }
    }

    /// <summary>1 = multi-profile; 2 = favorites/groups; 3 = automation, health, and notification preferences; 4 = community and optional Discord; 5 = dashboard card visibility.</summary>
    public const int CurrentSchemaVersion = 5;

    private void BackupSettingsForMigration(int fromVersion)
    {
        try
        {
            FileSafety.RejectLinks(SettingsPath);
            var backup = SettingsPath + $".schema{Math.Max(0, fromVersion)}.bak";
            if (!File.Exists(backup)) File.Copy(SettingsPath, backup, overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException) { }
    }

    public static AppSettings Normalize(AppSettings settings)
    {
        var defaults = new ServerProfile();
        var server = NormalizeProfile(settings.Server ?? defaults, defaults);
        var profiles = (settings.Profiles ?? [])
            .Select(p => NormalizeProfile(p ?? defaults, defaults))
            .Where(p => !string.IsNullOrWhiteSpace(p.Id))
            .GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
        if (profiles.Count == 0) profiles.Add(server);
        else if (!profiles.Any(p => p.Id.Equals(server.Id, StringComparison.OrdinalIgnoreCase)))
            profiles.Insert(0, server);

        profiles = OrderProfiles(profiles);

        var activeId = string.IsNullOrWhiteSpace(settings.ActiveProfileId) ? server.Id : settings.ActiveProfileId.Trim();
        var active = profiles.FirstOrDefault(p => p.Id.Equals(activeId, StringComparison.OrdinalIgnoreCase)) ?? profiles[0];
        var defaultId = string.IsNullOrWhiteSpace(settings.DefaultProfileId)
            ? active.Id
            : settings.DefaultProfileId.Trim();
        if (!profiles.Any(p => p.Id.Equals(defaultId, StringComparison.OrdinalIgnoreCase)))
            defaultId = active.Id;

        var download = settings.Download ?? new DownloadOptions();
        var release = settings.Release ?? new ReleaseSettings();
        return settings with
        {
            SchemaVersion = Math.Max(settings.SchemaVersion, CurrentSchemaVersion),
            ActiveProfileId = active.Id,
            DefaultProfileId = defaultId,
            Profiles = profiles,
            Server = active,
            Theme = settings.Theme is "System" or "Light" or "Dark" ? settings.Theme : "Dark",
            BackupRetentionDays = Clamp(settings.BackupRetentionDays, 0, 3650, 0),
            SyncSchedule = SyncScheduleOptions.Normalize(settings.SyncSchedule),
            Download = download with
            {
                Concurrency = Clamp(download.Concurrency, 1, 6, 2),
                LimitKiBPerSecond = Clamp(download.LimitKiBPerSecond, 0, 1024 * 1024, 0),
                MinConcurrency = Clamp(download.MinConcurrency, 1, 6, 1),
                MaxConcurrency = Clamp(download.MaxConcurrency, 1, 6, 6),
                RetryAttempts = Clamp(download.RetryAttempts, 1, 4, 3)
            },
            Release = release with
            {
                Manifest = release.Manifest ?? ReleaseTrust.DefaultManifest,
                Channel = release.Channel is "stable" or "beta" ? release.Channel : "stable"
            },
            AutomationRules = (settings.AutomationRules ?? []).Select(AutomationRule.Normalize).ToList(),
            AutomationPermissions = settings.AutomationPermissions ?? new(),
            NotificationPreferences = NotificationPreferences.Normalize(settings.NotificationPreferences),
            ConfigurationPreset = ConfigurationPresets.Normalize(settings.ConfigurationPreset),
            LaunchMode = LaunchModes.Normalize(settings.LaunchMode),
            CacheRetentionDays = Clamp(settings.CacheRetentionDays, 0, 3650, 0),
            ActiveCommunityId = string.IsNullOrWhiteSpace(settings.ActiveCommunityId) ? "impulse101" : CommunityProfiles.SanitizeId(settings.ActiveCommunityId),
            Discord = DiscordIntegrationSettings.Normalize(settings.Discord),
            HiddenDashboardCards = DashboardCards.NormalizeHidden(settings.HiddenDashboardCards)
        };
    }

    private static List<ServerProfile> OrderProfiles(List<ServerProfile> profiles)
    {
        var ordered = profiles
            .OrderBy(p => p.SortOrder)
            .ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
            .Select((p, index) => p with { SortOrder = index })
            .ToList();
        return ordered;
    }

    private static ServerProfile NormalizeProfile(ServerProfile server, ServerProfile defaults)
    {
        if (server.BaseUrl is null) server = server with { BaseUrl = defaults.BaseUrl };
        var icon = string.IsNullOrWhiteSpace(server.IconKey) ? "server" : server.IconKey.Trim().ToLowerInvariant();
        if (icon is not ("server" or "farm" or "star" or "map" or "wrench")) icon = "server";
        return server with
        {
            Id = string.IsNullOrWhiteSpace(server.Id) ? defaults.Id : server.Id.Trim(),
            DisplayName = string.IsNullOrWhiteSpace(server.DisplayName) ? defaults.DisplayName : server.DisplayName.Trim(),
            Provider = string.IsNullOrWhiteSpace(server.Provider) ? defaults.Provider : server.Provider.Trim(),
            StatsSeconds = Clamp(server.StatsSeconds, 30, 3600, 60),
            ManifestSeconds = Clamp(server.ManifestSeconds, 60, 86400, 900),
            MapSeconds = Clamp(server.MapSeconds, 60, 86400, 300),
            Group = (server.Group ?? "").Trim(),
            IconKey = icon,
            SortOrder = server.SortOrder < 0 ? 0 : server.SortOrder
        };
    }

    private static int Clamp(int value, int min, int max, int fallback) => value >= min && value <= max ? value : fallback;
    public Task SaveAsync(AppSettings settings, CancellationToken token = default) => JsonFile.WriteAsync(SettingsPath, settings, token);

    private string CodePath(ServerProfile profile)
    {
        var identity = $"{profile.Id}\n{profile.BaseUrl.GetLeftPart(UriPartial.Authority)}";
        return Path.Combine(DirectoryPath, "credentials", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity))) + ".dat");
    }

    public bool HasFeedAccess(ServerProfile profile) => profile.CommunityFeed is not null || ReadCode(profile) is not null;

    public string? ReadCode(ServerProfile profile)
    {
        if (profile.CommunityFeed is not null) return null;
        // Prefer a profile-scoped env var. The legacy global variable applies only to Impulse101
        // so multi-profile setups cannot accidentally send it to a third-party origin.
        var scopedName = CodeVariable + "_" + profile.Id;
        if (Environment.GetEnvironmentVariable(scopedName) is { Length: > 0 } scoped) return scoped.Trim();
        if (profile.Id.Equals("impulse101", StringComparison.OrdinalIgnoreCase)
            && Environment.GetEnvironmentVariable(CodeVariable) is { Length: > 0 } provisioned)
            return provisioned.Trim();
        if (!OperatingSystem.IsWindows()) return null;
        var file = CodePath(profile);
        FileSafety.RejectLinks(file);
        if (!File.Exists(file)) return null;
        try
        {
            if (new FileInfo(file).Length > 16 * 1024) return null;
            var data = ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser);
            try { return Encoding.UTF8.GetString(data); }
            finally { CryptographicOperations.ZeroMemory(data); }
        }
        catch (CryptographicException) { return null; }
    }

    public void SaveCode(ServerProfile profile, string code)
    {
        if (!OperatingSystem.IsWindows()) throw new UpdaterException("Use the feed-code environment variable on this platform.");
        code = code.Trim();
        if (code.Length > 256 || code.Any(char.IsControl)) throw new UpdaterException("The feed code format is invalid.");
        var path = CodePath(profile);
        FileSafety.RejectLinks(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (code.Length == 0)
        {
            File.Delete(path);
            return;
        }
        var bytes = Encoding.UTF8.GetBytes(code);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                file.Write(ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser));
            File.Move(temporary, path, overwrite: true);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); File.Delete(temporary); }
    }
}

public sealed partial class ActivityLog(AppState state)
{
    private readonly object gate = new();
    public record Event(DateTimeOffset Time, string Category, string Message);
    private string Logs => Path.Combine(state.DirectoryPath, "logs");
    public string? WriteFailure { get; private set; }

    private readonly List<Event> _pending = [];
    private CancellationTokenSource? _flush;
    private const int BatchSize = 8;

    public void Write(string category, string message)
    {
        var entry = new Event(DateTimeOffset.UtcNow, category, Clean(message));
        lock (gate)
        {
            _pending.Add(entry);
            if (_pending.Count >= BatchSize)
            {
                FlushPendingUnlocked();
                return;
            }
            _flush?.Cancel();
            var cts = new CancellationTokenSource();
            _flush = cts;
            _ = FlushSoonAsync(cts.Token);
        }
    }

    private async Task FlushSoonAsync(CancellationToken token)
    {
        try { await Task.Delay(250, token); }
        catch (OperationCanceledException) { return; }
        lock (gate)
        {
            if (_flush?.Token == token) FlushPendingUnlocked();
        }
    }

    private void FlushPendingUnlocked()
    {
        if (_pending.Count == 0) return;
        try
        {
            FileSafety.RejectLinks(Logs);
            Directory.CreateDirectory(Logs);
            foreach (var old in Directory.EnumerateFiles(Logs, "activity-*.jsonl")
                .OrderByDescending(File.GetLastWriteTimeUtc).Skip(12)) File.Delete(old);
            string stem = "activity-" + DateTimeOffset.UtcNow.ToString("yyyyMMdd");
            string file = Path.Combine(Logs, stem + ".jsonl");
            for (int i = 1; File.Exists(file) && new FileInfo(file).Length >= 2 * 1024 * 1024; i++)
                file = Path.Combine(Logs, stem + "-" + i + ".jsonl");
            FileSafety.RejectLinks(file);
            var lines = string.Concat(_pending.Select(e => JsonSerializer.Serialize(e) + Environment.NewLine));
            File.AppendAllText(file, lines);
            _pending.Clear();
            WriteFailure = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException)
        {
            WriteFailure = "Activity could not be saved (" + ex.GetType().Name + ").";
        }
    }

    public IReadOnlyList<Event> Read()
    {
        lock (gate)
        {
            FlushPendingUnlocked();
            FileSafety.RejectLinks(Logs);
            if (!Directory.Exists(Logs)) return [];
            var items = new List<Event>();
            foreach (var path in Directory.EnumerateFiles(Logs, "*.jsonl").OrderByDescending(File.GetLastWriteTimeUtc).Take(5))
            {
                FileSafety.RejectLinks(path);
                foreach (var line in File.ReadLines(path).TakeLast(350).Reverse())
                {
                    try { if (JsonSerializer.Deserialize<Event>(line) is { } entry) items.Add(entry with { Message = Clean(entry.Message) }); }
                    catch (JsonException) { }
                }
            }
            return items.OrderByDescending(item => item.Time).Take(350).ToArray();
        }
    }
    public void Export(string path, GameProfile? profile, bool configured, string connectivity)
    {
        FileSafety.RejectLinks(path);
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var zip = new ZipArchive(file, ZipArchiveMode.Create);
        using (var info = new StreamWriter(zip.CreateEntry("support.json").Open()))
            info.Write(JsonSerializer.Serialize(new
            {
                Version = ApplicationUpdates.CurrentVersion, OS = Environment.OSVersion.VersionString, Configured = configured,
                Connectivity = Clean(connectivity), DirectoryAccessible = profile is { Error: null }, profile?.Writable, profile?.FreeBytes,
                profile?.Override, LogStatus = WriteFailure
            }));
        using var log = new StreamWriter(zip.CreateEntry("activity.jsonl").Open());
        foreach (var item in Read()) log.WriteLine(JsonSerializer.Serialize(item));
    }

    private static string Clean(string? message) =>
        Secret().Replace((message ?? "").ReplaceLineEndings(" "), "[redacted]");
    [GeneratedRegex(@"(?i)\b(?:https?://\S+|(?:code|token|password)\s*=\s*[^&\s]+|[a-z]:[\\/][^\r\n]+)", RegexOptions.CultureInvariant, 250)]
    private static partial Regex Secret();
}

public sealed class UpdaterServices(AppState state, ServerHttp http, TransferClient transfer, ModInventory inventory, ActivityLog log)
{
    public IServerProvider Server(AppSettings settings) => (settings.Server.Provider ?? "giants").ToLowerInvariant() switch
    {
        "giants" => new GiantsProvider(settings.Server, http, state.ReadCode(settings.Server)),
        _ => throw new UpdaterException("The configured server provider is unavailable.")
    };

    public IServerProvider Probe(ServerProfile profile, string? feedCode) => (profile.Provider ?? "giants").ToLowerInvariant() switch
    {
        "giants" => new GiantsProvider(profile, http, feedCode),
        _ => throw new UpdaterException("The configured server provider is unavailable.")
    };

    public Synchronizer Sync(AppSettings settings, string modsDirectory, GameInstallation? game = null, GameProfile? profile = null) =>
        new(Server(settings), transfer, inventory, SyncPaths.Create(modsDirectory, state.DirectoryPath, settings.Server),
            GameDiscovery.IsRunning, log.Write, () => DlcDiscovery.Read(game, profile),
            SharedModCache.UnderAppData(state.DirectoryPath));

    public static ServiceProvider Build(string? directory = null) => new ServiceCollection()
        .AddSingleton(new AppState(directory)).AddSingleton(_ => ServerHttp.Create()).AddSingleton<ServerHttp>()
        .AddSingleton<TransferClient>().AddSingleton<GameDiscovery>().AddSingleton<ModInventory>()
        .AddSingleton<ActivityLog>().AddSingleton<UpdaterServices>().AddSingleton<ApplicationUpdates>()
        .AddSingleton(sp => new CommunityHttp(sp.GetRequiredService<ServerHttp>()))
        .AddSingleton<DiscordWebhookClient>().AddSingleton<DiscordPresenceClient>()
        .AddSingleton(sp => new DiscordCredentialStore(sp.GetRequiredService<AppState>()))
        .BuildServiceProvider();
}
