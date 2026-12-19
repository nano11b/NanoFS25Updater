namespace NanoFS25Updater.Core;

public static class DashboardCards
{
    public static readonly string[] All =
        ["community", "events", "health", "storage", "notifications", "downloads"];

    public static IReadOnlyList<string> NormalizeHidden(IReadOnlyList<string>? hidden)
    {
        var allowed = new HashSet<string>(All, StringComparer.OrdinalIgnoreCase);
        return (hidden ?? [])
            .Select(v => (v ?? "").Trim().ToLowerInvariant())
            .Where(allowed.Contains)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static bool Visible(IReadOnlyList<string>? hidden, string card) =>
        !NormalizeHidden(hidden).Contains(card, StringComparer.OrdinalIgnoreCase);
}
