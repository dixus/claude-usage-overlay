using System.Globalization;

namespace ClaudeUsageOverlay.Core;

public sealed record TokenRow(string Label, string Output, string Input, string CacheWrite, string CacheRead);

/// <summary>The token line of the overlay and the table in its tooltip.</summary>
public sealed record TokenDisplay(string Line, IReadOnlyList<TokenRow> Rows, string? Note)
{
    /// <summary>Claude Code deletes logs after 30 days by default, so the first scan reaches back this far.</summary>
    internal const int LogRetentionDays = 30;

    public static TokenDisplay Build(TokenHistory? history, DateOnly today, Texts texts)
    {
        if (history is null)
        {
            return new TokenDisplay(texts.ReadingTokens, [], null);
        }

        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var previousStart = monthStart.AddMonths(-1);
        var week = Sum(history, today.AddDays(-6), today);
        var month = Sum(history, monthStart, today);
        var note = IncompleteNote(history.FirstScan, previousStart, texts);
        return new TokenDisplay(
            texts.TokenLine(Format(week.Output, texts), MonthName(monthStart, texts), Format(month.Output, texts)),
            [
                Row(texts.Today, Sum(history, today, today)),
                Row(texts.SevenDays, week),
                Row(MonthName(monthStart, texts), month),
                Row(MonthName(previousStart, texts) + (note is null ? "" : "*"), Sum(history, previousStart, monthStart.AddDays(-1))),
            ],
            note);

        TokenRow Row(string label, TokenCounts counts) =>
            new(label, Format(counts.Output, texts), Format(counts.Input, texts), Format(counts.CacheWrite, texts), Format(counts.CacheRead, texts));
    }

    /// <summary>Marks a previous month that began before the logs the first scan could still read.</summary>
    internal static string? IncompleteNote(DateOnly firstScan, DateOnly previousStart, Texts texts)
    {
        var completeSince = firstScan.AddDays(-LogRetentionDays);
        return previousStart < completeSince ? texts.IncompleteBefore(completeSince) : null;
    }

    /// <summary><c>950</c>, <c>12 Tsd.</c>, <c>14,0 Mio.</c>, <c>3,26 Mrd.</c> or <c>12K</c>, <c>14.0M</c>, <c>3.26B</c>; independent of the installed culture.</summary>
    public static string Format(long tokens, Texts texts) => tokens switch
    {
        < 1_000 => tokens.ToString(CultureInfo.InvariantCulture),
        < 999_500 => Scaled(tokens / 1e3, "0", texts.Thousand, texts),
        < 999_950_000 => Scaled(tokens / 1e6, "0.0", texts.Million, texts),
        _ => Scaled(tokens / 1e9, "0.00", texts.Billion, texts),
    };

    private static string Scaled(double value, string format, string unit, Texts texts) =>
        $"{value.ToString(format, CultureInfo.InvariantCulture).Replace(".", texts.DecimalSeparator)}{unit}";

    internal static string MonthName(DateOnly day, Texts texts) => texts.Months[day.Month - 1];

    private static TokenCounts Sum(TokenHistory history, DateOnly from, DateOnly to) =>
        history.Days.Where(day => day.Key >= from && day.Key <= to).Aggregate(default(TokenCounts), (sum, day) => sum + day.Value);
}
