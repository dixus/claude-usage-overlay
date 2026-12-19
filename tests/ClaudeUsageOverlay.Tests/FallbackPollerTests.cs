using System.Net;
using System.Text;
using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

public class FallbackPollerTests
{
    private const string Token = "sk-ant-oat01-TESTTOKEN-0123456789abcdef";
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 8, 40, 0, TimeSpan.Zero);

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(string Url, string? Authorization, string? Beta)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var beta = request.Headers.TryGetValues("anthropic-beta", out var values) ? string.Join(",", values) : null;
            Requests.Add((request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), beta));
            return Task.FromResult(respond(request));
        }
    }

    /// <summary>A poller over temp directories, a fixed clock and a fake endpoint.</summary>
    private sealed class Harness : IDisposable
    {
        public Harness(Func<HttpRequestMessage, HttpResponseMessage> respond, bool withCredentials = true, DateTimeOffset? expiresAt = null)
        {
            Handler = new FakeHandler(respond);
            Cache = new CacheStore(Directories.Paths.CacheFile);
            if (withCredentials)
            {
                File.WriteAllText(Directories.Paths.ClaudeCredentialsFile, Credentials(expiresAt ?? Now.AddDays(7)));
            }

            ClaudeState.Write(Directories.Paths, plan: "Ultra");
            Poller = new FallbackPoller(Cache, Directories.Paths, new ActivityLog(Directories.Paths.LogFile, Clock), Clock, Handler);
        }

        public TempDirectories Directories { get; } = new();
        public FixedClock Clock { get; } = new(Now);
        public FakeHandler Handler { get; }
        public CacheStore Cache { get; }
        public FallbackPoller Poller { get; }
        public string Log => File.Exists(Directories.Paths.LogFile) ? File.ReadAllText(Directories.Paths.LogFile) : "";

        public Task PollAt(TimeSpan offset, DateTimeOffset? cacheFetchedAt = null)
        {
            Clock.Now = Now + offset;
            return Poller.PollIfDueAsync(cacheFetchedAt);
        }

        public void Dispose()
        {
            Poller.Dispose();
            Directories.Dispose();
        }
    }

    private static string Credentials(DateTimeOffset expiresAt) =>
        $"{{\"claudeAiOauth\":{{\"accessToken\":\"{Token}\",\"refreshToken\":\"sk-ant-ort01-REFRESH\",\"expiresAt\":{expiresAt.ToUnixTimeMilliseconds()},\"scopes\":[\"user:inference\"],\"subscriptionType\":\"max\"}}}}";

    private static HttpResponseMessage Answer(HttpStatusCode status, string body = "{}") =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Recorded(HttpRequestMessage _) => Answer(HttpStatusCode.OK, Fixtures.Read("oauth-usage.json"));

    [Fact]
    public async Task StaleCache_IsRefreshedFromTheEndpointWithTokenAndBetaHeader()
    {
        using var harness = new Harness(Recorded);
        harness.Cache.Write(new UsageSnapshot(1, "statusline", Now.AddMinutes(-6), new UsageWindow(42, Now.AddHours(1)), null));

        await harness.PollAt(TimeSpan.Zero, cacheFetchedAt: Now.AddMinutes(-6));

        var request = Assert.Single(harness.Handler.Requests);
        Assert.Equal(FallbackPoller.EndpointUrl, request.Url);
        Assert.Equal($"Bearer {Token}", request.Authorization);
        Assert.Equal("oauth-2025-04-20", request.Beta);
        var snapshot = harness.Cache.TryRead();
        Assert.Equal("oauth", snapshot!.Source);
        Assert.Equal(Now, snapshot.FetchedAt);
        Assert.Equal(99.6, snapshot.SevenDay!.UsedPct);
        Assert.Equal(ClaudeState.OrganizationId, snapshot.Account!.Id);
        Assert.Equal(snapshot, Assert.Single(harness.Cache.ReadAccounts()));
        Assert.Contains(" oauth 200\n", harness.Log);
    }

    [Fact]
    public async Task FreshCache_DoesNotContactTheEndpoint()
    {
        using var harness = new Harness(Recorded);

        await harness.PollAt(TimeSpan.Zero, cacheFetchedAt: Now.AddMinutes(-4));
        await harness.PollAt(TimeSpan.FromMinutes(1), cacheFetchedAt: Now.AddMinutes(-3));

        Assert.Empty(harness.Handler.Requests);
        Assert.Equal("", harness.Log);
    }

    [Fact]
    public async Task AfterASuccess_TheNextCallWaitsFiveMinutes()
    {
        using var harness = new Harness(Recorded);

        await harness.PollAt(TimeSpan.Zero);
        await harness.PollAt(TimeSpan.FromMinutes(2));
        await harness.PollAt(TimeSpan.FromMinutes(4.99));
        Assert.Single(harness.Handler.Requests);

        await harness.PollAt(TimeSpan.FromMinutes(5));
        Assert.Equal(2, harness.Handler.Requests.Count);
    }

    [Fact]
    public async Task RateLimitAndServerErrors_BackOffExponentiallyUpToThirtyMinutes()
    {
        var statuses = new Queue<HttpStatusCode>([HttpStatusCode.TooManyRequests, HttpStatusCode.InternalServerError, HttpStatusCode.BadGateway, HttpStatusCode.ServiceUnavailable, HttpStatusCode.TooManyRequests, HttpStatusCode.OK]);
        using var harness = new Harness(_ => statuses.Peek() == HttpStatusCode.OK ? Recorded(null!) : Answer(statuses.Dequeue()));

        // Attempts at 0, 5, 15, 35, 65 and 95 minutes: waits of 5, 10, 20, 30 and 30 minutes.
        foreach (var (minutes, expectedRequests) in new[] { (0, 1), (4.99, 1), (5, 2), (14.99, 2), (15, 3), (34.99, 3), (35, 4), (64.99, 4), (65, 5), (94.99, 5), (95, 6) })
        {
            await harness.PollAt(TimeSpan.FromMinutes(minutes));
            Assert.Equal(expectedRequests, harness.Handler.Requests.Count);
        }

        // The success resets the back-off to the normal pace.
        await harness.PollAt(TimeSpan.FromMinutes(100));
        Assert.Equal(7, harness.Handler.Requests.Count);
        Assert.False(harness.Poller.Disabled);
        Assert.Contains(" oauth 429\n", harness.Log);
        Assert.Contains(" oauth 502\n", harness.Log);
    }

    [Fact]
    public async Task UnauthorizedAnswer_IsRetriedAtTheNormalPaceWithoutGrowingBackoff()
    {
        using var harness = new Harness(_ => Answer(HttpStatusCode.Unauthorized));

        await harness.PollAt(TimeSpan.Zero);
        await harness.PollAt(TimeSpan.FromMinutes(5));
        await harness.PollAt(TimeSpan.FromMinutes(10));

        Assert.Equal(3, harness.Handler.Requests.Count);
        Assert.False(harness.Poller.Disabled);
    }

    [Fact]
    public async Task UnparseableAnswer_DisablesTheFallbackSilentlyUntilReset()
    {
        using var harness = new Harness(_ => Answer(HttpStatusCode.OK, "{\"totally\":\"different\"}"));

        await harness.PollAt(TimeSpan.Zero);
        await harness.PollAt(TimeSpan.FromHours(2));

        Assert.Single(harness.Handler.Requests);
        Assert.True(harness.Poller.Disabled);
        Assert.Null(harness.Cache.TryRead());
        Assert.Contains(" oauth disabled-parse-error\n", harness.Log);

        harness.Poller.Reset();
        await harness.PollAt(TimeSpan.FromHours(3));
        Assert.Equal(2, harness.Handler.Requests.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task RedirectOrUnknownStatus_DisablesTheFallback(HttpStatusCode status)
    {
        using var harness = new Harness(_ => Answer(status));

        await harness.PollAt(TimeSpan.Zero);
        await harness.PollAt(TimeSpan.FromHours(1));

        Assert.Single(harness.Handler.Requests);
        Assert.True(harness.Poller.Disabled);
    }

    [Fact]
    public async Task ExpiredToken_IsNeitherUsedNorRefreshed()
    {
        using var harness = new Harness(Recorded, expiresAt: Now.AddMinutes(-1));
        var credentialsBefore = File.ReadAllBytes(harness.Directories.Paths.ClaudeCredentialsFile);

        await harness.PollAt(TimeSpan.Zero);
        await harness.PollAt(TimeSpan.FromMinutes(5));

        Assert.Empty(harness.Handler.Requests);
        Assert.Equal(credentialsBefore, File.ReadAllBytes(harness.Directories.Paths.ClaudeCredentialsFile));
        Assert.Equal(2, harness.Log.Split("token-expired").Length - 1);
    }

    [Fact]
    public async Task MissingCredentials_MakeNoRequest()
    {
        using var harness = new Harness(Recorded, withCredentials: false);

        await harness.PollAt(TimeSpan.Zero);

        Assert.Empty(harness.Handler.Requests);
        Assert.Contains(" oauth no-token\n", harness.Log);
    }

    [Fact]
    public async Task NetworkFailure_IsLoggedWithoutDetailsAndBackedOff()
    {
        using var harness = new Harness(_ => throw new HttpRequestException("connection refused by proxy 10.0.0.1"));

        await harness.PollAt(TimeSpan.Zero);
        await harness.PollAt(TimeSpan.FromMinutes(4.99));
        await harness.PollAt(TimeSpan.FromMinutes(5));

        Assert.Equal(2, harness.Handler.Requests.Count);
        Assert.Contains(" oauth network-error\n", harness.Log);
        Assert.DoesNotContain("10.0.0.1", harness.Log);
    }

    [Fact]
    public async Task TokenNeverAppearsInAnyFileTheProgramWrites()
    {
        using var harness = new Harness(Recorded);
        await harness.PollAt(TimeSpan.Zero);
        new OverlayConfig { FallbackEnabled = true }.Save(harness.Directories.Paths.ConfigFile);

        var written = Directory.GetFiles(harness.Directories.Paths.DataDirectory, "*", SearchOption.AllDirectories);
        Assert.Contains(harness.Directories.Paths.CacheFile, written);
        Assert.Contains(harness.Directories.Paths.LogFile, written);
        Assert.Contains(harness.Directories.Paths.ConfigFile, written);
        foreach (var file in written)
        {
            var content = File.ReadAllText(file);
            Assert.DoesNotContain(Token, content);
            Assert.DoesNotContain("Bearer", content);
            Assert.DoesNotContain("TESTTOKEN", content);
        }
    }
}
