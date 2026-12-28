namespace ClaudeUsageOverlay.Core;

/// <summary>Short formats for remaining time and reset moments, independent of the installed culture.</summary>
public static class TimeFormat
{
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

    /// <summary><c>Mi 08:30</c> or <c>Wed 08:30</c> in the given time zone.</summary>
    public static string WeekdayTime(DateTimeOffset moment, TimeZoneInfo timeZone, Texts texts)
    {
        var local = TimeZoneInfo.ConvertTime(moment, timeZone);
        return $"{texts.Weekdays[(int)local.DayOfWeek]} {local:HH\\:mm}";
    }

    /// <summary><c>vor 14 min</c> or <c>14 min ago</c>; from an hour on in hours, from a day on in days.</summary>
    public static string Age(TimeSpan age, Texts texts)
    {
        if (age < TimeSpan.FromHours(1))
        {
            return texts.MinutesAgo(Math.Max(0, (int)age.TotalMinutes));
        }

        return age < TimeSpan.FromDays(1) ? texts.HoursAgo((int)age.TotalHours) : texts.DaysAgo((int)age.TotalDays);
    }
}
