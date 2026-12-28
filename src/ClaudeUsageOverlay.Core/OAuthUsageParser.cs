using System.Text.Json;

namespace ClaudeUsageOverlay.Core;

/// <summary>
/// Reads <c>five_hour</c>, <c>seven_day</c> and the weekly limits per model from the answer of the unofficial usage endpoint.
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

            return new UsageSnapshot(UsageSnapshot.CurrentSchema, UsageSnapshot.SourceOAuth, now, fiveHour, sevenDay, Scoped: ReadScoped(document.RootElement, now));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Entries of <c>limits</c> with kind <c>weekly_scoped</c> and a model name; anything else is skipped.</summary>
    private static List<ScopedWindow>? ReadScoped(JsonElement root, DateTimeOffset now)
    {
        if (JsonValues.Property(root, "limits") is not { ValueKind: JsonValueKind.Array } limits)
        {
            return null;
        }

        var scoped = new List<ScopedWindow>();
        foreach (var limit in limits.EnumerateArray())
        {
            if (Text(limit, "kind") == "weekly_scoped"
                && JsonValues.Property(limit, "scope") is { } scope
                && JsonValues.Property(scope, "model") is { } model
                && Text(model, "display_name") is { Length: > 0 } label
                && (JsonValues.ReadWindow(limit, "percent_precise") ?? JsonValues.ReadWindow(limit, "percent")) is { } window)
            {
                scoped.Add(new ScopedWindow(label, window.UsedPct, window.ResetsAt, now));
            }
        }

        return scoped.Count == 0 ? null : scoped;
    }

    private static string? Text(JsonElement element, string name) =>
        JsonValues.Property(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    /// <summary><c>utilization</c> is a rounded integer; <c>utilization_precise</c> is preferred when present.</summary>
    private static UsageWindow? ReadWindow(JsonElement root, string name)
    {
        var window = JsonValues.Property(root, name);
        return JsonValues.ReadWindow(window, "utilization_precise") ?? JsonValues.ReadWindow(window, "utilization");
    }
}
