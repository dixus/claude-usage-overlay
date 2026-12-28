using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

public class DisplayModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 8, 25, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");

    private static UsageSnapshot Snapshot(UsageWindow? fiveHour, UsageWindow? sevenDay, DateTimeOffset? fetchedAt = null) =>
        new(1, "statusline", fetchedAt ?? Now.AddMinutes(-1), fiveHour, sevenDay);

    [Fact]
    public void NoSnapshot_ShowsWaitingMessageAndNoBars()
    {
        var state = DisplayModel.Build(null, Now, new OverlayConfig(), Berlin, Texts.German);

        Assert.False(state.HasData);
        Assert.Equal("Warte auf Claude Code", state.Message);
        Assert.Null(state.FiveHour);
        Assert.Null(state.SevenDay);
    }

    [Fact]
    public void Forecast_BeforeReset_MarksTheCountdownAndExplains()
    {
        var state = DisplayModel.Build(
            Snapshot(new UsageWindow(72, Now.AddMinutes(117)), null), Now, new OverlayConfig(), Berlin, Texts.German,
            fiveHourExhaustsAt: Now.AddMinutes(80));

        Assert.True(state.FiveHour!.RunsOut);
        Assert.Equal("Bei gleichem Tempo in 1h 20m aufgebraucht, Reset erst in 1h 57m", state.FiveHour.Forecast);
        Assert.Equal("1h 57m", state.FiveHour.Detail);
    }

    [Fact]
    public void Forecast_AfterReset_OnlyExplains()
    {
        var state = DisplayModel.Build(
            Snapshot(new UsageWindow(42, Now.AddMinutes(155)), null), Now, new OverlayConfig(), Berlin, Texts.German,
            fiveHourExhaustsAt: Now.AddMinutes(200));

        Assert.False(state.FiveHour!.RunsOut);
        Assert.Equal("Bei gleichem Tempo reicht es bis zum Reset in 2h 35m (aufgebraucht wäre es in 3h 20m)", state.FiveHour.Forecast);
    }

    [Fact]
    public void BuildBlocks_AsksTheProjectionPerSnapshot()
    {
        var snapshot = Snapshot(new UsageWindow(72, Now.AddMinutes(117)), null);
        var blocks = new[] { new AccountBlock("A", snapshot), new AccountBlock("B", null) };

        var states = DisplayModel.BuildBlocks(blocks, Now, new OverlayConfig(), Berlin, Texts.German, s => ReferenceEquals(s, snapshot) ? Now.AddMinutes(30) : null);

        Assert.True(states[0].FiveHour!.RunsOut);
        Assert.False(states[1].HasData);
    }

    [Fact]
    public void FreshSnapshot_ShowsCountdownAndWeekday()
    {
        var state = DisplayModel.Build(
            Snapshot(new UsageWindow(42, Now.AddMinutes(155)), new UsageWindow(14, new DateTimeOffset(2026, 12, 23, 7, 30, 0, TimeSpan.Zero))),
            Now, new OverlayConfig(), Berlin, Texts.German);

        Assert.Equal(new WindowRow("5h", 42, "42 %", "2h 35m", BarLevel.Normal), state.FiveHour);
        Assert.Equal(new WindowRow("7d", 14, "14 %", "Mi 08:30", BarLevel.Normal), state.SevenDay);
        Assert.False(state.Stale);
        Assert.Null(state.AgeText);
    }

    [Theory]
    [InlineData(69.9, BarLevel.Normal)]
    [InlineData(70, BarLevel.Warning)]
    [InlineData(89.9, BarLevel.Warning)]
    [InlineData(90, BarLevel.Critical)]
    [InlineData(100, BarLevel.Critical)]
    public void BarColour_FollowsDefaultThresholds(double percent, BarLevel expected)
    {
        Assert.Equal(expected, DisplayModel.LevelFor(percent, new OverlayConfig()));
    }

    [Fact]
    public void BarColour_FollowsConfiguredThresholds()
    {
        var config = new OverlayConfig { WarningThreshold = 50, CriticalThreshold = 60 };

        Assert.Equal(BarLevel.Warning, DisplayModel.LevelFor(55, config));
        Assert.Equal(BarLevel.Critical, DisplayModel.LevelFor(60, config));
    }

    [Fact]
    public void DataOlderThanTenMinutes_IsStaleWithAge()
    {
        var state = DisplayModel.Build(Snapshot(new UsageWindow(42, Now.AddHours(2)), null, Now.AddMinutes(-14)), Now, new OverlayConfig(), Berlin, Texts.German);

        Assert.True(state.Stale);
        Assert.Equal("vor 14 min", state.AgeText);
    }

    [Fact]
    public void DataExactlyTenMinutesOld_IsNotYetStale()
    {
        var state = DisplayModel.Build(Snapshot(new UsageWindow(42, Now.AddHours(2)), null, Now.AddMinutes(-10)), Now, new OverlayConfig(), Berlin, Texts.German);

        Assert.False(state.Stale);
    }

    [Fact]
    public void PassedReset_HidesOldPercentage()
    {
        var state = DisplayModel.Build(Snapshot(new UsageWindow(95, Now.AddSeconds(-1)), new UsageWindow(30, Now.AddDays(1))), Now, new OverlayConfig(), Berlin, Texts.German);

        Assert.Equal(new WindowRow("5h", null, "–", "zurückgesetzt?", BarLevel.Normal), state.FiveHour);
        Assert.Equal(30, state.SevenDay!.Percent);
    }

    [Fact]
    public void MissingFiveHourWindow_HasNoRow()
    {
        var state = DisplayModel.Build(Snapshot(null, new UsageWindow(30, Now.AddDays(1))), Now, new OverlayConfig(), Berlin, Texts.German);

        Assert.True(state.HasData);
        Assert.Null(state.FiveHour);
        Assert.Equal(30, state.SevenDay!.Percent);
        Assert.Equal("Claude Usage · 7d 30 %", DisplayModel.Tooltip(state));
    }

    [Fact]
    public void ModelLimit_IsARowBelowTheWeek()
    {
        var snapshot = Snapshot(null, new UsageWindow(88, Now.AddDays(1))) with { Scoped = [new ScopedWindow("Fable", 94.9, Now.AddDays(1), Now.AddMinutes(-6))] };

        var state = DisplayModel.Build(snapshot, Now, new OverlayConfig(), Berlin, Texts.German);

        Assert.Equal(["7d", "Fable"], state.Rows.Select(row => row.Label));
        Assert.Equal(new WindowRow("Fable", 94.9, "95 %", "Di 09:25", BarLevel.Critical), state.Rows[1]);
        Assert.Equal("Claude Usage · 7d 88 % · Fable 95 %", DisplayModel.Tooltip(state));
    }

    [Fact]
    public void ModelLimitMuchOlderThanTheSnapshot_IsLeftOut()
    {
        var snapshot = Snapshot(null, new UsageWindow(88, Now.AddDays(1)), Now) with { Scoped = [new ScopedWindow("Fable", 95, Now.AddDays(1), Now.AddMinutes(-11))] };

        Assert.Equal(["7d"], DisplayModel.Build(snapshot, Now, new OverlayConfig(), Berlin, Texts.German).Rows.Select(row => row.Label));
    }

    [Fact]
    public void MissingSevenDayWindow_HasNoBarAndIsNotShownAsZero()
    {
        var state = DisplayModel.Build(Snapshot(new UsageWindow(42, Now.AddHours(2)), null), Now, new OverlayConfig(), Berlin, Texts.German);

        Assert.Equal(new WindowRow("7d", null, "–", "keine Daten", BarLevel.Normal), state.SevenDay);
    }

    [Fact]
    public void InactiveWindow_ShowsPercentWithoutCountdown()
    {
        var state = DisplayModel.Build(Snapshot(new UsageWindow(0, null), new UsageWindow(100, Now.AddHours(3))), Now, new OverlayConfig(), Berlin, Texts.German);

        Assert.Equal(new WindowRow("5h", 0, "0 %", "inaktiv", BarLevel.Normal), state.FiveHour);
        Assert.Equal(BarLevel.Critical, state.SevenDay!.Level);
    }

    [Fact]
    public void Title_IsCarriedIntoStateAndTooltip()
    {
        var snapshot = Snapshot(new UsageWindow(42, Now.AddHours(2)), new UsageWindow(14, Now.AddDays(2)));

        var state = DisplayModel.Build(snapshot, Now, new OverlayConfig(), Berlin, Texts.German, "Ultra");

        Assert.Equal("Ultra", state.Title);
        Assert.Equal("Claude Usage (Ultra) · 5h 42 % · 7d 14 %", DisplayModel.Tooltip(state));
        Assert.Equal("Claude Usage (Team): Warte auf Claude Code", DisplayModel.Tooltip(DisplayModel.Build(null, Now, new OverlayConfig(), Berlin, Texts.German, "Team")));
    }

    [Fact]
    public void BuildBlocks_KeepsOrderAndTitles()
    {
        var snapshot = Snapshot(new UsageWindow(42, Now.AddHours(2)), null);

        var states = DisplayModel.BuildBlocks([new AccountBlock("Team", snapshot), new AccountBlock("Ultra", null)], Now, new OverlayConfig(), Berlin, Texts.German);

        Assert.Equal(["Team", "Ultra"], states.Select(state => state.Title));
        Assert.True(states[0].HasData);
        Assert.False(states[1].HasData);
    }

    [Fact]
    public void Tooltip_StaysWithinWindowsLimit()
    {
        var state = DisplayModel.Build(Snapshot(new UsageWindow(42, Now.AddHours(2)), new UsageWindow(14, Now.AddDays(2))), Now, new OverlayConfig(), Berlin, Texts.German);

        Assert.Equal("Claude Usage · 5h 42 % · 7d 14 %", DisplayModel.Tooltip(state));
        Assert.True(DisplayModel.Tooltip(state).Length <= 63);
    }
}
