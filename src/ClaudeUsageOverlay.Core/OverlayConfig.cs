using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClaudeUsageOverlay.Core;

/// <summary>Saved window position in physical screen pixels (virtual-screen coordinates).</summary>
public sealed record WindowPosition(
    [property: JsonPropertyName("x")] int X,
    [property: JsonPropertyName("y")] int Y,
    [property: JsonPropertyName("monitor")] string? Monitor);

/// <summary><c>config.json</c> next to the cache file. Unknown or broken values fall back to defaults.</summary>
public sealed record OverlayConfig
{
    public const double MinimumOpacity = 0.4;

    // Plain setters on purpose: with init-only properties the JSON source generator builds the object through
    // an initializer and replaces every value missing from the file with default(T), which hid the overlay
    // for any partial config.json.

    /// <summary>Bars turn yellow from this percentage.</summary>
    public double WarningThreshold { get; set; } = 70;

    /// <summary>Bars turn red from this percentage.</summary>
    public double CriticalThreshold { get; set; } = 90;

    /// <summary>Window opacity, 0.4–1.0.</summary>
    public double Opacity { get; set; } = 0.9;

    /// <summary><see cref="Texts.Automatic"/> (follow Windows), "de" or "en".</summary>
    public string Language { get; set; } = Texts.Automatic;

    public bool ClickThrough { get; set; }

    public string Hotkey { get; set; } = "Ctrl+Alt+U";

    public bool Visible { get; set; } = true;

    /// <summary>Data older than this is dimmed and labelled with its age.</summary>
    public int StaleAfterMinutes { get; set; } = 10;

    /// <summary>
    /// Polls the (unofficial) OAuth usage endpoint while no statusline data arrives. On by default:
    /// the VS Code extension does not run the statusline, so for most users this is the only source.
    /// </summary>
    public bool FallbackEnabled { get; set; } = true;

    /// <summary>Third line with the tokens of 7 days and the month from the local Claude Code logs; off by default.</summary>
    public bool TokenCounterEnabled { get; set; }

    /// <summary>Line with the added and removed code lines of 7 days and the month from the same logs; off by default.</summary>
    public bool LineCounterEnabled { get; set; }

    /// <summary>Running sessions and subagents with a chart of the last hours; off by default.</summary>
    public bool ActivityEnabled { get; set; }

    /// <summary>Which account the overlay shows: <see cref="AccountViews.Active"/>, <see cref="AccountViews.All"/> or an account id.</summary>
    public string AccountView { get; set; } = AccountViews.Active;

    /// <summary>Display names per account id; without one, the plan name is shown.</summary>
    public Dictionary<string, string> AccountLabels { get; set; } = new();

    public WindowPosition? Position { get; set; }

    public static OverlayConfig Load(string path)
    {
        try
        {
            var content = AtomicFile.TryReadAllBytes(path);
            var config = content is { Length: > 0 } ? JsonSerializer.Deserialize(content, ConfigJsonContext.Default.OverlayConfig) : null;
            return (config ?? new OverlayConfig()).Normalized();
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return new OverlayConfig();
        }
    }

    public void Save(string path) => AtomicFile.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(this, ConfigJsonContext.Default.OverlayConfig));

    /// <summary>Records compare collections by reference; the labels have to compare by content.</summary>
    public bool Equals(OverlayConfig? other) =>
        other is not null
        && WarningThreshold.Equals(other.WarningThreshold)
        && CriticalThreshold.Equals(other.CriticalThreshold)
        && Opacity.Equals(other.Opacity)
        && Language == other.Language
        && ClickThrough == other.ClickThrough
        && Hotkey == other.Hotkey
        && Visible == other.Visible
        && StaleAfterMinutes == other.StaleAfterMinutes
        && FallbackEnabled == other.FallbackEnabled
        && TokenCounterEnabled == other.TokenCounterEnabled
        && LineCounterEnabled == other.LineCounterEnabled
        && ActivityEnabled == other.ActivityEnabled
        && AccountView == other.AccountView
        && Position == other.Position
        && AccountLabels.Count == other.AccountLabels.Count
        && AccountLabels.All(pair => other.AccountLabels.TryGetValue(pair.Key, out var label) && label == pair.Value);

    public override int GetHashCode() =>
        HashCode.Combine(WarningThreshold, CriticalThreshold, Opacity, Hotkey, Visible, FallbackEnabled, AccountView, Position);

    private OverlayConfig Normalized()
    {
        var defaults = new OverlayConfig();
        var warning = WarningThreshold is >= 0 and <= 100 ? WarningThreshold : defaults.WarningThreshold;
        var critical = CriticalThreshold is >= 0 and <= 100 ? CriticalThreshold : defaults.CriticalThreshold;
        return this with
        {
            WarningThreshold = Math.Min(warning, critical),
            CriticalThreshold = Math.Max(warning, critical),
            Opacity = double.IsFinite(Opacity) ? Math.Clamp(Opacity, MinimumOpacity, 1) : defaults.Opacity,
            Language = Language is Texts.GermanCode or Texts.EnglishCode ? Language : defaults.Language,
            StaleAfterMinutes = StaleAfterMinutes > 0 ? StaleAfterMinutes : defaults.StaleAfterMinutes,
            Hotkey = string.IsNullOrWhiteSpace(Hotkey) ? defaults.Hotkey : Hotkey,
            AccountView = AccountViews.IsValid(AccountView) ? AccountView : defaults.AccountView,
            AccountLabels = AccountLabels ?? new(),
        };
    }
}
