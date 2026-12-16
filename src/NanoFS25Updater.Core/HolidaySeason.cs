namespace NanoFS25Updater.Core;

/// <summary>
/// Seasonal UI gates that depend on the calendar month.
/// </summary>
public static class HolidaySeason
{
    public static bool IsDecember(DateTimeOffset when) => when.Month == 12;

    public static bool LightsActive(bool enabled, DateTimeOffset when) => enabled && IsDecember(when);
}
