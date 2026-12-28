using System.Text.Json;
using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

public sealed class ActivityTests : IDisposable
{
    private const string SessionId = "11111111-2222-3333-4444-555555555555";
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 12, 1, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Started = Now.AddHours(-1);

    private readonly TempDirectories directories = new();
    private readonly FixedClock clock = new(Now);
    private readonly Dictionary<int, DateTimeOffset> processes = new() { [1] = Started, [2] = Started };

    public void Dispose() => directories.Dispose();

    [Fact]
    public void Lists_busy_sessions_only()
    {
        Session(1, "busy", @"D:\Repos\alpha");
        Session(2, "idle", @"D:\Repos\beta", Guid.NewGuid().ToString());

        var active = Assert.Single(Monitor().Read());

        Assert.Equal(("alpha", true, 0), (active.Project, active.Busy, active.Subagents));
    }

    [Fact]
    public void Files_of_ended_or_replaced_processes_do_not_count()
    {
        Session(1, "busy", @"D:\a");
        Session(2, "busy", @"D:\b");
        processes.Remove(1);
        processes[2] = Started.AddMinutes(5);

        Assert.Empty(Monitor().Read());
    }

    [Fact]
    public void Counts_unfinished_subagents_of_the_current_run()
    {
        Session(1, "busy", @"D:\a");
        Subagent("running", finished: false, Now.AddMinutes(-10));
        Subagent("nested/deeper", finished: false, Now.AddMinutes(-1));
        Subagent("done", finished: true, Now.AddMinutes(-1));
        Subagent("before-restart", finished: false, Started.AddMinutes(-5));
        Subagent("aborted", finished: false, Now.AddMinutes(-45));

        Assert.Equal(2, Assert.Single(Monitor().Read()).Subagents);
    }

    [Fact]
    public void An_idle_session_with_background_subagents_is_listed_but_not_busy()
    {
        Session(1, "idle", @"D:\a");
        Subagent("running", finished: false, Now);

        var active = Assert.Single(Monitor().Read());

        Assert.False(active.Busy);
        Assert.Equal(1, active.Subagents);
    }

    [Fact]
    public void Broken_session_files_and_unsafe_ids_are_tolerated()
    {
        Session(1, "busy", @"D:\a", @"..\..\elsewhere");
        File.WriteAllText(Path.Combine(directories.Paths.ClaudeSessionsDirectory, "9.json"), "{ broken");

        Assert.Equal(0, Assert.Single(Monitor().Read()).Subagents);
    }

    [Fact]
    public void Without_a_sessions_directory_nothing_is_running() => Assert.Empty(Monitor().Read());

    [Fact]
    public async Task Keeps_the_peak_of_each_bucket_across_restarts()
    {
        var tracker = Tracker();
        Session(1, "busy", @"D:\a");
        Session(2, "busy", @"D:\b", Guid.NewGuid().ToString());
        await tracker.PollIfDueAsync();
        Session(2, "idle", @"D:\b", Guid.NewGuid().ToString());
        clock.Now += ActivityTracker.Interval;
        await tracker.PollIfDueAsync();
        Assert.Single(tracker.State!.Active);

        tracker = Tracker();
        clock.Now += ActivityTracker.Bucket;
        await tracker.PollIfDueAsync();

        Assert.Equal([2, 1], tracker.State!.Peaks.Select(peak => peak.Sessions));
    }

    [Fact]
    public async Task Forgets_peaks_older_than_the_chart()
    {
        var tracker = Tracker();
        await tracker.PollIfDueAsync();
        clock.Now += ActivityTracker.Span;
        await tracker.PollIfDueAsync();

        Assert.Single(tracker.State!.Peaks);
    }

    [Fact]
    public void Display_shows_counts_bars_and_projects()
    {
        var start = ActivityTracker.BucketStart(Now);
        var display = ActivityDisplay.Build(
            new ActivityState(
                [new ActiveSession("alpha", true, Now.AddMinutes(-21), 4), new ActiveSession("beta", false, null, 1)],
                [new ActivityPeak(start.AddMinutes(-10), 3, 6), new ActivityPeak(start, 1, 5)]),
            Now,
            TimeZoneInfo.Utc, Texts.German);

        Assert.Equal(("1 Sitzung", "5 Subagents", "3 h max 9", 9), (display.Sessions, display.Subagents, display.Peak, display.Scale));
        Assert.Equal(["alpha · seit 21m · 4 Subagents", "beta · 1 Subagent"], display.Details);
        Assert.Equal(36, display.Bars.Count);
        Assert.Equal("12:00–12:05: 1 Sitzung, 5 Subagents (Spitze)", display.Bars[^1].Describe(Texts.German));
        Assert.Equal("11:55–12:00: nicht aufgezeichnet", display.Bars[^2].Describe(Texts.German));
    }

    [Fact]
    public void Display_works_before_the_first_poll()
    {
        var display = ActivityDisplay.Build(null, Now, TimeZoneInfo.Utc, Texts.German);

        Assert.Equal("0 Sitzungen", display.Sessions);
        Assert.Equal(4, display.Scale);
    }

    private DateTimeOffset? ProcessStart(int id) => processes.TryGetValue(id, out var start) ? start : null;

    private AgentMonitor Monitor() => new(directories.Paths, clock, ProcessStart);

    private ActivityTracker Tracker() => new(directories.Paths, new ActivityLog(directories.Paths.LogFile, clock), clock, ProcessStart);

    private void Session(int pid, string status, string cwd, string sessionId = SessionId)
    {
        Directory.CreateDirectory(directories.Paths.ClaudeSessionsDirectory);
        File.WriteAllText(Path.Combine(directories.Paths.ClaudeSessionsDirectory, $"{pid}.json"), JsonSerializer.Serialize(new
        {
            pid,
            sessionId,
            cwd,
            status,
            startedAt = Started.ToUnixTimeMilliseconds(),
            statusUpdatedAt = Now.ToUnixTimeMilliseconds(),
            procStart = Started.ToFileTime().ToString(),
        }));
    }

    private void Subagent(string name, bool finished, DateTimeOffset lastWrite)
    {
        var meta = Path.Combine(directories.Paths.ClaudeProjectsDirectory, "p", SessionId, "subagents", $"agent-{name.Replace('/', '-')}", "x", $"{Path.GetFileName(name)}.meta.json");
        Directory.CreateDirectory(Path.GetDirectoryName(meta)!);
        File.WriteAllText(meta, finished ? "{\"finished\":true}" : "{}");
        File.SetLastWriteTimeUtc(meta, lastWrite.UtcDateTime);
    }
}
