using System.Globalization;

namespace ClaudeUsageOverlay.Core;

public sealed record LineRow(string Label, string Added, string Removed, string Edits);

/// <summary>The changed-lines line of the overlay and the table in its tooltip.</summary>
public sealed record LineDisplay(string Line, IReadOnlyList<LineRow> Rows, string? Note)
{
    public static LineDisplay Build(TokenHistory? history, DateOnly today)
    {
        if (history is null)
        {
            return new LineDisplay("Zeilen: Logs werden gelesen …", [], null);
        }

        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var previousStart = monthStart.AddMonths(-1);
        var week = Sum(history, today.AddDays(-6), today);
        var month = Sum(history, monthStart, today);
        var note = TokenDisplay.IncompleteNote(history.LinesFirstScan, previousStart);
        return new LineDisplay(
            $"Zeilen 7 T: {Signed(week)} · {TokenDisplay.MonthName(monthStart)}: {Signed(month)}",
            [
                Row("Heute", Sum(history, today, today)),
                Row("7 Tage", week),
                Row(TokenDisplay.MonthName(monthStart), month),
                Row(TokenDisplay.MonthName(previousStart) + (note is null ? "" : "*"), Sum(history, previousStart, monthStart.AddDays(-1))),
            ],
            note);
    }

    /// <summary><c>+5.793 / −2.531</c>; grouped with dots independent of the installed culture.</summary>
    public static string Signed(LineCounts counts) => $"+{Format(counts.Added)} / −{Format(counts.Removed)}";

    public static string Format(long lines) => lines.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.');

    private static LineRow Row(string label, LineCounts counts) => new(label, Format(counts.Added), Format(counts.Removed), Format(counts.Edits));

    private static LineCounts Sum(TokenHistory history, DateOnly from, DateOnly to) =>
        history.Lines.Where(day => day.Key >= from && day.Key <= to).Aggregate(default(LineCounts), (sum, day) => sum + day.Value);
}
