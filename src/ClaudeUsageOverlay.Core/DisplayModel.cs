namespace ClaudeUsageOverlay.Core;

public enum BarLevel
{
    Normal,
    Warning,
    Critical,
}

/// <summary>One overlay line. <see cref="Percent"/> is null when no bar may be drawn (no data, reset passed).</summary>
/// <param name="RunsOut">At the current pace the window is used up before it resets; the detail is drawn in red.</param>
/// <param name="Forecast">Tooltip text explaining the pace; null without a projection.</param>
public sealed record WindowRow(string Label, double? Percent, string PercentText, string Detail, BarLevel Level, bool RunsOut = false, string? Forecast = null);

/// <summary>Everything one block of the overlay draws, computed without any UI types so it can be tested.</summary>
/// <param name="FiveHour">Null without data, and for plans without a 5-hour limit.</param>
/// <param name="Scoped">Weekly limits per model; null for none.</param>
/// <param name="Title">Account label above the rows; null when only one account is in play.</param>
public sealed record OverlayState(string? Message, WindowRow? FiveHour, WindowRow? SevenDay, bool Stale, string? AgeText, string? Title = null, IReadOnlyList<WindowRow>? Scoped = null)
{
    public bool HasData => Message is null;

    /// <summary>The lines to draw, top to bottom.</summary>
    public IReadOnlyList<WindowRow> Rows => new[] { FiveHour, SevenDay }.Concat(Scoped ?? []).OfType<WindowRow>().ToList();
}

public static class DisplayModel
{
    public const string WaitingMessage = "Warte auf Claude Code";
    public const string ResetPassed = "zurückgesetzt?";

    /// <param name="fiveHourExhaustsAt">Projected moment the 5-hour window hits 100 % (see <see cref="UsageTrend"/>); null without one.</param>
    public static OverlayState Build(UsageSnapshot? snapshot, DateTimeOffset now, OverlayConfig config, TimeZoneInfo timeZone, string? title = null, DateTimeOffset? fiveHourExhaustsAt = null)
    {
        if (snapshot is null || (snapshot.FiveHour is null && snapshot.SevenDay is null))
        {
            return new OverlayState(WaitingMessage, null, null, false, null, title);
        }

        var age = now - snapshot.FetchedAt;
        var stale = age > TimeSpan.FromMinutes(config.StaleAfterMinutes);
        // Kept by the statusline from an earlier answer; without a newer one it no longer fits the other values.
        var scoped = (snapshot.Scoped ?? []).Where(window => snapshot.FetchedAt - window.FetchedAt <= TimeSpan.FromMinutes(config.StaleAfterMinutes));
        return new OverlayState(
            Message: null,
            // Ultra has no 5-hour limit: the endpoint answers null although the 7-day value is there.
            FiveHour: snapshot.FiveHour is null ? null : Row("5h", snapshot.FiveHour, now, config, resetsAt => TimeFormat.Remaining(resetsAt - now), fiveHourExhaustsAt),
            SevenDay: Row("7d", snapshot.SevenDay, now, config, resetsAt => TimeFormat.WeekdayTime(resetsAt, timeZone), null),
            Stale: stale,
            AgeText: stale ? TimeFormat.Age(age) : null,
            Title: title,
            Scoped: scoped.Select(window => Row(window.Label, new UsageWindow(window.UsedPct, window.ResetsAt), now, config, resetsAt => TimeFormat.WeekdayTime(resetsAt, timeZone), null)).ToList());
    }

    /// <summary>One state per account block, in the order the blocks are drawn.</summary>
    /// <param name="fiveHourExhaustsAt">Projection per snapshot; null for none.</param>
    public static IReadOnlyList<OverlayState> BuildBlocks(IReadOnlyList<AccountBlock> blocks, DateTimeOffset now, OverlayConfig config, TimeZoneInfo timeZone, Func<UsageSnapshot, DateTimeOffset?>? fiveHourExhaustsAt = null) =>
        blocks.Select(block => Build(block.Snapshot, now, config, timeZone, block.Title, block.Snapshot is { } snapshot ? fiveHourExhaustsAt?.Invoke(snapshot) : null)).ToList();

    public static BarLevel LevelFor(double percent, OverlayConfig config) =>
        percent >= config.CriticalThreshold ? BarLevel.Critical
        : percent >= config.WarningThreshold ? BarLevel.Warning
        : BarLevel.Normal;

    /// <summary>Short text for the tray tooltip (Windows allows at most 63 characters).</summary>
    public static string Tooltip(OverlayState state)
    {
        var brand = state.Title is null ? "Claude Usage" : $"Claude Usage ({state.Title})";
        if (!state.HasData)
        {
            return $"{brand}: {state.Message}";
        }

        var text = string.Join(" · ", state.Rows.Select(row => $"{row.Label} {row.PercentText}").Prepend(brand));
        return text.Length <= 63 ? text : text[..63];
    }

    private static WindowRow Row(string label, UsageWindow? window, DateTimeOffset now, OverlayConfig config, Func<DateTimeOffset, string> resetText, DateTimeOffset? exhaustsAt)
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
        if (window.ResetsAt is not { } resetsAt)
        {
            return new WindowRow(label, window.UsedPct, percentText, "inaktiv", LevelFor(window.UsedPct, config));
        }

        var (runsOut, forecast) = Forecast(resetsAt, exhaustsAt, now);
        return new WindowRow(label, window.UsedPct, percentText, resetText(resetsAt), LevelFor(window.UsedPct, config), runsOut, forecast);
    }

    private static (bool RunsOut, string? Forecast) Forecast(DateTimeOffset resetsAt, DateTimeOffset? exhaustsAt, DateTimeOffset now)
    {
        if (exhaustsAt is not { } exhausts)
        {
            return (false, null);
        }

        var until = TimeFormat.Remaining(exhausts - now);
        var reset = TimeFormat.Remaining(resetsAt - now);
        return exhausts < resetsAt
            ? (true, $"Bei gleichem Tempo in {until} aufgebraucht, Reset erst in {reset}")
            : (false, $"Bei gleichem Tempo reicht es bis zum Reset in {reset} (aufgebraucht wäre es in {until})");
    }
}
