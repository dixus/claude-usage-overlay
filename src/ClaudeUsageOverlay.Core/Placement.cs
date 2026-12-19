namespace ClaudeUsageOverlay.Core;

/// <summary>A rectangle in physical screen pixels.</summary>
public readonly record struct PixelRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;
    public int Bottom => Top + Height;

    public long IntersectionArea(PixelRect other)
    {
        var width = Math.Min(Right, other.Right) - Math.Max(Left, other.Left);
        var height = Math.Min(Bottom, other.Bottom) - Math.Max(Top, other.Top);
        return width > 0 && height > 0 ? (long)width * height : 0;
    }
}

/// <summary>A monitor's working area (without taskbar) and its device name.</summary>
public sealed record MonitorArea(string Name, PixelRect WorkArea, bool IsPrimary, double Scale);

public static class Placement
{
    /// <summary>Share of the window that must lie on one monitor for a saved position to be kept.</summary>
    public const double MinimumVisibleShare = 0.6;

    /// <summary>
    /// Where the window goes: the saved position when enough of it is visible on a present monitor,
    /// otherwise the top-right corner of the primary monitor's working area.
    /// </summary>
    public static (int X, int Y) Resolve(WindowPosition? saved, int width, int height, IReadOnlyList<MonitorArea> monitors)
    {
        if (saved is not null && IsVisible(new PixelRect(saved.X, saved.Y, width, height), monitors))
        {
            return (saved.X, saved.Y);
        }

        var primary = monitors.FirstOrDefault(monitor => monitor.IsPrimary) ?? monitors.FirstOrDefault();
        if (primary is null)
        {
            return (0, 0);
        }

        var margin = (int)Math.Round(16 * primary.Scale);
        return (primary.WorkArea.Right - width - margin, primary.WorkArea.Top + margin);
    }

    public static bool IsVisible(PixelRect window, IReadOnlyList<MonitorArea> monitors)
    {
        var area = (long)window.Width * window.Height;
        return area > 0 && monitors.Any(monitor => monitor.WorkArea.IntersectionArea(window) >= area * MinimumVisibleShare);
    }
}

/// <summary>Parses hotkeys like <c>Ctrl+Alt+U</c> or <c>Strg+Shift+F9</c> into Win32 modifier flags and a virtual key.</summary>
public static class HotkeyParser
{
    public const uint ModAlt = 0x1;
    public const uint ModControl = 0x2;
    public const uint ModShift = 0x4;
    public const uint ModWin = 0x8;

    public static (uint Modifiers, uint VirtualKey)? Parse(string text)
    {
        uint modifiers = 0;
        uint? key = null;
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL" or "STRG" or "CONTROL":
                    modifiers |= ModControl;
                    break;
                case "ALT":
                    modifiers |= ModAlt;
                    break;
                case "SHIFT" or "UMSCHALT":
                    modifiers |= ModShift;
                    break;
                case "WIN":
                    modifiers |= ModWin;
                    break;
                default:
                    if (key is not null || KeyCode(part.ToUpperInvariant()) is not { } code)
                    {
                        return null;
                    }

                    key = code;
                    break;
            }
        }

        // A bare key without modifier would swallow normal typing.
        return key is { } virtualKey && modifiers != 0 ? (modifiers, virtualKey) : null;
    }

    private static uint? KeyCode(string key)
    {
        if (key.Length == 1 && (char.IsAsciiLetterUpper(key[0]) || char.IsAsciiDigit(key[0])))
        {
            return key[0];
        }

        if (key.Length is 2 or 3 && key[0] == 'F' && int.TryParse(key[1..], out var number) && number is >= 1 and <= 24)
        {
            return (uint)(0x70 + number - 1);
        }

        return null;
    }
}
