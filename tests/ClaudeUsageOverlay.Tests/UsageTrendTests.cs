using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

public class UsageTrendTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Reset = Start.AddHours(3);

    private static UsageTrend Trend(params (int Minute, double Pct)[] samples)
    {
        var trend = new UsageTrend();
        foreach (var (minute, pct) in samples)
        {
            trend.Record(Start.AddMinutes(minute), new UsageWindow(pct, Reset));
        }

        return trend;
    }

    [Fact]
    public void LinearPace_ProjectsWhenTheWindowIsUsedUp()
    {
        var trend = Trend((0, 40), (15, 55));

        Assert.Equal(Start.AddMinutes(15 + 45), trend.ExhaustsAt());
    }

    [Fact]
    public void FewerThanTenMinutes_NoProjection()
    {
        Assert.Null(Trend((0, 40), (5, 55)).ExhaustsAt());
        Assert.Null(Trend((0, 40)).ExhaustsAt());
    }

    [Fact]
    public void NothingUsed_NoProjection()
    {
        Assert.Null(Trend((0, 40), (15, 40)).ExhaustsAt());
    }

    [Fact]
    public void OnlyTheLastHalfHourCounts()
    {
        // A slow first hour must not dilute the pace of the last 15 minutes.
        var trend = Trend((0, 40), (10, 41), (40, 60), (55, 75));

        Assert.Equal(Start.AddMinutes(55 + 25), trend.ExhaustsAt());
    }

    [Fact]
    public void NewResetMoment_StartsOver()
    {
        var trend = Trend((0, 40), (15, 55));
        trend.Record(Start.AddMinutes(30), new UsageWindow(3, Reset.AddHours(5)));

        Assert.Null(trend.ExhaustsAt());
    }

    [Fact]
    public void ResetMomentWithinAMinute_IsTheSameWindow()
    {
        var trend = Trend((0, 40));
        trend.Record(Start.AddMinutes(15), new UsageWindow(55, Reset.AddSeconds(20)));

        Assert.NotNull(trend.ExhaustsAt());
    }

    [Fact]
    public void PercentageDrop_StartsOver()
    {
        var trend = Trend((0, 40), (15, 55), (30, 10));

        Assert.Null(trend.ExhaustsAt());
    }

    [Fact]
    public void InactiveWindow_ClearsSamples()
    {
        var trend = Trend((0, 40), (15, 55));
        trend.Record(Start.AddMinutes(20), new UsageWindow(0, null));

        Assert.Null(trend.ExhaustsAt());
    }

    [Fact]
    public void RepeatedOrOlderSnapshot_IsIgnored()
    {
        var trend = Trend((0, 40), (15, 55), (15, 55), (12, 50));

        Assert.Equal(Start.AddMinutes(60), trend.ExhaustsAt());
    }
}
