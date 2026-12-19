using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

string usage = $"""
    Nano's FS25 Updater {ApplicationUpdates.CurrentVersion}
    nanofs25updater detect|status|check|sync|verify|launch|diagnostics|server|live-check|profiles|readiness|health|jobs|cache-stats|activity|communities|announcements|events|inspect|logs|compare|recovery|compatibility
      --profile FILE.json          Load a non-secret server profile
      --game-profile DIRECTORY    Select an FS25 user-data directory or gameSettings.xml
      --mods-directory DIRECTORY  Use this explicit local mods folder
      --dry-run                   Report sync actions without making changes to mods
      --json                      Write structured output
      --verbose                   Show transfer updates
      --non-interactive           Suppress interactive prompts
      --no-backup                 Restrict sync to missing files
      --allow-unverified          Explicitly authorize game launch without verified readiness
      --authorize-sync            Required with automation or scheduled sync from the CLI
      --output FILE               Diagnostic archive or sanitized activity report destination
      --sample NAME.zip           Live check of one public ZIP up to 1 MiB
      --safe-mode                 Accepted for compatibility; CLI work already skips Discord and holiday lights
      --archive FILE.zip          Local archive for inspect
      --log FILE                  FS25 log file for logs
      --left NAME                 Left profile name or id for compare
      --right NAME                Right profile name or id for compare
    Exit codes: 0 success/ready, 1 error, 2 not ready or offline, 64 usage, 130 cancelled.
    """;
if (args.Length == 0 || args[0] is "--help" or "-h" or "help")
{
    Console.WriteLine(usage);
    return 0;
}

using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; shutdown.Cancel(); };
var token = shutdown.Token;
var asJson = args.Contains("--json", StringComparer.Ordinal);
void Print(object value, string? formatted = null) =>
    Console.WriteLine(asJson || formatted is null ? JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }) : formatted);

try
{
    var flags = ParseOptions(args.Skip(1));
    using var services = UpdaterServices.Build();
    var state = services.GetRequiredService<AppState>();
    var discovery = services.GetRequiredService<GameDiscovery>();
    var updater = services.GetRequiredService<UpdaterServices>();
    var log = services.GetRequiredService<ActivityLog>();
    var settings = await state.LoadAsync(token);
    if (flags.TryGetValue("--profile", out var path))
    {
        settings = settings with
        {
            Server = await JsonFile.ReadAsync<ServerProfile>(Path.GetFullPath(path!), token)
                ?? throw new UpdaterException("The server profile file does not exist.")
        };
    }

    var installations = discovery.Installations(settings.GameDirectory);
    var selectedProfile = flags.GetValueOrDefault("--game-profile") ?? settings.GameProfile;
    var profiles = discovery.Profiles(selectedProfile);
    var profile = selectedProfile is not null ? GameDiscovery.InspectProfile(selectedProfile)
        : profiles.Count(p => p.Error is null) == 1 ? profiles.Single(p => p.Error is null) : profiles[0] with
        {
            Error = profiles.Count(p => File.Exists(p.SettingsFile)) > 1 ? "Multiple FS25 profiles were detected. Use --game-profile." : profiles[0].Error
        };
    var modsOverride = flags.GetValueOrDefault("--mods-directory") ?? settings.Server.ModsDirectory;
    bool canWrite = args[0] == "sync" && !flags.ContainsKey("--dry-run");
    if (modsOverride is not null)
        profile = GameDiscovery.InspectMods(profile.Directory, profile.SettingsFile, modsOverride, profile.Override, canWrite);
    else if (canWrite && !GameDiscovery.IsRunning() &&
        (selectedProfile is not null || profiles.Count(p => File.Exists(p.SettingsFile)) == 1))
        profile = GameDiscovery.InspectProfile(profile.SettingsFile, createDefault: true, validateWrite: true);

    switch (args[0])
    {
        case "profiles":
        {
            var rows = (settings.Profiles ?? [settings.Server]).Select(p => new { p.Id, p.DisplayName, p.Favorite, p.Group, Active = p.Id == settings.ActiveProfileId });
            Print(rows, string.Join(Environment.NewLine, rows.Select(p => $"{p.Id}\t{p.DisplayName}\t{(p.Active ? "active" : "")}")));
            return 0;
        }
        case "readiness":
        {
            RequireProfile(profile);
            var sync = updater.Sync(settings, profile.ModsDirectory!, installations.FirstOrDefault(), profile);
            SyncPlan plan;
            try { plan = await sync.CheckAsync(token); }
            catch (IOException)
            {
                Print(new { ready = false, offline = true }, "Offline · readiness incomplete");
                return 2;
            }
            Print(new { ready = plan.Ready, plan.Required, plan.Compatible, plan.PendingBytes, gameRunning = GameDiscovery.IsRunning() },
                plan.Ready ? "Ready to play." : "Readiness is incomplete.");
            return plan.Ready ? 0 : 2;
        }
        case "health":
        {
            var report = HealthCenter.Evaluate(new HealthSnapshot(
                true, settings.SchemaVersion >= AppState.CurrentSchemaVersion, installations.Count > 0,
                profile is { Error: null, ModsDirectory: not null }, profile.Writable, true,
                false, false, true, true,
                profile.ModsDirectory is { } mods && File.Exists(SyncPaths.Create(mods, state.DirectoryPath, settings.Server).Transaction),
                profile.FreeBytes, false, 0, true, null, profile.Error));
            Print(new { report.Overall, report.IssueCount, Findings = report.Findings },
                $"{report.Overall} · {report.IssueCount} item(s) need review.");
            return report.Overall is HealthStatuses.Critical or HealthStatuses.RequiresAttention ? 2 : 0;
        }
        case "jobs":
        {
            var jobs = await new ScheduledJobStore(state.DirectoryPath).LoadAsync(token);
            var rules = await new AutomationRuleStore(state.DirectoryPath).LoadAsync(token);
            Print(new { jobs, rules }, $"{jobs.Count} scheduled job(s), {rules.Count} automation rule(s).");
            return 0;
        }
        case "cache-stats":
        {
            var cache = SharedModCache.UnderAppData(state.DirectoryPath);
            var stats = cache.Stats();
            var hits = await new CacheHitStore(state.DirectoryPath).ReadAsync(token);
            Print(new { stats.ObjectCount, stats.TotalBytes, hits.Hits, hits.Misses, hits.BandwidthSavedBytes, hits.HitRateLabel },
                $"{stats.ObjectCount} object(s) · {ByteFormatter.Format(stats.TotalBytes)} · {hits.HitRateLabel}");
            return 0;
        }
        case "communities":
        {
            var document = await new CommunityStore(state.DirectoryPath).LoadAsync(token);
            Print(document, string.Join(Environment.NewLine, document.Communities.Select(c => $"{c.Id}\t{c.Name}\t{c.ListingKind}")));
            return 0;
        }
        case "announcements":
        {
            var document = await new CommunityStore(state.DirectoryPath).LoadAsync(token);
            var cache = await new AnnouncementStore(state.DirectoryPath).ReadAsync(document.ActiveCommunityId, token);
            var items = AnnouncementFeed.Visible(cache?.Items ?? [], DateTimeOffset.UtcNow, document.ActiveCommunityId);
            Print(new { cache?.FetchedAt, items }, items.Count == 0 ? "No cached announcements." : $"{items.Count} announcement(s).");
            return 0;
        }
        case "inspect":
        {
            var archive = flags.GetValueOrDefault("--archive") ?? throw new ArgumentException("inspect requires --archive FILE.zip.");
            var inspection = await ModInspector.InspectAsync(Path.GetFullPath(archive), token);
            Print(inspection, $"{inspection.FileName} · {inspection.Descriptor.Title ?? "untitled"} · {inspection.Descriptor.Version ?? "unknown"}");
            return inspection.Descriptor.Valid ? 0 : 2;
        }
        case "logs":
        {
            var logPath = flags.GetValueOrDefault("--log");
            if (string.IsNullOrWhiteSpace(logPath))
            {
                RequireProfile(profile);
                logPath = GameLogAnalyzer.LocateNewest(profile.Directory)?.FullName
                    ?? throw new UpdaterException("No FS25 log was found. Pass --log FILE.");
            }
            var report = await GameLogAnalyzer.AnalyzeFileAsync(Path.GetFullPath(logPath), token);
            if (flags.GetValueOrDefault("--output") is { } output)
                await File.WriteAllTextAsync(Path.GetFullPath(output), GameLogAnalyzer.ExportRedacted(report), token);
            Print(new { report.Path, report.LineCount, report.Summary, Findings = report.Entries.Count, report.Groups },
                report.Summary);
            return report.Entries.Any(e => e.Severity == "Error") ? 2 : 0;
        }
        case "compare":
        {
            var serverProfiles = settings.Profiles ?? [settings.Server];
            ServerProfile Find(string? key) =>
                serverProfiles.FirstOrDefault(p => p.Id.Equals(key, StringComparison.OrdinalIgnoreCase)
                    || (p.DisplayName ?? "").Equals(key, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException("compare needs --left and --right profile names or ids.");
            var left = Find(flags.GetValueOrDefault("--left"));
            var right = Find(flags.GetValueOrDefault("--right"));
            var comparison = ServerComparison.Compare(
                await ManifestStore.ReadAsync(state.DirectoryPath, left, token),
                await ManifestStore.ReadAsync(state.DirectoryPath, right, token),
                left.DisplayName ?? left.Id, right.DisplayName ?? right.Id);
            Print(comparison, comparison.Summary);
            return 0;
        }
        case "recovery":
        {
            bool pending = false;
            IReadOnlyList<BackupRecord> backups = [];
            if (profile is { Error: null, ModsDirectory: not null })
            {
                var sync = updater.Sync(settings, profile.ModsDirectory, installations.FirstOrDefault(), profile);
                pending = File.Exists(sync.Paths.Transaction);
                backups = await sync.BackupsAsync(token);
            }
            var recovery = RecoveryCenter.Build(pending, backups,
                Directory.EnumerateFiles(state.DirectoryPath, "settings.json.schema*.bak").Any(), 0);
            Print(recovery, recovery.Summary);
            return pending ? 2 : 0;
        }
        case "compatibility":
        {
            RequireProfile(profile);
            var local = await new ModInventory().ScanAsync(profile.ModsDirectory!, Path.Combine(state.DirectoryPath, "cli-inventory.json"), token);
            var descriptors = new List<ModDescriptorInfo>();
            foreach (var mod in local)
                descriptors.Add(await ModDescriptor.ReadAsync(Path.Combine(profile.ModsDirectory!, mod.FileName), mod.FileName, token));
            var comparisons = local.Select(m => new ModComparison(null, m, m.Fault ?? ModStatus.Personal)).ToArray();
            var report = CompatibilityAnalyzer.Analyze(comparisons, descriptors, installations.FirstOrDefault()?.Version, null);
            Print(report, report.Summary);
            return report.VerifiedCount > 0 ? 2 : 0;
        }
        case "events":
        {
            var document = await new CommunityStore(state.DirectoryPath).LoadAsync(token);
            var items = CommunityEvents.Upcoming(await new CommunityEventStore(state.DirectoryPath).LoadAsync(token), DateTimeOffset.UtcNow, document.ActiveCommunityId);
            Print(items.Select(e => new { e.Id, e.Name, When = CommunityEvents.Display(e), e.Category }),
                items.Count == 0 ? "No upcoming events." : string.Join(Environment.NewLine, items.Select(e => $"{CommunityEvents.Display(e)}\t{e.Name}")));
            return 0;
        }
        case "activity":
        {
            var output = flags.GetValueOrDefault("--output") ?? $"NanoFS25Updater-activity-{DateTime.Now:yyyyMMdd-HHmmss}.txt";
            var text = ActivityExport.BuildReport(log.Read().Select(e => (e.Time, e.Category, e.Message)));
            await File.WriteAllTextAsync(Path.GetFullPath(output), text, token);
            Print(new { path = Path.GetFullPath(output) }, Path.GetFullPath(output));
            return 0;
        }
        case "detect":
            Print(new { installations, profiles, selected = profile, gameRunning = GameDiscovery.IsRunning() },
                $"Game  {installations.FirstOrDefault()?.Directory ?? "Not detected"}\nPlatform  {installations.FirstOrDefault()?.PlatformName ?? "Not detected"}\nInstalled version  {installations.FirstOrDefault()?.Version ?? "Unavailable"}\nSettings  {profile.SettingsFile}\nMods  {profile.ModsDirectory ?? "Unavailable"}\n{profile.Error}");
            return 0;
        case "status":
        case "server":
        case "live-check":
        {
            var server = updater.Server(settings);
            ServerSnapshot snapshot;
            try { snapshot = await server.GetSnapshotAsync(token); }
            catch (IOException) when (args[0] == "status")
            {
                if (await ManifestStore.ReadAsync(state.DirectoryPath, settings.Server, token) is not { } cached) throw;
                Print(new { offline = true, cached.Name, cached.Game, cached.Version, cached.Map, cached.Players, cached.Slots,
                    cached.CheckedAt, cached.ManifestAvailable, ModCount = cached.Mods.Count },
                    $"Offline · last successful check {cached.CheckedAt.LocalDateTime:g} · {cached.Name} · {cached.Mods.Count} entries");
                return 2;
            }
            if (args[0] == "status") await ManifestStore.WriteAsync(state.DirectoryPath, settings.Server, snapshot, token);
            var catalog = args[0] is "server" or "live-check" ? await server.GetDownloadsAsync(token) : null;
            var result = new { snapshot.Name, snapshot.Game, snapshot.Version, snapshot.Map, snapshot.Players, snapshot.Slots,
                snapshot.DayTime, snapshot.ManifestAvailable, ModCount = snapshot.Mods.Count, Download = catalog?.Capabilities };
            log.Write("server", "Server status feed responded.");
            if (args[0] == "live-check" && flags.GetValueOrDefault("--sample") is { } sample)
            {
                var verified = await VerifySampleAsync(sample, catalog!, snapshot, services, token);
                Print(new { Server = result, Sample = sample, Verified = verified },
                    $"{snapshot.Name} · {snapshot.Mods.Count} entries · {catalog!.Individuals.Count} public ZIPs · {sample} checksum matched: {verified}");
                return verified ? 0 : 2;
            }
            Print(result, $"{snapshot.Name} · {snapshot.Map ?? "Map unknown"} · {snapshot.Players?.ToString() ?? "?"}/{snapshot.Slots?.ToString() ?? "?"} players · {snapshot.Mods.Count} entries"
                + (catalog is null ? "" : $" · {catalog.Individuals.Count} public ZIP links"));
            return snapshot.ManifestAvailable ? 0 : 2;
        }
        case "diagnostics":
        {
            var output = flags.GetValueOrDefault("--output") ?? $"NanoFS25Updater-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip";
            if (profile.ModsDirectory is { } mods && profile.Error is null)
                profile = GameDiscovery.InspectMods(profile.Directory, profile.SettingsFile, mods, profile.Override, true);
            var connectivity = "No server response verified";
            var configured = state.HasFeedAccess(settings.Server);
            if (configured)
            {
                try { await updater.Server(settings).GetSnapshotAsync(token); connectivity = "Server status feed responded"; }
                catch (Exception ex) when (ex is IOException or UpdaterException or System.Xml.XmlException) { connectivity = "Server status check failed"; }
            }
            log.Export(Path.GetFullPath(output), profile, configured, connectivity);
            Print(new { path = Path.GetFullPath(output) }, Path.GetFullPath(output));
            return 0;
        }
        case "launch":
        {
            var game = installations.FirstOrDefault() ?? throw new UpdaterException("Farming Simulator 25 was not detected.");
            if (!flags.ContainsKey("--allow-unverified"))
            {
                RequireProfile(profile);
                var ready = await updater.Sync(settings, profile.ModsDirectory!, installations.FirstOrDefault(), profile).CheckAsync(token);
                if (!ready.Ready) throw new UpdaterException("Readiness is incomplete. Use --allow-unverified to explicitly confirm launch.");
            }
            if (profile is { Error: null, ModsDirectory: not null })
                updater.Sync(settings, profile.ModsDirectory, game, profile).WithModsLock(() => GameDiscovery.Launch(game, profile));
            else GameDiscovery.Launch(game, profile);
            Print(new { launched = true, game = game.Platform.ToString(), server = settings.Server.DisplayName },
                $"Open Multiplayer → Join Game and look for {settings.Server.DisplayName}.");
            return 0;
        }
        case "check":
        case "verify":
        case "sync":
        {
            RequireProfile(profile);
            var sync = updater.Sync(settings, profile.ModsDirectory!, installations.FirstOrDefault(), profile);
            SyncResult? result = null;
            SyncPlan plan;
            if (args[0] == "sync" && !flags.ContainsKey("--dry-run"))
            {
                var progress = flags.ContainsKey("--verbose")
                    ? new InlineProgress(item => Console.Error.WriteLine($"{item.Name} | {item.Stage} | {item.Bytes:N0} bytes"))
                    : null;
                result = await sync.SyncAsync(settings.Download, progress, token, allowReplacement: !flags.ContainsKey("--no-backup"));
                plan = result.Plan;
                log.Write("sync", $"Installed {result.Installed} archives. Readiness: {plan.Ready}.");
            }
            else
            {
                try
                {
                    plan = await sync.CheckAsync(token, force: args[0] == "verify");
                    await ManifestStore.WriteAsync(state.DirectoryPath, settings.Server, plan.Server, token);
                }
                catch (IOException)
                {
                    if (await ManifestStore.ReadAsync(state.DirectoryPath, settings.Server, token) is not { } cached) throw;
                    plan = await sync.CompareSnapshotAsync(cached, token, force: args[0] == "verify");
                    log.Write("offline", "Compared local archives against the cached server manifest.");
                    Print(new { offline = true, ready = false, CheckedAt = plan.Server.CheckedAt, plan.PendingBytes,
                        Mods = plan.Mods.Select(m => new { m.FileName, m.Name, m.LocalVersion, m.ServerVersion, m.Size, m.State, m.SourceMatched }) },
                        $"Offline · last successful check {plan.Server.CheckedAt.LocalDateTime:g} · {plan.Compatible}/{plan.Required} ZIPs matched the cached list\n"
                        + string.Join(Environment.NewLine, plan.Mods.Select(m => $"{m.State,-24} {m.FileName}")));
                    return 2;
                }
                log.Write("check", "Compared local archives against the server.");
            }
            string summary = $"{plan.Server.Name} · {plan.Compatible}/{plan.Required} ZIPs verified"
                + (result is null ? "" : $" · {result.Installed} installed")
                + (result?.ServerChanged == true ? "\nThe server changed. Check and synchronize again." : "");
            Print(new { ready = plan.Ready, CheckedAt = plan.Server.CheckedAt, plan.PendingBytes, Installed = result?.Installed,
                Changed = result?.ServerChanged, Mods = plan.Mods.Select(m => new { m.FileName, m.Name, m.LocalVersion, m.ServerVersion, m.Size, m.State, m.SourceMatched }) },
                summary + "\n" + string.Join(Environment.NewLine, plan.Mods.Select(m => $"{m.State,-24} {m.FileName}")));
            return result?.ServerChanged == true ? 2 : plan.Ready ? 0 : 2;
        }
        default:
            Console.Error.WriteLine(usage);
            return 64;
    }
}
catch (OperationCanceledException) { Console.Error.WriteLine("Operation cancelled."); return 130; }
catch (Exception error)
{
    var message = error is UpdaterException ? error.Message : $"The operation failed ({error.GetType().Name}). Check directory permissions, server access, and local configuration.";
    if (asJson) Console.WriteLine(JsonSerializer.Serialize(new { error = message }));
    else Console.Error.WriteLine(message);
    return error is ArgumentException ? 64 : 1;
}

static async Task<bool> VerifySampleAsync(string name, DownloadCatalog catalog, ServerSnapshot snapshot,
    IServiceProvider services, CancellationToken token)
{
    if (!FileSafety.IsModFile(name) || !catalog.Individuals.TryGetValue(name, out var download) ||
        snapshot.Mods.FirstOrDefault(mod => string.Equals(mod.FileName, name, StringComparison.OrdinalIgnoreCase)) is not { } required)
        throw new UpdaterException("Choose an active ZIP from the public server listing.");
    var bytes = await services.GetRequiredService<ServerHttp>().ReadAsync(download, 1024 * 1024, token);
    var root = Path.Combine(services.GetRequiredService<AppState>().DirectoryPath, "probes");
    FileSafety.RejectLinks(root);
    Directory.CreateDirectory(root);
    var file = Path.Combine(root, Guid.NewGuid().ToString("N") + ".tmp");
    try
    {
        await using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 32768, true))
            await output.WriteAsync(bytes, token);
        var local = await services.GetRequiredService<ModInventory>().InspectAsync(file, required.FileName!, token);
        return Comparison.Compare(required, local) == ModStatus.UpToDate;
    }
    finally { File.Delete(file); }
}

static void RequireProfile(GameProfile profile)
{
    if (profile.Error is not null || profile.ModsDirectory is null)
        throw new UpdaterException(profile.Error ?? "Select the active FS25 mods folder.");
}

static Dictionary<string, string?> ParseOptions(IEnumerable<string> input)
{
    var options = new Dictionary<string, string?>(StringComparer.Ordinal);
    using var args = input.GetEnumerator();
    while (args.MoveNext())
    {
        var name = args.Current;
        string? value = null;
        switch (name)
        {
            case "--profile": case "--game-profile": case "--mods-directory": case "--output": case "--sample":
            case "--archive": case "--log": case "--left": case "--right":
                if (!args.MoveNext() || args.Current.StartsWith("--")) throw new ArgumentException("A command option is missing its value.");
                value = args.Current;
                break;
            case "--dry-run": case "--json": case "--verbose": case "--non-interactive": case "--no-backup": case "--allow-unverified": case "--authorize-sync": case "--safe-mode":
                break;
            default:
                throw new ArgumentException("Unknown command option.");
        }
        if (!options.TryAdd(name, value)) throw new ArgumentException("A command option was repeated.");
    }
    return options;
}
sealed class InlineProgress(Action<TransferProgress> write) : IProgress<TransferProgress>
{
    public void Report(TransferProgress value) => write(value);
}
