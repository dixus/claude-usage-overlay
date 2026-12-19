using System.Globalization;
using System.Net.Http.Headers;

namespace ClaudeUsageOverlay.Core;

/// <summary>
/// Asks the unofficial usage endpoint when the cache is stale, under the spec's rules: the token is
/// read right before the request and dropped afterwards, only one host is ever contacted, there is
/// at most one call per 5 minutes with exponential back-off to 30 minutes on 429/5xx, the poller
/// disables itself when the answer no longer parses or the endpoint answers unexpectedly, and the
/// token is never refreshed. The log receives nothing but status codes and fixed event names.
/// </summary>
public sealed class FallbackPoller(CacheStore cache, AppPaths paths, ActivityLog log, TimeProvider clock, HttpMessageHandler handler) : IDisposable
{
    public const string EndpointUrl = "https://api.anthropic.com/api/oauth/usage";
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan MaximumBackoff = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    private readonly Lock gate = new();
    private HttpClient? client;
    private DateTimeOffset nextAttempt = DateTimeOffset.MinValue;
    private int failures;
    private bool inFlight;

    /// <summary>Set after an unparseable answer or an unexpected status; <see cref="Reset"/> clears it.</summary>
    public bool Disabled { get; private set; }

    /// <summary>No redirects: a redirect could carry the token to another host.</summary>
    public static HttpMessageHandler DefaultHandler() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };

    /// <summary>Fetches when the cache is older than 5 minutes and no wait is pending; otherwise returns at once.</summary>
    public async Task PollIfDueAsync(DateTimeOffset? cacheFetchedAt)
    {
        var now = clock.GetUtcNow();
        lock (gate)
        {
            var cacheFresh = cacheFetchedAt is { } fetched && now - fetched < MinimumInterval;
            if (Disabled || inFlight || now < nextAttempt || cacheFresh)
            {
                return;
            }

            inFlight = true;
        }

        try
        {
            await FetchAsync(now).ConfigureAwait(false);
        }
        finally
        {
            lock (gate)
            {
                inFlight = false;
            }
        }
    }

    /// <summary>Clears the disabled state and the back-off, e.g. when the user switches the fallback on again.</summary>
    public void Reset()
    {
        lock (gate)
        {
            Disabled = false;
            failures = 0;
            nextAttempt = DateTimeOffset.MinValue;
        }
    }

    public void Dispose()
    {
        if (client is null)
        {
            handler.Dispose();
        }
        else
        {
            client.Dispose();
        }
    }

    private async Task FetchAsync(DateTimeOffset now)
    {
        var token = OAuthCredentials.TryRead(paths.ClaudeCredentialsFile);
        if (token is null)
        {
            Schedule(now, MinimumInterval);
            log.Write(ActivityLog.Source.OAuth, "no-token");
            return;
        }

        if (token.IsExpired(now))
        {
            // Never refresh it ourselves: that could invalidate Claude Code's login. Claude Code will.
            Schedule(now, MinimumInterval);
            log.Write(ActivityLog.Source.OAuth, "token-expired");
            return;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, EndpointUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
            request.Headers.TryAddWithoutValidation("anthropic-beta", "oauth-2025-04-20");
            using var response = await Client.SendAsync(request).ConfigureAwait(false);
            var status = (int)response.StatusCode;
            log.Write(ActivityLog.Source.OAuth, status.ToString(CultureInfo.InvariantCulture));

            if (response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (OAuthUsageParser.TryParse(body, clock.GetUtcNow()) is not { } snapshot)
                {
                    Disable("disabled-parse-error");
                    return;
                }

                cache.Write(snapshot with { Account = AccountIdentity.TryRead(paths.ClaudeStateFile) });
                lock (gate)
                {
                    failures = 0;
                    nextAttempt = now + MinimumInterval;
                }

                return;
            }

            switch (status)
            {
                case 429 or >= 500:
                    BackOff(now);
                    break;
                case 401 or 403:
                    // Claude Code may replace the token in the meantime; try again at the normal pace.
                    Schedule(now, MinimumInterval);
                    break;
                default:
                    // A redirect or a 404 means the endpoint is no longer what we know.
                    Disable("disabled-unexpected-status");
                    break;
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException)
        {
            log.Write(ActivityLog.Source.OAuth, "network-error");
            BackOff(now);
        }
    }

    private HttpClient Client => client ??= new HttpClient(handler) { Timeout = RequestTimeout };

    private void Schedule(DateTimeOffset now, TimeSpan delay)
    {
        lock (gate)
        {
            nextAttempt = now + delay;
        }
    }

    /// <summary>5, 10, 20, then 30 minutes.</summary>
    private void BackOff(DateTimeOffset now)
    {
        lock (gate)
        {
            failures++;
            var delay = TimeSpan.FromTicks(Math.Min(MinimumInterval.Ticks << Math.Min(failures - 1, 8), MaximumBackoff.Ticks));
            nextAttempt = now + delay;
        }
    }

    private void Disable(string reason)
    {
        lock (gate)
        {
            Disabled = true;
        }

        log.Write(ActivityLog.Source.OAuth, reason);
    }
}
