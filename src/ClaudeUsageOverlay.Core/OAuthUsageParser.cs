using System.Text.Json;

namespace ClaudeUsageOverlay.Core;

/// <summary>
/// Reads <c>five_hour</c> and <c>seven_day</c> from the answer of the unofficial usage endpoint.
/// The answer carries dozens of other fields that may change at any time; all of them are ignored.
/// </summary>
public static class OAuthUsageParser
{
    public static UsageSnapshot? TryParse(string payload, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(payload);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var fiveHour = ReadWindow(document.RootElement, "five_hour");
            var sevenDay = ReadWindow(document.RootElement, "seven_day");
            if (fiveHour is null && sevenDay is null)
            {
                return null;
            }

            return new UsageSnapshot(UsageSnapshot.CurrentSchema, UsageSnapshot.SourceOAuth, now, fiveHour, sevenDay);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary><c>utilization</c> is a rounded integer; <c>utilization_precise</c> is preferred when present.</summary>
    private static UsageWindow? ReadWindow(JsonElement root, string name)
    {
        var window = JsonValues.Property(root, name);
        return JsonValues.ReadWindow(window, "utilization_precise") ?? JsonValues.ReadWindow(window, "utilization");
    }
}
