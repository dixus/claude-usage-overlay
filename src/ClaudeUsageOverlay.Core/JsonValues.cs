using System.Globalization;
using System.Text.Json;

namespace ClaudeUsageOverlay.Core;

/// <summary>Tolerant readers for loosely specified JSON values from Claude Code and the usage endpoint.</summary>
internal static class JsonValues
{
    /// <summary>Reads a timestamp given as epoch seconds, epoch milliseconds or ISO 8601 string.</summary>
    public static DateTimeOffset? ReadTimestamp(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Number when element.TryGetDouble(out var number) && number > 0:
                // Epoch milliseconds are > 1e12 for any date after 2001; seconds stay far below that.
                var milliseconds = number > 1e12 ? number : number * 1000;
                return DateTimeOffset.FromUnixTimeMilliseconds((long)milliseconds);
            case JsonValueKind.String when DateTimeOffset.TryParse(
                element.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed):
                return parsed.ToUniversalTime();
            default:
                return null;
        }
    }

    /// <summary>Reads a number that may also arrive as a numeric string.</summary>
    public static double? ReadNumber(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Number when element.TryGetDouble(out var number) => number,
        JsonValueKind.String when double.TryParse(
            element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) => number,
        _ => null,
    };

    public static JsonElement? Property(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : null;

    /// <summary>Builds a window from a percentage and a reset field; null when the percentage is missing.</summary>
    public static UsageWindow? ReadWindow(JsonElement? window, string percentField)
    {
        if (window is not { ValueKind: JsonValueKind.Object } windowObject)
        {
            return null;
        }

        var percent = Property(windowObject, percentField) is { } percentElement ? ReadNumber(percentElement) : null;
        if (percent is null)
        {
            return null;
        }

        var resetsAt = Property(windowObject, "resets_at") is { } resetElement ? ReadTimestamp(resetElement) : null;
        return new UsageWindow(Math.Clamp(percent.Value, 0, 100), resetsAt);
    }
}
