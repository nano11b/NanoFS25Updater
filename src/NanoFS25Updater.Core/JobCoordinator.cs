namespace NanoFS25Updater.Core;

public sealed record CoordinatedJob(
    string Id,
    string Group,
    string Name,
    string State,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    string? Detail);

/// <summary>
/// Serializes conflicting background work. Sync, verification, cache maintenance,
/// and repairs that touch the active mods folder share the "mods" group.
/// </summary>
public sealed class JobCoordinator
{
    public static readonly HashSet<string> ExclusiveGroups = new(StringComparer.OrdinalIgnoreCase)
    {
        "mods", "sync", "verify", "cache", "repair"
    };

    private readonly object _gate = new();
    private readonly Dictionary<string, CoordinatedJob> _running = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<CoordinatedJob> _recent = [];
    private const int MaxRecent = 80;

    public IReadOnlyList<CoordinatedJob> Running
    {
        get { lock (_gate) return _running.Values.OrderBy(j => j.StartedAt).ToArray(); }
    }

    public IReadOnlyList<CoordinatedJob> Recent
    {
        get { lock (_gate) return _recent.ToArray(); }
    }

    public bool IsBusy(string group)
    {
        lock (_gate) return ConflictsUnlocked(NormalizeGroup(group));
    }

    public bool TryBegin(string id, string group, string name, out string? reason)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A job id is required.", nameof(id));
        group = NormalizeGroup(group);
        lock (_gate)
        {
            if (_running.ContainsKey(id))
            {
                reason = "This job is already running.";
                return false;
            }
            if (ConflictsUnlocked(group))
            {
                var blocker = _running.Values.First(j => GroupsConflict(j.Group, group));
                reason = $"{blocker.Name} is already running.";
                return false;
            }
            _running[id] = new(id, group, name, "Running", DateTimeOffset.UtcNow, null, null);
            reason = null;
            return true;
        }
    }

    public CoordinatedJob Finish(string id, string state, string? detail = null)
    {
        lock (_gate)
        {
            if (!_running.TryGetValue(id, out var job))
                return new(id, "", "", state, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, detail);
            _running.Remove(id);
            var done = job with { State = state, FinishedAt = DateTimeOffset.UtcNow, Detail = detail };
            _recent.Insert(0, done);
            while (_recent.Count > MaxRecent) _recent.RemoveAt(_recent.Count - 1);
            return done;
        }
    }

    public void CancelAll(string detail = "Cancelled")
    {
        lock (_gate)
        {
            foreach (var job in _running.Values.ToArray())
            {
                _running.Remove(job.Id);
                _recent.Insert(0, job with { State = "Cancelled", FinishedAt = DateTimeOffset.UtcNow, Detail = detail });
            }
            while (_recent.Count > MaxRecent) _recent.RemoveAt(_recent.Count - 1);
        }
    }

    public static string NormalizeGroup(string? group)
    {
        var value = (group ?? "background").Trim().ToLowerInvariant();
        return value.Length == 0 ? "background" : value;
    }

    private bool ConflictsUnlocked(string group)
    {
        if (_running.Count == 0) return false;
        return _running.Values.Any(job => GroupsConflict(job.Group, group));
    }

    public static bool GroupsConflict(string left, string right)
    {
        left = NormalizeGroup(left);
        right = NormalizeGroup(right);
        if (left.Equals(right, StringComparison.OrdinalIgnoreCase)) return true;
        return ExclusiveGroups.Contains(left) && ExclusiveGroups.Contains(right);
    }
}
