namespace NanoFS25Updater.Core;

public sealed record RecoveryItem(
    string Kind,
    string Title,
    string Detail,
    string Status,
    string? Action);

public sealed record RecoveryReport(
    IReadOnlyList<RecoveryItem> Items,
    string Summary);

/// <summary>
/// Aggregates pending transactions, restore points, and backup integrity for the Recovery Center.
/// Mod archive backups are not savegame backups.
/// </summary>
public static class RecoveryCenter
{
    public static RecoveryReport Build(
        bool pendingTransaction,
        IReadOnlyList<BackupRecord> backups,
        bool settingsBackupPresent,
        int damagedBackups)
    {
        var items = new List<RecoveryItem>();
        if (pendingTransaction)
            items.Add(new("transaction", "Interrupted synchronization",
                "A recovery journal is present for the active mods folder.",
                HealthStatuses.RequiresAttention, "recover-transaction"));
        else
            items.Add(new("transaction", "No pending installation",
                "The active mods folder has no interrupted transaction journal.",
                HealthStatuses.Healthy, null));

        if (settingsBackupPresent)
            items.Add(new("settings", "Settings migration backup",
                "A schema backup of settings.json is available beside the current file.",
                HealthStatuses.Healthy, null));

        int verified = backups.Count(b => b.Integrity.Contains("Verified", StringComparison.OrdinalIgnoreCase)
            || b.Integrity.Equals("OK", StringComparison.OrdinalIgnoreCase));
        int uncheckedCount = backups.Count - verified - damagedBackups;
        items.Add(new("backups", "Mod archive backups",
            $"{backups.Count} restore point(s). {verified} verified, {Math.Max(0, damagedBackups)} damaged, {Math.Max(0, uncheckedCount)} unchecked. These are ZIP backups, not savegames.",
            damagedBackups > 0 ? HealthStatuses.Warning : HealthStatuses.Healthy,
            damagedBackups > 0 ? "Open Backups" : null));

        if (backups.Count == 0)
            items.Add(new("empty", "No mod restore points",
                "Synchronize or replace an archive to create a recoverable backup.",
                HealthStatuses.Unknown, null));

        var attention = items.Count(i => i.Status is HealthStatuses.RequiresAttention or HealthStatuses.Warning or HealthStatuses.Critical);
        var summary = attention == 0
            ? "No recovery action is required from the current evidence."
            : $"{attention} recovery item(s) need review. Savegames are never overwritten by ordinary mod synchronization.";
        return new(items, summary);
    }
}
