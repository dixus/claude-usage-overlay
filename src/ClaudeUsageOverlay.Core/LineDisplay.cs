using System.Globalization;

namespace ClaudeUsageOverlay.Core;

public sealed record LineRow(string Label, string Added, string Removed, string Edits);

/// <summary>The changed-lines line of the overlay and the table in its tooltip.</summary>
public sealed record LineDisplay(string Line, IReadOnlyList<LineRow> Rows, string? Note)
{
    public static LineDisplay Build(TokenHistory? history, DateOnly today, Texts texts)
    {
        if (history is null)
        {
            return new LineDisplay(texts.ReadingLines, [], null);
        }

        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var previousStart = monthStart.AddMonths(-1);
        var week = Sum(history, today.AddDays(-6), today);
        var month = Sum(history, monthStart, today);
        var note = TokenDisplay.IncompleteNote(history.LinesFirstScan, previousStart, texts);
        return new LineDisplay(
            texts.LineLine(Signed(week, texts), TokenDisplay.MonthName(monthStart, texts), Signed(month, texts)),
            [
                Row(texts.Today, Sum(history, today, today)),
                Row(texts.SevenDays, week),
                Row(TokenDisplay.MonthName(monthStart, texts), month),
                Row(TokenDisplay.MonthName(previousStart, texts) + (note is null ? "" : "*"), Sum(history, previousStart, monthStart.AddDays(-1))),
            ],
            note);

        LineRow Row(string label, LineCounts counts) => new(label, Format(counts.Added, texts), Format(counts.Removed, texts), Format(counts.Edits, texts));
    }

    /// <summary><c>+5.793 / −2.531</c> or <c>+5,793 / −2,531</c>; grouped independent of the installed culture.</summary>
    public static string Signed(LineCounts counts, Texts texts) => $"+{Format(counts.Added, texts)} / −{Format(counts.Removed, texts)}";

    public static string Format(long lines, Texts texts) => lines.ToString("N0", CultureInfo.InvariantCulture).Replace(",", texts.GroupSeparator);

    private static LineCounts Sum(TokenHistory history, DateOnly from, DateOnly to) =>
        history.Lines.Where(day => day.Key >= from && day.Key <= to).Aggregate(default(LineCounts), (sum, day) => sum + day.Value);
}
