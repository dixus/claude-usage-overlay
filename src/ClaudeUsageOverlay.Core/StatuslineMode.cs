namespace ClaudeUsageOverlay.Core;

/// <summary>
/// <c>--statusline [--wrap "&lt;command&gt;"]</c>: called by Claude Code with JSON on stdin.
/// Updates the cache and prints one status line. Never fails: any error still yields a line and exit code 0.
/// </summary>
/// <param name="texts">Called only when a translated text is printed: it reads the config, and most calls do not need it.</param>
public sealed class StatuslineMode(CacheStore cache, IShellRunner shell, TimeProvider clock, string claudeStateFile, Func<Texts> texts)
{
    public const string FallbackLine = "Claude-Usage";

    public int Run(TextReader input, TextWriter output, string? wrapCommand)
    {
        var payload = "";
        UsageSnapshot? snapshot = null;
        try
        {
            payload = input.ReadToEnd();
            snapshot = StatuslineParser.TryParse(payload, clock.GetUtcNow());
            if (snapshot is not null)
            {
                // Which organisation the session is signed in to; unknown only means no per-account copy.
                var account = AccountIdentity.TryRead(claudeStateFile);
                // The payload has no limits per model; keep the last known ones of the same account.
                snapshot = snapshot with { Account = account, Scoped = account is null ? null : cache.TryReadAccount(account.Id)?.Scoped };
                cache.Write(snapshot);
            }
        }
        catch (Exception)
        {
            // Statusline mode must never break Claude Code's status bar.
        }

        string line;
        try
        {
            line = wrapCommand is null
                ? OwnLine(snapshot ?? cache.TryRead(), clock.GetUtcNow(), texts)
                : shell.Run(wrapCommand, payload);
        }
        catch (Exception)
        {
            line = FallbackLine;
        }

        try
        {
            output.Write(line);
            output.Flush();
        }
        catch (Exception)
        {
            // Nothing left to report to.
        }

        return 0;
    }

    /// <summary><c>5h 42% (2h 35m) · 7d 14%</c>; windows whose reset has passed are left out.</summary>
    public static string OwnLine(UsageSnapshot? snapshot, DateTimeOffset now, Func<Texts> texts)
    {
        if (snapshot is null)
        {
            return $"{FallbackLine}: {texts().StatuslineWaiting}";
        }

        var parts = new List<string>(2);
        if (Describe(snapshot.FiveHour, now) is { } fiveHour)
        {
            parts.Add($"5h {fiveHour}");
        }

        if (Describe(snapshot.SevenDay, now) is { } sevenDay)
        {
            parts.Add($"7d {sevenDay}");
        }

        return parts.Count == 0 ? $"{FallbackLine}: {texts().ResetPassed}" : string.Join(" · ", parts);
    }

    private static string? Describe(UsageWindow? window, DateTimeOffset now)
    {
        if (window is null || window.ResetsAt <= now)
        {
            return null;
        }

        var percent = $"{Math.Round(window.UsedPct, MidpointRounding.AwayFromZero):0}%";
        return window.ResetsAt is { } resetsAt ? $"{percent} ({TimeFormat.Remaining(resetsAt - now)})" : percent;
    }
}
