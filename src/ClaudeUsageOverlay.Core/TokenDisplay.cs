using System.Globalization;

namespace ClaudeUsageOverlay.Core;

public sealed record TokenRow(string Label, string Output, string Input, string CacheWrite, string CacheRead);

/// <summary>The token line of the overlay and the table in its tooltip.</summary>
public sealed record TokenDisplay(string Line, IReadOnlyList<TokenRow> Rows, string? Note)
{
    /// <summary>Claude Code deletes logs after 30 days by default, so the first scan reaches back this far.</summary>
    private const int LogRetentionDays = 30;

    private static readonly string[] MonthAbbreviations = ["Jan", "Feb", "Mär", "Apr", "Mai", "Jun", "Jul", "Aug", "Sep", "Okt", "Nov", "Dez"];

    public static TokenDisplay Build(TokenHistory? history, DateOnly today)
    {
        if (history is null)
        {
            return new TokenDisplay("Tokens: Logs werden gelesen …", [], null);
        }

        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var previousStart = monthStart.AddMonths(-1);
        var week = Sum(history, today.AddDays(-6), today);
        var month = Sum(history, monthStart, today);
        var completeSince = history.FirstScan.AddDays(-LogRetentionDays);
        var incomplete = previousStart < completeSince;
        return new TokenDisplay(
            $"Tokens 7 T: {Format(week.Output)} · {MonthName(monthStart)}: {Format(month.Output)}",
            [
                Row("Heute", Sum(history, today, today)),
                Row("7 Tage", week),
                Row(MonthName(monthStart), month),
                Row(MonthName(previousStart) + (incomplete ? "*" : ""), Sum(history, previousStart, monthStart.AddDays(-1))),
            ],
            incomplete ? $"* vor dem {completeSince:dd\\.MM\\.yyyy} evtl. unvollständig" : null);
    }

    /// <summary><c>950</c>, <c>12 Tsd.</c>, <c>14,0 Mio.</c>, <c>3,26 Mrd.</c>; independent of the installed culture.</summary>
    public static string Format(long tokens) => tokens switch
    {
        < 1_000 => tokens.ToString(CultureInfo.InvariantCulture),
        < 999_500 => Scaled(tokens / 1e3, "0", "Tsd."),
        < 999_950_000 => Scaled(tokens / 1e6, "0.0", "Mio."),
        _ => Scaled(tokens / 1e9, "0.00", "Mrd."),
    };

    private static string Scaled(double value, string format, string unit) =>
        $"{value.ToString(format, CultureInfo.InvariantCulture).Replace('.', ',')} {unit}";

    private static string MonthName(DateOnly day) => MonthAbbreviations[day.Month - 1];

    private static TokenRow Row(string label, TokenCounts counts) =>
        new(label, Format(counts.Output), Format(counts.Input), Format(counts.CacheWrite), Format(counts.CacheRead));

    private static TokenCounts Sum(TokenHistory history, DateOnly from, DateOnly to) =>
        history.Days.Where(day => day.Key >= from && day.Key <= to).Aggregate(default(TokenCounts), (sum, day) => sum + day.Value);
}
