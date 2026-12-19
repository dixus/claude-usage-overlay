namespace ClaudeUsageOverlay.Core;

/// <summary>German short formats for remaining time and reset moments, independent of the installed culture.</summary>
public static class TimeFormat
{
    private static readonly string[] WeekdayAbbreviations = ["So", "Mo", "Di", "Mi", "Do", "Fr", "Sa"];

    /// <summary><c>2h 35m</c>, <c>35m</c>, <c>3d 4h</c> or <c>&lt;1m</c>; rounded up to the next minute.</summary>
    public static string Remaining(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero)
        {
            return "0m";
        }

        var totalMinutes = (long)Math.Ceiling(remaining.TotalMinutes);
        if (remaining < TimeSpan.FromMinutes(1))
        {
            return "<1m";
        }

        var days = totalMinutes / (24 * 60);
        var hours = totalMinutes / 60 % 24;
        var minutes = totalMinutes % 60;
        if (days > 0)
        {
            return $"{days}d {hours}h";
        }

        return hours > 0 ? $"{hours}h {minutes:00}m" : $"{minutes}m";
    }

    /// <summary><c>Mi 08:30</c> in the given time zone.</summary>
    public static string WeekdayTime(DateTimeOffset moment, TimeZoneInfo timeZone)
    {
        var local = TimeZoneInfo.ConvertTime(moment, timeZone);
        return $"{WeekdayAbbreviations[(int)local.DayOfWeek]} {local:HH\\:mm}";
    }

    /// <summary><c>vor 14 min</c>, <c>vor 3 h</c>, <c>vor 2 d</c>.</summary>
    public static string Age(TimeSpan age)
    {
        if (age < TimeSpan.FromHours(1))
        {
            return $"vor {Math.Max(0, (int)age.TotalMinutes)} min";
        }

        return age < TimeSpan.FromDays(1) ? $"vor {(int)age.TotalHours} h" : $"vor {(int)age.TotalDays} d";
    }
}
