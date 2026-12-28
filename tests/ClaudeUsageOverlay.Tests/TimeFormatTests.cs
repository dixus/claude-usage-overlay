using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

public class TimeFormatTests
{
    [Theory]
    [InlineData(155, "2h 35m")]
    [InlineData(154.2, "2h 35m")]
    [InlineData(35, "35m")]
    [InlineData(60, "1h 00m")]
    [InlineData(0.5, "<1m")]
    [InlineData(0, "0m")]
    [InlineData(-3, "0m")]
    [InlineData(3 * 24 * 60 + 4 * 60, "3d 4h")]
    public void Remaining(double minutes, string expected)
    {
        Assert.Equal(expected, TimeFormat.Remaining(TimeSpan.FromMinutes(minutes)));
    }

    [Fact]
    public void WeekdayTime_UsesGermanAbbreviationAndTheGivenZone()
    {
        var berlin = TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");

        // 2026-12-23 07:30 UTC is a Wednesday, 08:30 in Berlin.
        Assert.Equal("Mi 08:30", TimeFormat.WeekdayTime(new DateTimeOffset(2026, 12, 23, 7, 30, 0, TimeSpan.Zero), berlin, Texts.German));
        Assert.Equal("Do 00:30", TimeFormat.WeekdayTime(new DateTimeOffset(2026, 12, 23, 23, 30, 0, TimeSpan.Zero), berlin, Texts.German));
    }

    [Theory]
    [InlineData(14, "vor 14 min")]
    [InlineData(185, "vor 3 h")]
    [InlineData(3000, "vor 2 d")]
    public void Age(double minutes, string expected)
    {
        Assert.Equal(expected, TimeFormat.Age(TimeSpan.FromMinutes(minutes), Texts.German));
    }
}
