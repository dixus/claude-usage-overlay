using System.Text.Json;

namespace ClaudeUsageOverlay.Core;

/// <summary>Extracts <c>rate_limits</c> from the JSON that Claude Code passes to a statusline command.</summary>
public static class StatuslineParser
{
    /// <summary>
    /// Returns a snapshot, or null when the payload is not JSON or carries no <c>rate_limits</c>
    /// (the first payload of every session has none — that means "no data", not an error).
    /// </summary>
    public static UsageSnapshot? TryParse(string payload, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(payload);
            if (JsonValues.Property(document.RootElement, "rate_limits") is not { ValueKind: JsonValueKind.Object } rateLimits)
            {
                return null;
            }

            var fiveHour = JsonValues.ReadWindow(JsonValues.Property(rateLimits, "five_hour"), "used_percentage");
            var sevenDay = JsonValues.ReadWindow(JsonValues.Property(rateLimits, "seven_day"), "used_percentage");
            if (fiveHour is null && sevenDay is null)
            {
                return null;
            }

            return new UsageSnapshot(UsageSnapshot.CurrentSchema, UsageSnapshot.SourceStatusline, now, fiveHour, sevenDay);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
