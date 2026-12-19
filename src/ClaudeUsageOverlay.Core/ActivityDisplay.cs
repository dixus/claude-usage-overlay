namespace ClaudeUsageOverlay.Core;

/// <summary>One bar of the chart; null numbers mean the overlay was not recording.</summary>
public sealed record ActivityBar(string TimeRange, int? Sessions, int? Subagents)
{
    public string Description => Sessions is null ? $"{TimeRange}: nicht aufgezeichnet"
        : $"{TimeRange}: {ActivityDisplay.SessionCount(Sessions.Value)}, {ActivityDisplay.SubagentCount(Subagents!.Value)} (Spitze)";
}

/// <summary>The activity line, its chart and its tooltip, without any UI types.</summary>
public sealed record ActivityDisplay(string Sessions, string Subagents, string Peak, int Scale, IReadOnlyList<ActivityBar> Bars, IReadOnlyList<string> Details)
{
    /// <summary>A single agent must not fill the whole height.</summary>
    private const int MinimumScale = 4;

    public static ActivityDisplay Build(ActivityState? state, DateTimeOffset now, TimeZoneInfo timeZone)
    {
        var active = state?.Active ?? [];
        var peaks = (state?.Peaks ?? []).ToDictionary(peak => peak.Start);
        var count = (int)(ActivityTracker.Span / ActivityTracker.Bucket);
        var current = ActivityTracker.BucketStart(now);
        var bars = new List<ActivityBar>(count);
        var highest = 0;
        for (var index = count - 1; index >= 0; index--)
        {
            var start = current - index * ActivityTracker.Bucket;
            var peak = peaks.GetValueOrDefault(start);
            highest = Math.Max(highest, peak?.Total ?? 0);
            bars.Add(new ActivityBar($"{Clock(start)}–{Clock(start + ActivityTracker.Bucket)}", peak?.Sessions, peak?.Subagents));
        }

        return new ActivityDisplay(
            SessionCount(active.Count(session => session.Busy)),
            SubagentCount(active.Sum(session => session.Subagents)),
            $"3 h max {highest}",
            Math.Max(MinimumScale, highest),
            bars,
            active.Count == 0 ? ["Gerade arbeitet keine Sitzung."] : active.Select(session => Describe(session, now)).ToList());

        string Clock(DateTimeOffset moment) => $"{TimeZoneInfo.ConvertTime(moment, timeZone):HH\\:mm}";
    }

    internal static string SessionCount(int count) => count == 1 ? "1 Sitzung" : $"{count} Sitzungen";

    internal static string SubagentCount(int count) => count == 1 ? "1 Subagent" : $"{count} Subagents";

    private static string Describe(ActiveSession session, DateTimeOffset now)
    {
        var text = session.Project;
        if (session.Since is { } since)
        {
            text += $" · seit {TimeFormat.Remaining(now - since)}";
        }

        return session.Subagents > 0 ? $"{text} · {SubagentCount(session.Subagents)}" : text;
    }
}
