using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

public class StatuslineParserTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 8, 40, 0, TimeSpan.Zero);

    [Fact]
    public void RecordedPayloadWithRateLimits_YieldsBothWindowsWithEpochSecondsConverted()
    {
        var snapshot = StatuslineParser.TryParse(Fixtures.Read("statusline-with-rate-limits.json"), Now);

        Assert.NotNull(snapshot);
        Assert.Equal("statusline", snapshot.Source);
        Assert.Equal(Now, snapshot.FetchedAt);
        Assert.Equal(42, snapshot.FiveHour!.UsedPct);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 12, 40, 0, TimeSpan.Zero), snapshot.FiveHour.ResetsAt);
        Assert.Equal(14.5, snapshot.SevenDay!.UsedPct);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 18, 0, 0, TimeSpan.Zero), snapshot.SevenDay.ResetsAt);
    }

    [Fact]
    public void RecordedPayloadWithoutRateLimits_MeansNoData()
    {
        Assert.Null(StatuslineParser.TryParse(Fixtures.Read("statusline-without-rate-limits.json"), Now));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("{\"rate_limits\": null}")]
    [InlineData("{\"rate_limits\": {}}")]
    [InlineData("{\"rate_limits\": {\"five_hour\": {\"resets_at\": 1797684000}}}")]
    public void UnusablePayload_MeansNoData(string payload)
    {
        Assert.Null(StatuslineParser.TryParse(payload, Now));
    }

    [Fact]
    public void MissingWindow_IsNullNotZero()
    {
        var snapshot = StatuslineParser.TryParse("{\"rate_limits\":{\"seven_day\":{\"used_percentage\":3,\"resets_at\":1797703200}}}", Now);

        Assert.NotNull(snapshot);
        Assert.Null(snapshot.FiveHour);
        Assert.Equal(3, snapshot.SevenDay!.UsedPct);
    }

    [Fact]
    public void IsoStringAndMillisecondTimestamps_AreAccepted()
    {
        var snapshot = StatuslineParser.TryParse(
            "{\"rate_limits\":{\"five_hour\":{\"used_percentage\":\"7.5\",\"resets_at\":\"2026-12-19T11:00:00+01:00\"},"
            + "\"seven_day\":{\"used_percentage\":1,\"resets_at\":1797703200000}}}", Now);

        Assert.Equal(7.5, snapshot!.FiveHour!.UsedPct);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero), snapshot.FiveHour.ResetsAt);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 18, 0, 0, TimeSpan.Zero), snapshot.SevenDay!.ResetsAt);
    }

    [Fact]
    public void WindowWithoutReset_IsKeptAsInactiveWindow()
    {
        var snapshot = StatuslineParser.TryParse("{\"rate_limits\":{\"five_hour\":{\"used_percentage\":0,\"resets_at\":null}}}", Now);

        Assert.Equal(0, snapshot!.FiveHour!.UsedPct);
        Assert.Null(snapshot.FiveHour.ResetsAt);
    }

    [Fact]
    public void PercentOutsideRange_IsClamped()
    {
        var snapshot = StatuslineParser.TryParse("{\"rate_limits\":{\"five_hour\":{\"used_percentage\":130},\"seven_day\":{\"used_percentage\":-4}}}", Now);

        Assert.Equal(100, snapshot!.FiveHour!.UsedPct);
        Assert.Equal(0, snapshot.SevenDay!.UsedPct);
    }
}
