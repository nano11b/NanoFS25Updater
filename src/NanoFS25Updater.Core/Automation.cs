using System.Text;
using System.Text.Json;

namespace NanoFS25Updater.Core;

public static class AutomationTriggers
{
    public const string Startup = "startup";
    public const string ServerAvailable = "server-available";
    public const string ManifestChanged = "manifest-changed";
    public const string NewMods = "new-mods";
    public const string MaintenanceWindow = "maintenance-window";
    public const string ConnectivityRestored = "connectivity-restored";
    public const string GameClosed = "game-closed";
    public const string FailedDownloadRetry = "failed-download-retry";
    public const string AppUpdateAvailable = "app-update-available";

    public static readonly string[] All =
    [
        Startup, ServerAvailable, ManifestChanged, NewMods, MaintenanceWindow,
        ConnectivityRestored, GameClosed, FailedDownloadRetry, AppUpdateAvailable
    ];

    public static string Normalize(string? trigger)
    {
        var value = (trigger ?? "").Trim().ToLowerInvariant();
        return All.Contains(value) ? value : Startup;
    }
}

public static class AutomationActions
{
    public const string CheckServer = "check-server";
    public const string RefreshManifest = "refresh-manifest";
    public const string VerifyArchives = "verify-archives";
    public const string PreparePreview = "prepare-preview";
    public const string SynchronizeAuthorized = "synchronize-authorized";
    public const string RetryFailed = "retry-failed";
    public const string CacheMaintenance = "cache-maintenance";
    public const string Notify = "notify";
    public const string ActivityReport = "activity-report";

    public static readonly string[] All =
    [
        CheckServer, RefreshManifest, VerifyArchives, PreparePreview, SynchronizeAuthorized,
        RetryFailed, CacheMaintenance, Notify, ActivityReport
    ];

    public static readonly HashSet<string> FileChanging = new(StringComparer.OrdinalIgnoreCase)
    {
        SynchronizeAuthorized, RetryFailed, CacheMaintenance
    };

    public static string Normalize(string? action)
    {
        var value = (action ?? "").Trim().ToLowerInvariant();
        return All.Contains(value) ? value : CheckServer;
    }

    public static bool ChangesFiles(string action) => FileChanging.Contains(Normalize(action));
}

public sealed record AutomationCondition(
    string Kind,
    string? Value = null)
{
    public static AutomationCondition Normalize(AutomationCondition? condition)
    {
        var kind = (condition?.Kind ?? "").Trim().ToLowerInvariant();
        if (kind.Length == 0) kind = "always";
        return new(kind, string.IsNullOrWhiteSpace(condition?.Value) ? null : condition!.Value!.Trim());
    }
}

public sealed record AutomationRule
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = "Untitled rule";
    public string Trigger { get; init; } = AutomationTriggers.Startup;
    public IReadOnlyList<AutomationCondition> Conditions { get; init; } = [];
    public string Action { get; init; } = AutomationActions.CheckServer;
    public bool Enabled { get; init; }
    public DateTimeOffset? LastExecution { get; init; }
    public DateTimeOffset? NextScheduled { get; init; }
    public string? LastResult { get; init; }
    public string? FailureReason { get; init; }
    public int ConsecutiveFailures { get; init; }
    public string? ProfileId { get; init; }

    public static AutomationRule Normalize(AutomationRule? rule)
    {
        rule ??= new();
        var id = string.IsNullOrWhiteSpace(rule.Id) ? Guid.NewGuid().ToString("N") : rule.Id.Trim();
        var name = string.IsNullOrWhiteSpace(rule.Name) ? "Untitled rule" : rule.Name.Trim();
        if (name.Length > 80) name = name[..80];
        var conditions = (rule.Conditions ?? [])
            .Select(AutomationCondition.Normalize)
            .Take(12)
            .ToArray();
        return rule with
        {
            Id = id,
            Name = name,
            Trigger = AutomationTriggers.Normalize(rule.Trigger),
            Conditions = conditions,
            Action = AutomationActions.Normalize(rule.Action),
            ConsecutiveFailures = Math.Clamp(rule.ConsecutiveFailures, 0, 20),
            ProfileId = string.IsNullOrWhiteSpace(rule.ProfileId) ? null : rule.ProfileId.Trim()
        };
    }
}

public sealed record AutomationPermissions
{
    public bool AllowFileChanges { get; init; }
    public bool AllowScheduledSync { get; init; }
    public bool AllowCacheCleanup { get; init; }
    public bool AllowRetryFailed { get; init; }

    public bool Authorizes(string action) => AutomationActions.Normalize(action) switch
    {
        AutomationActions.SynchronizeAuthorized => AllowFileChanges && AllowScheduledSync,
        AutomationActions.RetryFailed => AllowFileChanges && AllowRetryFailed,
        AutomationActions.CacheMaintenance => AllowCacheCleanup,
        _ => true
    };
}

public sealed record AutomationContext(
    DateTimeOffset NowLocal,
    string Trigger,
    string ActiveProfileId,
    bool ServerAvailable,
    bool GameRunning,
    long? FreeBytes,
    long? PendingBytes,
    string NetworkType,
    bool SyncBusy,
    bool NotificationsEnabled,
    bool Offline,
    bool DiskReady,
    string SyncStatus,
    bool ManifestChanged,
    bool NewModsAvailable,
    bool AppUpdateAvailable,
    bool ConnectivityRestored,
    bool GameJustClosed,
    bool FailedDownloadsEligible);

public sealed record AutomationDecision(
    AutomationRule Rule,
    bool ShouldRun,
    string Reason,
    bool RequiresAuthorization);

public sealed record AutomationExecution(
    string Id,
    string RuleId,
    string RuleName,
    string Trigger,
    string Action,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    string Result,
    string? FailureReason,
    bool DryRun);

/// <summary>
/// Rule evaluation, loop prevention, and bounded retries. Does not execute actions.
/// </summary>
public static class AutomationEngine
{
    public const int MaxConsecutiveFailures = 3;
    public static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(45);
    public static readonly TimeSpan FailureBackoff = TimeSpan.FromMinutes(10);

    public static AutomationDecision Evaluate(
        AutomationRule rule,
        AutomationContext context,
        AutomationPermissions permissions,
        IReadOnlySet<string>? inFlightRuleIds = null)
    {
        rule = AutomationRule.Normalize(rule);
        if (!rule.Enabled)
            return new(rule, false, "Rule is disabled.", false);
        if (!string.Equals(rule.Trigger, AutomationTriggers.Normalize(context.Trigger), StringComparison.OrdinalIgnoreCase))
            return new(rule, false, "Trigger does not match.", false);
        if (rule.ProfileId is { } profile
            && !profile.Equals(context.ActiveProfileId, StringComparison.OrdinalIgnoreCase))
            return new(rule, false, "Rule is limited to another server profile.", false);
        if (inFlightRuleIds is not null && inFlightRuleIds.Contains(rule.Id))
            return new(rule, false, "This rule is already running.", false);
        if (rule.ConsecutiveFailures >= MaxConsecutiveFailures)
            return new(rule, false, "Rule paused after repeated failures. Re-enable it after reviewing the failure reason.", false);
        if (rule.LastExecution is { } last)
        {
            var wait = rule.ConsecutiveFailures > 0 ? FailureBackoff : Cooldown;
            if (context.NowLocal - last.ToLocalTime() < wait)
                return new(rule, false, "Cooldown is still active.", false);
        }
        foreach (var condition in rule.Conditions)
        {
            if (!Matches(condition, context, out var reason))
                return new(rule, false, reason, false);
        }

        bool fileChange = AutomationActions.ChangesFiles(rule.Action);
        if (fileChange && !permissions.Authorizes(rule.Action))
            return new(rule, false, "This action needs explicit user authorization.", true);
        if (fileChange && context.GameRunning)
            return new(rule, false, "Close Farming Simulator 25 before changing mods.", true);
        if (fileChange && !context.DiskReady)
            return new(rule, false, "The mods folder is not ready.", true);
        if (fileChange && context.Offline)
            return new(rule, false, "A live server check is required before changing files.", true);
        if (context.SyncBusy && AutomationActions.ChangesFiles(rule.Action))
            return new(rule, false, "Another synchronization job is running.", false);
        if (rule.Action == AutomationActions.CacheMaintenance && !permissions.AllowCacheCleanup)
            return new(rule, false, "Cache cleanup needs explicit authorization.", true);

        return new(rule, true, "Conditions matched.", fileChange);
    }

    public static IReadOnlyList<AutomationDecision> EvaluateAll(
        IEnumerable<AutomationRule> rules,
        AutomationContext context,
        AutomationPermissions permissions,
        IReadOnlySet<string>? inFlightRuleIds = null) =>
        rules.Select(rule => Evaluate(rule, context, permissions, inFlightRuleIds)).ToList();

    public static bool Matches(AutomationCondition condition, AutomationContext context, out string reason)
    {
        condition = AutomationCondition.Normalize(condition);
        reason = "";
        switch (condition.Kind)
        {
            case "always":
                return true;
            case "profile":
                if (condition.Value is null || condition.Value.Equals(context.ActiveProfileId, StringComparison.OrdinalIgnoreCase))
                    return true;
                reason = "Selected server profile does not match.";
                return false;
            case "server-available":
                if (context.ServerAvailable && !context.Offline) return true;
                reason = "The server is not available.";
                return false;
            case "game-closed":
                if (!context.GameRunning) return true;
                reason = "Farming Simulator 25 is running.";
                return false;
            case "disk-space":
                long needed = 0;
                if (condition.Value is not null) long.TryParse(condition.Value, out needed);
                if (needed <= 0) needed = 512L * 1024 * 1024;
                if (context.FreeBytes is { } free && free >= needed) return true;
                reason = "Not enough free disk space.";
                return false;
            case "pending-size-max":
                long max = long.MaxValue;
                if (condition.Value is not null) long.TryParse(condition.Value, out max);
                if (context.PendingBytes is { } pending && pending <= max) return true;
                if (context.PendingBytes is null) { reason = "Pending download size is unknown."; return false; }
                reason = "Pending download size exceeds the rule limit.";
                return false;
            case "network":
                if (condition.Value is null
                    || condition.Value.Equals("any", StringComparison.OrdinalIgnoreCase)
                    || condition.Value.Equals(context.NetworkType, StringComparison.OrdinalIgnoreCase))
                    return true;
                reason = "Network connection type does not match.";
                return false;
            case "time-of-day":
                if (InsideHours(condition.Value, context.NowLocal)) return true;
                reason = "Current time is outside the allowed hours.";
                return false;
            case "day-of-week":
                if (DayAllowed(condition.Value, context.NowLocal.DayOfWeek)) return true;
                reason = "Current day is not allowed.";
                return false;
            case "sync-status":
                if (condition.Value is null
                    || condition.Value.Equals(context.SyncStatus, StringComparison.OrdinalIgnoreCase))
                    return true;
                reason = "Synchronization status does not match.";
                return false;
            case "notifications":
                bool want = condition.Value is null or "on" or "true";
                if (context.NotificationsEnabled == want) return true;
                reason = "Notification preference does not match.";
                return false;
            default:
                reason = "Unknown condition.";
                return false;
        }
    }

    public static AutomationRule AfterRun(AutomationRule rule, DateTimeOffset at, bool success, string? failure)
    {
        rule = AutomationRule.Normalize(rule);
        return rule with
        {
            LastExecution = at,
            LastResult = success ? "Succeeded" : "Failed",
            FailureReason = success ? null : failure,
            ConsecutiveFailures = success ? 0 : rule.ConsecutiveFailures + 1,
            Enabled = success || rule.ConsecutiveFailures + 1 < MaxConsecutiveFailures ? rule.Enabled : false
        };
    }

    private static bool InsideHours(string? value, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(value)) return true;
        var parts = value.Split('-', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || !int.TryParse(parts[0], out var start) || !int.TryParse(parts[1], out var end))
            return true;
        start = Math.Clamp(start, 0, 23);
        end = Math.Clamp(end, 0, 23);
        int hour = now.Hour;
        if (start == end) return true;
        return start < end ? hour >= start && hour < end : hour >= start || hour < end;
    }

    private static bool DayAllowed(string? days, DayOfWeek day)
    {
        if (string.IsNullOrWhiteSpace(days) || days.Equals("everyday", StringComparison.OrdinalIgnoreCase))
            return true;
        var token = day switch
        {
            DayOfWeek.Monday => "mon",
            DayOfWeek.Tuesday => "tue",
            DayOfWeek.Wednesday => "wed",
            DayOfWeek.Thursday => "thu",
            DayOfWeek.Friday => "fri",
            DayOfWeek.Saturday => "sat",
            _ => "sun"
        };
        return days.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(part => part.StartsWith(token, StringComparison.OrdinalIgnoreCase)
                || part.Equals(day.ToString(), StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class AutomationRuleStore
{
    private readonly string _path;

    public AutomationRuleStore(string appDataDirectory)
    {
        var root = Path.Combine(Path.GetFullPath(appDataDirectory), "automation");
        Directory.CreateDirectory(root);
        _path = Path.Combine(root, "rules.json");
    }

    public string FilePath => _path;

    public async Task<IReadOnlyList<AutomationRule>> LoadAsync(CancellationToken token = default)
    {
        var rows = await JsonFile.ReadAsync<List<AutomationRule>>(_path, token) ?? [];
        return rows.Select(AutomationRule.Normalize).ToList();
    }

    public Task SaveAsync(IEnumerable<AutomationRule> rules, CancellationToken token = default) =>
        JsonFile.WriteAsync(_path, rules.Select(AutomationRule.Normalize).ToList(), token);
}

public sealed class ExecutionHistoryStore
{
    private readonly string _path;
    private const int MaxEntries = 500;

    public ExecutionHistoryStore(string appDataDirectory)
    {
        var root = Path.Combine(Path.GetFullPath(appDataDirectory), "automation");
        Directory.CreateDirectory(root);
        _path = Path.Combine(root, "executions.jsonl");
    }

    public async Task AppendAsync(AutomationExecution execution, CancellationToken token = default)
    {
        FileSafety.RejectLinks(_path);
        await File.AppendAllTextAsync(_path, JsonSerializer.Serialize(execution) + "\n", Encoding.UTF8, token);
        await TrimAsync(token);
    }

    public async Task<IReadOnlyList<AutomationExecution>> ReadAsync(int limit = 100, CancellationToken token = default)
    {
        if (!File.Exists(_path)) return [];
        FileSafety.RejectLinks(_path);
        var list = new List<AutomationExecution>();
        foreach (var line in await File.ReadAllLinesAsync(_path, token))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                if (JsonSerializer.Deserialize<AutomationExecution>(line) is { } row) list.Add(row);
            }
            catch (JsonException) { }
        }
        return list.OrderByDescending(e => e.FinishedAt).Take(Math.Clamp(limit, 1, MaxEntries)).ToList();
    }

    private async Task TrimAsync(CancellationToken token)
    {
        var rows = await ReadAsync(MaxEntries + 40, token);
        if (rows.Count <= MaxEntries) return;
        var builder = new StringBuilder();
        foreach (var row in rows.Take(MaxEntries).Reverse())
            builder.Append(JsonSerializer.Serialize(row)).Append('\n');
        await File.WriteAllTextAsync(_path, builder.ToString(), Encoding.UTF8, token);
    }
}
