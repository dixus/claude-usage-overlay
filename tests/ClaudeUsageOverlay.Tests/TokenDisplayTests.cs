using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

public class TokenDisplayTests
{
    [Theory]
    [InlineData(0, "0")]
    [InlineData(999, "999")]
    [InlineData(12_400, "12 Tsd.")]
    [InlineData(999_600, "1,0 Mio.")]
    [InlineData(13_982_152, "14,0 Mio.")]
    [InlineData(999_960_000, "1,00 Mrd.")]
    [InlineData(3_256_764_402, "3,26 Mrd.")]
    public void Formats_numbers_in_german_short_form(long tokens, string expected) => Assert.Equal(expected, TokenDisplay.Format(tokens, Texts.German));

    [Fact]
    public void Says_so_while_the_first_scan_is_running() =>
        Assert.Equal("Tokens: Logs werden gelesen …", TokenDisplay.Build(null, new DateOnly(2026, 12, 19), Texts.German).Line);

    [Fact]
    public void Sums_today_seven_days_and_both_months()
    {
        var display = TokenDisplay.Build(History(new DateOnly(2026, 12, 19)), new DateOnly(2026, 12, 19), Texts.German);

        Assert.Equal("Tokens 7 T: 3,0 Mio. · Dez: 7,0 Mio.", display.Line);
        Assert.Equal(["Heute", "7 Tage", "Dez", "Nov*"], display.Rows.Select(row => row.Label));
        Assert.Equal(["1,0 Mio.", "3,0 Mio.", "7,0 Mio.", "8,0 Mio."], display.Rows.Select(row => row.Output));
        Assert.Equal("* vor dem 19.11.2026 evtl. unvollständig", display.Note);
    }

    [Fact]
    public void The_previous_month_crosses_the_year_and_loses_its_mark_once_fully_recorded()
    {
        var display = TokenDisplay.Build(History(new DateOnly(2026, 12, 19)), new DateOnly(2027, 1, 2), Texts.German);

        Assert.Equal(["Heute", "7 Tage", "Jan", "Dez"], display.Rows.Select(row => row.Label));
        Assert.Equal("7,0 Mio.", display.Rows[3].Output);
        Assert.Null(display.Note);
    }

    [Fact]
    public void Line_display_sums_the_same_periods_with_signed_grouped_numbers()
    {
        var display = LineDisplay.Build(History(new DateOnly(2026, 12, 19)), new DateOnly(2026, 12, 19), Texts.German);

        Assert.Equal("Zeilen 7 T: +1.200 / −45 · Dez: +5.200 / −145", display.Line);
        Assert.Equal(["Heute", "7 Tage", "Dez", "Nov*"], display.Rows.Select(row => row.Label));
        Assert.Equal(["1.000", "1.200", "5.200", "8.000"], display.Rows.Select(row => row.Added));
        Assert.Equal(["1", "3", "7", "8"], display.Rows.Select(row => row.Edits));
        Assert.Equal("* vor dem 19.11.2026 evtl. unvollständig", display.Note);
    }

    [Fact]
    public void Line_display_says_so_while_the_first_scan_is_running() =>
        Assert.Equal("Zeilen: Logs werden gelesen …", LineDisplay.Build(null, new DateOnly(2026, 12, 19), Texts.German).Line);

    private static TokenHistory History(DateOnly firstScan) => new(
        firstScan,
        new Dictionary<DateOnly, TokenCounts>
        {
            [new(2026, 11, 30)] = new(0, 8_000_000, 0, 0),
            [new(2026, 12, 12)] = new(0, 4_000_000, 0, 0),
            [new(2026, 12, 13)] = new(0, 2_000_000, 0, 0),
            [new(2026, 12, 19)] = new(0, 1_000_000, 0, 0),
        },
        firstScan,
        new Dictionary<DateOnly, LineCounts>
        {
            [new(2026, 11, 30)] = new(8_000, 0, 8),
            [new(2026, 12, 12)] = new(4_000, 100, 4),
            [new(2026, 12, 13)] = new(200, 30, 2),
            [new(2026, 12, 19)] = new(1_000, 15, 1),
        });
}
