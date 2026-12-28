using System.Text.Json.Serialization;

namespace ClaudeUsageOverlay.Core;

/// <summary>One rate-limit window as stored in the cache file.</summary>
/// <param name="UsedPct">Used share of the window, 0–100.</param>
/// <param name="ResetsAt">When the window resets; null while the window is inactive.</param>
public sealed record UsageWindow(
    [property: JsonPropertyName("used_pct")] double UsedPct,
    [property: JsonPropertyName("resets_at")] DateTimeOffset? ResetsAt);

/// <summary>A weekly limit that covers one model only. The statusline does not carry it, so it has its own age.</summary>
/// <param name="Label">Model name as the endpoint spells it, e.g. "Fable".</param>
public sealed record ScopedWindow(
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("used_pct")] double UsedPct,
    [property: JsonPropertyName("resets_at")] DateTimeOffset? ResetsAt,
    [property: JsonPropertyName("fetched_at")] DateTimeOffset FetchedAt);

/// <summary>Content of <c>usage.json</c> and its per-account copies, the only interface between statusline mode and overlay mode.</summary>
/// <param name="Account">The organisation the values belong to; null when Claude Code's state file was not readable.</param>
/// <param name="Scoped">Weekly limits per model; null when none is known.</param>
public sealed record UsageSnapshot(
    [property: JsonPropertyName("schema")] int Schema,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("fetched_at")] DateTimeOffset FetchedAt,
    [property: JsonPropertyName("five_hour")] UsageWindow? FiveHour,
    [property: JsonPropertyName("seven_day")] UsageWindow? SevenDay,
    [property: JsonPropertyName("account")] AccountInfo? Account = null,
    [property: JsonPropertyName("scoped")] IReadOnlyList<ScopedWindow>? Scoped = null)
{
    public const int CurrentSchema = 1;
    public const string SourceStatusline = "statusline";
    public const string SourceOAuth = "oauth";

    /// <summary>Age of the oldest value in here; decides when the endpoint is asked again.</summary>
    [JsonIgnore]
    public DateTimeOffset OldestValueAt => (Scoped ?? []).Select(window => window.FetchedAt).Append(FetchedAt).Min();
}
