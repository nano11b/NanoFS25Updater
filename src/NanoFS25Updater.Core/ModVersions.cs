namespace NanoFS25Updater.Core;

public static class ModVersions
{
    public static bool Equivalent(string? left, string? right)
    {
        if (string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
        return TryCompare(left, right, out var order) && order == 0;
    }

    public static bool TryCompare(string? left, string? right, out int comparison)
    {
        comparison = 0;
        if (!TryParts(left, out var a) || !TryParts(right, out var b)) return false;
        int count = Math.Max(a.Length, b.Length);
        for (int i = 0; i < count; i++)
        {
            int x = i < a.Length ? a[i] : 0;
            int y = i < b.Length ? b[i] : 0;
            if (x == y) continue;
            comparison = x.CompareTo(y);
            return true;
        }
        return true;
    }

    public static string? DescribeGameVersion(string? installed, string? server)
    {
        if (string.IsNullOrWhiteSpace(installed) || string.IsNullOrWhiteSpace(server)) return null;
        if (!VersionTrust.IsUsable(installed)) return null;
        if (Equivalent(installed, server)) return null;
        if (TryCompare(installed, server, out var order) && order < 0)
            return $"The installed game version {installed.Trim()} is older than the server version {server.Trim()}.";
        if (TryCompare(installed, server, out order) && order > 0)
            return $"The installed game version {installed.Trim()} is newer than the server version {server.Trim()}.";
        return $"The installed game version {installed.Trim()} differs from the server version {server.Trim()}.";
    }

    private static bool TryParts(string? value, out int[] parts)
    {
        parts = [];
        if (string.IsNullOrWhiteSpace(value) || value.Length > 64) return false;
        var text = value.Trim();
        if (text.StartsWith('v') || text.StartsWith('V')) text = text[1..];
        if (text.Length == 0) return false;
        var tokens = text.Split('.');
        if (tokens.Length is < 1 or > 8) return false;
        var parsed = new int[tokens.Length];
        for (int i = 0; i < tokens.Length; i++)
        {
            if (tokens[i].Length is 0 or > 9 || !tokens[i].All(char.IsAsciiDigit) || !int.TryParse(tokens[i], out parsed[i]))
                return false;
        }
        parts = parsed;
        return true;
    }
}
