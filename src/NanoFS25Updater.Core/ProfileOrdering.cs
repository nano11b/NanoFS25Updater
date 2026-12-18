namespace NanoFS25Updater.Core;

/// <summary>
/// Reorders server profiles by swapping adjacent <see cref="ServerProfile.SortOrder"/> slots.
/// </summary>
public static class ProfileOrdering
{
    public static IReadOnlyList<ServerProfile> Move(IReadOnlyList<ServerProfile> profiles, string profileId, int delta)
    {
        if (profiles.Count == 0 || string.IsNullOrWhiteSpace(profileId) || delta == 0)
            return Dense(profiles);

        var list = profiles
            .OrderBy(p => p.SortOrder)
            .ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var index = list.FindIndex(p => p.Id.Equals(profileId, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return Dense(list);

        var target = index + delta;
        if (target < 0 || target >= list.Count) return Dense(list);

        (list[index], list[target]) = (list[target], list[index]);
        // Assign dense SortOrder from the swapped list order (do not re-sort by old keys).
        return list.Select((p, i) => p with { SortOrder = i }).ToList();
    }

    public static IReadOnlyList<ServerProfile> Dense(IReadOnlyList<ServerProfile> profiles) =>
        profiles
            .OrderBy(p => p.SortOrder)
            .ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
            .Select((p, index) => p with { SortOrder = index })
            .ToList();
}
