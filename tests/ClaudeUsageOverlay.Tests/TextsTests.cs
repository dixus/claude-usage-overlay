using System.Reflection;
using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

/// <summary>English output and the choice of language; the other test classes pin the German output.</summary>
public class TextsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 28);

    [Theory]
    [InlineData("auto", true, "de")]
    [InlineData("auto", false, "en")]
    [InlineData("de", false, "de")]
    [InlineData("en", true, "en")]
    [InlineData("fr", false, "en")]
    public void Language_follows_the_config_and_then_windows(string configured, bool germanWindows, string expected) =>
        Assert.Same(expected == "de" ? Texts.German : Texts.English, Texts.For(configured, germanWindows));

    [Theory]
    [InlineData("{}", "auto")]
    [InlineData("{\"language\": \"en\"}", "en")]
    [InlineData("{\"language\": \"fr\"}", "auto")]
    [InlineData("{\"language\": null}", "auto")]
    public void Config_accepts_known_languages_only(string json, string expected)
    {
        using var directories = new TempDirectories();
        File.WriteAllText(directories.Paths.ConfigFile, json);

        Assert.Equal(expected, OverlayConfig.Load(directories.Paths.ConfigFile).Language);
    }

    [Fact]
    public void Changed_language_makes_configs_unequal() =>
        Assert.NotEqual(new OverlayConfig(), new OverlayConfig { Language = "en" });

    [Fact]
    public void Both_languages_fill_every_text_and_list()
    {
        foreach (var property in typeof(Texts).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var german = property.GetValue(Texts.German);
            var english = property.GetValue(Texts.English);
            Assert.False(german is "" || english is "", property.Name);
            if (german is System.Collections.ICollection list)
            {
                Assert.Equal(list.Count, ((System.Collections.ICollection)english!).Count);
            }
        }
    }

    [Fact]
    public void Rows_and_tooltip()
    {
        var snapshot = new UsageSnapshot(1, "oauth", Now.AddMinutes(-14), new UsageWindow(0, null), new UsageWindow(87.8, new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero)));

        var state = DisplayModel.Build(snapshot, Now, new OverlayConfig(), TimeZoneInfo.Utc, Texts.English);

        Assert.Equal(new WindowRow("5h", 0, "0%", "inactive", BarLevel.Normal), state.FiveHour);
        Assert.Equal(new WindowRow("7d", 87.8, "88%", "Tue 10:00", BarLevel.Warning), state.SevenDay);
        Assert.Equal("14 min ago", state.AgeText);
        Assert.Equal("Claude Usage · 5h 0% · 7d 88%", DisplayModel.Tooltip(state));
        Assert.Equal("Waiting for Claude Code", DisplayModel.Build(null, Now, new OverlayConfig(), TimeZoneInfo.Utc, Texts.English).Message);
    }

    [Theory]
    [InlineData(80, "At this pace used up in 1h 20m, but the reset is 1h 57m away")]
    [InlineData(200, "At this pace it lasts until the reset in 1h 57m (it would be used up in 3h 20m)")]
    public void Forecast(int exhaustsInMinutes, string expected)
    {
        var snapshot = new UsageSnapshot(1, "oauth", Now, new UsageWindow(72, Now.AddMinutes(117)), null);

        Assert.Equal(expected, DisplayModel.Build(snapshot, Now, new OverlayConfig(), TimeZoneInfo.Utc, Texts.English, null, Now.AddMinutes(exhaustsInMinutes)).FiveHour!.Forecast);
    }

    [Theory]
    [InlineData(999, "999")]
    [InlineData(12_400, "12K")]
    [InlineData(26_600_000, "26.6M")]
    [InlineData(3_256_764_402, "3.26B")]
    public void Token_numbers(long tokens, string expected) => Assert.Equal(expected, TokenDisplay.Format(tokens, Texts.English));

    [Fact]
    public void Token_and_line_counter()
    {
        var history = new TokenHistory(
            Today, new Dictionary<DateOnly, TokenCounts> { [Today] = new(0, 26_600_000, 0, 0) },
            Today, new Dictionary<DateOnly, LineCounts> { [Today] = new(12_371, 472, 9) });

        var tokens = TokenDisplay.Build(history, Today, Texts.English);
        var lines = LineDisplay.Build(history, Today, Texts.English);

        Assert.Equal("Tokens 7d: 26.6M · Dec: 26.6M", tokens.Line);
        Assert.Equal(["Today", "7 days", "Dec", "Nov*"], tokens.Rows.Select(row => row.Label));
        Assert.Equal("* may be incomplete before 2026-11-28", tokens.Note);
        Assert.Equal("Lines 7d: +12,371 / −472 · Dec: +12,371 / −472", lines.Line);
    }

    [Fact]
    public void Activity()
    {
        var display = ActivityDisplay.Build(
            new ActivityState([new ActiveSession("alpha", true, Now.AddMinutes(-21), 4)], [new ActivityPeak(ActivityTracker.BucketStart(Now), 1, 4)]),
            Now, TimeZoneInfo.Utc, Texts.English);

        Assert.Equal(("1 session", "4 subagents", "3h max 5"), (display.Sessions, display.Subagents, display.Peak));
        Assert.Equal(["alpha · for 21m · 4 subagents"], display.Details);
        Assert.Equal("08:00–08:05: 1 session, 4 subagents (peak)", display.Bars[^1].Describe(Texts.English));
        Assert.Equal("07:55–08:00: not recorded", display.Bars[^2].Describe(Texts.English));
    }

    [Fact]
    public void Statusline_reads_the_language_only_when_it_prints_a_text()
    {
        var snapshot = new UsageSnapshot(1, "oauth", Now, null, new UsageWindow(30, Now.AddDays(2)));

        Assert.Equal("7d 30% (2d 0h)", StatuslineMode.OwnLine(snapshot, Now, () => throw new InvalidOperationException()));
        Assert.Equal("Claude-Usage: reset?", StatuslineMode.OwnLine(snapshot with { SevenDay = null }, Now, () => Texts.English));
        Assert.Equal("Claude-Usage: waiting for data", StatuslineMode.OwnLine(null, Now, () => Texts.English));
    }
}
