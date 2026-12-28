using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

public class OAuthUsageParserTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 8, 40, 0, TimeSpan.Zero);

    [Fact]
    public void RecordedAnswer_YieldsPreciseUtilizationAndIsoResets()
    {
        var snapshot = OAuthUsageParser.TryParse(Fixtures.Read("oauth-usage.json"), Now);

        Assert.NotNull(snapshot);
        Assert.Equal("oauth", snapshot.Source);
        Assert.Equal(Now, snapshot.FetchedAt);
        Assert.Equal(new UsageWindow(0, null), snapshot.FiveHour);
        Assert.Equal(new UsageWindow(99.6, new DateTimeOffset(2026, 12, 19, 18, 0, 0, TimeSpan.Zero)), snapshot.SevenDay);
    }

    [Fact]
    public void WithoutPreciseField_TheRoundedUtilizationIsUsed()
    {
        var snapshot = OAuthUsageParser.TryParse("{\"seven_day\":{\"utilization\":37,\"resets_at\":\"2026-12-21T10:00:00+02:00\"}}", Now);

        Assert.Null(snapshot!.FiveHour);
        Assert.Equal(new UsageWindow(37, new DateTimeOffset(2026, 12, 21, 8, 0, 0, TimeSpan.Zero)), snapshot.SevenDay);
    }

    [Fact]
    public void UltraAnswer_HasNoFiveHourWindowButAModelLimit()
    {
        var snapshot = OAuthUsageParser.TryParse(Fixtures.Read("oauth-usage-ultra.json"), Now);

        Assert.Null(snapshot!.FiveHour);
        Assert.Equal(87.4, snapshot.SevenDay!.UsedPct);
        Assert.Equal([new ScopedWindow("Fable", 94.9, new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero), Now)], snapshot.Scoped);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("[null, 1, {}]")]
    [InlineData("[{\"kind\":\"weekly_scoped\",\"percent\":5,\"scope\":null}]")]
    [InlineData("[{\"kind\":\"weekly_scoped\",\"percent\":5,\"scope\":{\"model\":{\"display_name\":\"\"}}}]")]
    [InlineData("[{\"kind\":\"weekly_scoped\",\"scope\":{\"model\":{\"display_name\":\"Fable\"}}}]")]
    public void UnusableLimits_DoNotSpoilTheWindows(string limits)
    {
        var snapshot = OAuthUsageParser.TryParse($"{{\"seven_day\":{{\"utilization\":37}},\"limits\":{limits}}}", Now);

        Assert.Equal(37, snapshot!.SevenDay!.UsedPct);
        Assert.Null(snapshot.Scoped);
    }

    [Fact]
    public void ModelLimitWithoutPreciseField_UsesTheRoundedPercent()
    {
        var snapshot = OAuthUsageParser.TryParse("{\"seven_day\":{\"utilization\":37},\"limits\":[{\"kind\":\"weekly_scoped\",\"percent\":95,\"scope\":{\"model\":{\"display_name\":\"Fable\"}}}]}", Now);

        Assert.Equal([new ScopedWindow("Fable", 95, null, Now)], snapshot!.Scoped);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"message\":\"unauthorized\"}")]
    [InlineData("{\"five_hour\":{\"resets_at\":null},\"seven_day\":null}")]
    public void UnusableAnswer_IsNull(string payload)
    {
        Assert.Null(OAuthUsageParser.TryParse(payload, Now));
    }
}

public class OAuthCredentialsTests
{
    [Fact]
    public void ReadsTokenAndMillisecondExpiry_AndRedactsItself()
    {
        using var directories = new TempDirectories();
        File.WriteAllText(directories.Paths.ClaudeCredentialsFile,
            "{\"claudeAiOauth\":{\"accessToken\":\"sk-ant-oat01-ABC\",\"refreshToken\":\"sk-ant-ort01-XYZ\",\"expiresAt\":1797684000000,\"scopes\":[\"user:inference\"]}}");

        var token = OAuthCredentials.TryRead(directories.Paths.ClaudeCredentialsFile);

        Assert.NotNull(token);
        Assert.Equal("sk-ant-oat01-ABC", token.AccessToken);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 12, 40, 0, TimeSpan.Zero), token.ExpiresAt);
        Assert.DoesNotContain("ABC", token.ToString());
        Assert.DoesNotContain("ABC", $"{token}");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{ broken")]
    [InlineData("{\"claudeAiOauth\":{\"accessToken\":\"\"}}")]
    [InlineData("{\"mcpOAuth\":{}}")]
    public void MissingOrUnusableFile_IsNull(string? content)
    {
        using var directories = new TempDirectories();
        if (content is not null)
        {
            File.WriteAllText(directories.Paths.ClaudeCredentialsFile, content);
        }

        Assert.Null(OAuthCredentials.TryRead(directories.Paths.ClaudeCredentialsFile));
    }
}
