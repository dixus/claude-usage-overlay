using System.Text.Json.Serialization;

namespace ClaudeUsageOverlay.Core;

/// <summary>One rate-limit window as stored in the cache file.</summary>
/// <param name="UsedPct">Used share of the window, 0–100.</param>
/// <param name="ResetsAt">When the window resets; null while the window is inactive.</param>
public sealed record UsageWindow(
    [property: JsonPropertyName("used_pct")] double UsedPct,
    [property: JsonPropertyName("resets_at")] DateTimeOffset? ResetsAt);

/// <summary>Content of <c>usage.json</c> and its per-account copies, the only interface between statusline mode and overlay mode.</summary>
/// <param name="Account">The organisation the values belong to; null when Claude Code's state file was not readable.</param>
public sealed record UsageSnapshot(
    [property: JsonPropertyName("schema")] int Schema,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("fetched_at")] DateTimeOffset FetchedAt,
    [property: JsonPropertyName("five_hour")] UsageWindow? FiveHour,
    [property: JsonPropertyName("seven_day")] UsageWindow? SevenDay,
    [property: JsonPropertyName("account")] AccountInfo? Account = null)
{
    public const int CurrentSchema = 1;
    public const string SourceStatusline = "statusline";
    public const string SourceOAuth = "oauth";
}
