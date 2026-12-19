namespace ClaudeUsageOverlay.Core;

/// <summary>
/// Samples of one rate-limit window, to project when it runs out at the current pace. Only the last
/// half hour counts; a reset, a drop in the percentage or an inactive window starts over.
/// </summary>
public sealed class UsageTrend
{
    public static readonly TimeSpan Baseline = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan MinimumSpan = TimeSpan.FromMinutes(10);

    private readonly List<(DateTimeOffset At, double Pct)> samples = [];
    private DateTimeOffset? resetsAt;

    public void Record(DateTimeOffset at, UsageWindow? window)
    {
        if (window?.ResetsAt is not { } reset)
        {
            samples.Clear();
            resetsAt = null;
            return;
        }

        var newWindow = resetsAt is not { } known || (reset - known).Duration() > TimeSpan.FromMinutes(1);
        if (!newWindow && samples.Count > 0 && at <= samples[^1].At)
        {
            return;
        }

        if (newWindow || (samples.Count > 0 && window.UsedPct < samples[^1].Pct))
        {
            samples.Clear();
            resetsAt = reset;
        }

        samples.Add((at, window.UsedPct));
        samples.RemoveAll(sample => at - sample.At > Baseline);
    }

    /// <summary>When the window reaches 100 % at the pace of the recorded samples; null without enough data or while nothing is used.</summary>
    public DateTimeOffset? ExhaustsAt()
    {
        if (samples.Count < 2)
        {
            return null;
        }

        var first = samples[0];
        var last = samples[^1];
        var span = last.At - first.At;
        if (span < MinimumSpan)
        {
            return null;
        }

        var perMinute = (last.Pct - first.Pct) / span.TotalMinutes;
        if (perMinute <= 0)
        {
            return null;
        }

        return last.At + TimeSpan.FromMinutes((100 - last.Pct) / perMinute);
    }
}
