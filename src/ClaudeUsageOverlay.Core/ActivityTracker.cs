using System.Diagnostics;
using System.Text.Json;

namespace ClaudeUsageOverlay.Core;

/// <summary>The highest number of agents seen at one moment within a bucket.</summary>
public sealed record ActivityPeak(DateTimeOffset Start, int Sessions, int Subagents)
{
    internal int Total => Sessions + Subagents;
}

public sealed record ActivityState(IReadOnlyList<ActiveSession> Active, IReadOnlyList<ActivityPeak> Peaks);

/// <summary>Polls the <see cref="AgentMonitor"/> and keeps the peaks of the last hours, also across restarts (<c>activity.json</c>).</summary>
public sealed class ActivityTracker(AppPaths paths, ActivityLog log, TimeProvider clock, Func<int, DateTimeOffset?> processStart)
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan Bucket = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan Span = TimeSpan.FromHours(3);

    private readonly AgentMonitor monitor = new(paths, clock, processStart);
    private List<ActivityPeak>? peaks;
    private DateTimeOffset? lastPoll;
    private int polling;
    private volatile ActivityState? state;

    /// <summary>Null until the first poll has finished.</summary>
    public ActivityState? State => state;

    public static DateTimeOffset BucketStart(DateTimeOffset moment) =>
        new(moment.UtcTicks - moment.UtcTicks % Bucket.Ticks, TimeSpan.Zero);

    /// <summary>The real lookup for <see cref="AgentMonitor"/>.</summary>
    public static DateTimeOffset? ProcessStart(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return process.StartTime;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>Polls on the thread pool when the last poll is old enough and none is running.</summary>
    public async Task PollIfDueAsync()
    {
        if (Interlocked.Exchange(ref polling, 1) == 1)
        {
            return;
        }

        try
        {
            if (lastPoll is { } last && clock.GetUtcNow() - last < Interval)
            {
                return;
            }

            lastPoll = clock.GetUtcNow();
            await Task.Run(Poll).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Write(ActivityLog.Source.Activity, "poll-failed");
        }
        finally
        {
            Volatile.Write(ref polling, 0);
        }
    }

    private void Poll()
    {
        var active = monitor.Read();
        var start = BucketStart(clock.GetUtcNow());
        var now = new ActivityPeak(start, active.Count(session => session.Busy), active.Sum(session => session.Subagents));

        peaks ??= Load();
        var index = peaks.FindIndex(peak => peak.Start == start);
        var changed = index < 0 || now.Total > peaks[index].Total;
        if (index < 0)
        {
            peaks.RemoveAll(peak => peak.Start <= start - Span);
            peaks.Add(now);
        }
        else if (changed)
        {
            peaks[index] = now;
        }

        state = new ActivityState(active, peaks.ToArray());
        if (changed)
        {
            AtomicFile.WriteAllBytes(paths.ActivityFile, JsonSerializer.SerializeToUtf8Bytes(peaks, ActivityJsonContext.Default.ListActivityPeak));
        }
    }

    private List<ActivityPeak> Load()
    {
        try
        {
            return AtomicFile.TryReadAllBytes(paths.ActivityFile) is { } content
                ? JsonSerializer.Deserialize(content, ActivityJsonContext.Default.ListActivityPeak) ?? []
                : [];
        }
        catch (JsonException)
        {
            // Three hours of chart are not worth a repair.
            return [];
        }
    }
}
