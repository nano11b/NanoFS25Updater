namespace NanoFS25Updater.Core;

public sealed record ServerComparisonRow(
    string Field,
    string Left,
    string Right,
    bool Different);

public sealed record ServerComparisonReport(
    string LeftName,
    string RightName,
    IReadOnlyList<ServerComparisonRow> Rows,
    IReadOnlyList<string> SharedMods,
    IReadOnlyList<string> LeftOnlyMods,
    IReadOnlyList<string> RightOnlyMods,
    long SharedBytes,
    string Summary);

/// <summary>
/// Compares two cached or live server snapshots. Missing snapshots stay labeled unknown.
/// </summary>
public static class ServerComparison
{
    public static ServerComparisonReport Compare(ServerSnapshot? left, ServerSnapshot? right, string leftName, string rightName)
    {
        var leftMods = Index(left);
        var rightMods = Index(right);
        var shared = leftMods.Keys.Intersect(rightMods.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
        var leftOnly = leftMods.Keys.Except(rightMods.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
        var rightOnly = rightMods.Keys.Except(leftMods.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
        long sharedBytes = shared.Sum(id => leftMods[id].Size ?? rightMods[id].Size ?? 0);

        var rows = new List<ServerComparisonRow>
        {
            Row("Game version", left?.Version ?? left?.Game, right?.Version ?? right?.Game),
            Row("Map", left?.Map, right?.Map),
            Row("Players", FormatPlayers(left), FormatPlayers(right)),
            Row("Required mods", Count(left), Count(right)),
            Row("Checked", FormatTime(left), FormatTime(right)),
            Row("Manifest", Availability(left), Availability(right))
        };

        var summary = left is null || right is null
            ? "One or both servers have no cached snapshot. Open Server or Check for Updates to collect a live list."
            : $"{shared.Length} shared archive(s), {leftOnly.Length} only on {leftName}, {rightOnly.Length} only on {rightName}.";
        return new(leftName, rightName, rows, shared, leftOnly, rightOnly, sharedBytes, summary);
    }

    private static Dictionary<string, RemoteMod> Index(ServerSnapshot? snapshot) =>
        (snapshot?.Mods ?? []).Where(m => !string.IsNullOrWhiteSpace(m.FileName ?? m.Id))
            .GroupBy(m => m.FileName ?? m.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    private static ServerComparisonRow Row(string field, string? left, string? right)
    {
        var a = string.IsNullOrWhiteSpace(left) ? "Unknown" : left;
        var b = string.IsNullOrWhiteSpace(right) ? "Unknown" : right;
        return new(field, a, b, !a.Equals(b, StringComparison.OrdinalIgnoreCase));
    }

    private static string? FormatPlayers(ServerSnapshot? snapshot) =>
        snapshot is null ? null : $"{snapshot.Players?.ToString() ?? "?"} / {snapshot.Slots?.ToString() ?? "?"}";
    private static string? Count(ServerSnapshot? snapshot) => snapshot is null ? null : snapshot.Mods.Count.ToString();
    private static string? FormatTime(ServerSnapshot? snapshot) => snapshot?.CheckedAt.ToLocalTime().ToString("g");
    private static string Availability(ServerSnapshot? snapshot) =>
        snapshot is null ? "Unknown" : snapshot.ManifestAvailable ? "Available" : "Unavailable";
}
