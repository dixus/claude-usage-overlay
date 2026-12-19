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

    /// <summary>Bars turn yellow from this percentage.</summary>
    public double WarningThreshold { get; init; } = 70;

    /// <summary>Bars turn red from this percentage.</summary>
    public double CriticalThreshold { get; init; } = 90;

    /// <summary>Window opacity, 0.4–1.0.</summary>
    public double Opacity { get; init; } = 0.9;

    public bool ClickThrough { get; init; }

    public string Hotkey { get; init; } = "Ctrl+Alt+U";

    public bool Visible { get; init; } = true;

    /// <summary>Data older than this is dimmed and labelled with its age.</summary>
    public int StaleAfterMinutes { get; init; } = 10;

    /// <summary>Unofficial OAuth usage endpoint; off by default.</summary>
    public bool FallbackEnabled { get; init; }

    /// <summary>Third line with today's tokens from the local Claude Code logs; off by default.</summary>
    public bool TokenCounterEnabled { get; init; }

    public WindowPosition? Position { get; init; }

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
            StaleAfterMinutes = StaleAfterMinutes > 0 ? StaleAfterMinutes : defaults.StaleAfterMinutes,
            Hotkey = string.IsNullOrWhiteSpace(Hotkey) ? defaults.Hotkey : Hotkey,
        };
    }
}
