using System.Windows;
using System.Windows.Media;
using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay;

/// <summary>Stacked bars of the last hours: sessions at the bottom, subagents on top.</summary>
internal sealed class ActivityChart : FrameworkElement
{
    // Checked for lightness, contrast and colour blindness against the overlay background.
    public static readonly Brush SessionBrush = Frozen(Color.FromRgb(0x5B, 0x8D, 0xD6));
    public static readonly Brush SubagentBrush = Frozen(Color.FromRgb(0xD9, 0x77, 0x57));
    private static readonly Brush BaselineBrush = Frozen(Color.FromArgb(0x55, 0x80, 0x80, 0x80));

    private IReadOnlyList<ActivityBar> bars = [];
    private int scale = 1;

    public void Show(ActivityDisplay display)
    {
        if (scale == display.Scale && bars.SequenceEqual(display.Bars))
        {
            return;
        }

        bars = display.Bars;
        scale = display.Scale;
        InvalidateVisual();
    }

    public ActivityBar? BarAt(double x)
    {
        var index = (int)Math.Floor(x / (ActualWidth / Math.Max(1, bars.Count)));
        return index >= 0 && index < bars.Count ? bars[index] : null;
    }

    protected override void OnRender(DrawingContext context)
    {
        // A transparent background makes the gaps between the bars react to the mouse as well.
        context.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var step = ActualWidth / Math.Max(1, bars.Count);
        var width = Math.Max(1, step - 1.5);
        var floor = ActualHeight - 1;
        for (var index = 0; index < bars.Count; index++)
        {
            if (bars[index] is not { Sessions: { } sessions, Subagents: { } subagents })
            {
                continue;
            }

            var left = index * step;
            context.DrawRectangle(BaselineBrush, null, new Rect(left, floor, step, 1));
            var unit = floor / scale;
            var sessionHeight = sessions * unit;
            context.DrawRectangle(SessionBrush, null, new Rect(left, floor - sessionHeight, width, sessionHeight));
            if (subagents > 0)
            {
                var gap = sessions > 0 ? 1 : 0;
                var height = Math.Max(1, subagents * unit - gap);
                context.DrawRectangle(SubagentBrush, null, new Rect(left, floor - sessionHeight - gap - height, width, height));
            }
        }
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
