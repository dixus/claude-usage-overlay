namespace ClaudeUsageOverlay.Core;

public enum BarLevel
{
    Normal,
    Warning,
    Critical,
}

/// <summary>One overlay line. <see cref="Percent"/> is null when no bar may be drawn (no data, reset passed).</summary>
public sealed record WindowRow(string Label, double? Percent, string PercentText, string Detail, BarLevel Level);

/// <summary>Everything the overlay draws, computed without any UI types so it can be tested.</summary>
public sealed record OverlayState(string? Message, WindowRow? FiveHour, WindowRow? SevenDay, bool Stale, string? AgeText)
{
    public bool HasData => Message is null;
}

public static class DisplayModel
{
    public const string WaitingMessage = "Warte auf Claude Code";
    public const string ResetPassed = "zurückgesetzt?";

    public static OverlayState Build(UsageSnapshot? snapshot, DateTimeOffset now, OverlayConfig config, TimeZoneInfo timeZone)
    {
        if (snapshot is null || (snapshot.FiveHour is null && snapshot.SevenDay is null))
        {
            return new OverlayState(WaitingMessage, null, null, false, null);
        }

        var age = now - snapshot.FetchedAt;
        var stale = age > TimeSpan.FromMinutes(config.StaleAfterMinutes);
        return new OverlayState(
            Message: null,
            FiveHour: Row("5h", snapshot.FiveHour, now, config, resetsAt => TimeFormat.Remaining(resetsAt - now)),
            SevenDay: Row("7d", snapshot.SevenDay, now, config, resetsAt => TimeFormat.WeekdayTime(resetsAt, timeZone)),
            Stale: stale,
            AgeText: stale ? TimeFormat.Age(age) : null);
    }

    public static BarLevel LevelFor(double percent, OverlayConfig config) =>
        percent >= config.CriticalThreshold ? BarLevel.Critical
        : percent >= config.WarningThreshold ? BarLevel.Warning
        : BarLevel.Normal;

    /// <summary>Short text for the tray tooltip (Windows allows at most 63 characters).</summary>
    public static string Tooltip(OverlayState state)
    {
        if (!state.HasData)
        {
            return $"Claude Usage: {state.Message}";
        }

        var text = $"Claude Usage · 5h {state.FiveHour?.PercentText ?? "–"} · 7d {state.SevenDay?.PercentText ?? "–"}";
        return text.Length <= 63 ? text : text[..63];
    }

    private static WindowRow Row(string label, UsageWindow? window, DateTimeOffset now, OverlayConfig config, Func<DateTimeOffset, string> resetText)
    {
        if (window is null)
        {
            return new WindowRow(label, null, "–", "keine Daten", BarLevel.Normal);
        }

        if (window.ResetsAt is { } passed && passed <= now)
        {
            // The old percentage no longer holds; do not show it as if it did.
            return new WindowRow(label, null, "–", ResetPassed, BarLevel.Normal);
        }

        var percentText = $"{Math.Round(window.UsedPct, MidpointRounding.AwayFromZero):0} %";
        var detail = window.ResetsAt is { } resetsAt ? resetText(resetsAt) : "inaktiv";
        return new WindowRow(label, window.UsedPct, percentText, detail, LevelFor(window.UsedPct, config));
    }
}
