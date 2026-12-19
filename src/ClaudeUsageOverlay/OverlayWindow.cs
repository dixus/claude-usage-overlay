using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay;

/// <summary>
/// The borderless, transparent, always-on-top window: two lines (5h, 7d), an optional token line and a footer.
/// It only draws an <see cref="OverlayState"/>; all rules live in <see cref="DisplayModel"/>.
/// </summary>
internal sealed class OverlayWindow : Window
{
    private const double BarWidth = 84;

    private static readonly Brush TextBrush = Frozen(Color.FromRgb(0xE6, 0xE6, 0xE6));
    private static readonly Brush DimTextBrush = Frozen(Color.FromRgb(0xA0, 0xA4, 0xAB));
    private static readonly Brush TrackBrush = Frozen(Color.FromArgb(0x55, 0x80, 0x80, 0x80));
    private static readonly Brush NormalBrush = Frozen(Color.FromRgb(0x8A, 0xA4, 0xC8));
    private static readonly Brush WarningBrush = Frozen(Color.FromRgb(0xE8, 0xC5, 0x47));
    private static readonly Brush CriticalBrush = Frozen(Color.FromRgb(0xE5, 0x53, 0x4B));

    private readonly TextBlock message = Text(TextBrush);
    private readonly Grid rows = new();
    private readonly RowView fiveHour;
    private readonly RowView sevenDay;
    private readonly TextBlock tokens = Text(DimTextBrush);
    private readonly TextBlock footer = Text(DimTextBrush);
    private bool clickThrough;

    public OverlayWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Title = "Claude Usage";
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 11.5;

        rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(BarWidth + 8) });
        rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
        rows.RowDefinitions.Add(new RowDefinition());
        rows.RowDefinitions.Add(new RowDefinition());
        fiveHour = new RowView(rows, 0);
        sevenDay = new RowView(rows, 1);

        message.Margin = new Thickness(2, 6, 2, 6);
        message.HorizontalAlignment = HorizontalAlignment.Center;
        tokens.Margin = new Thickness(0, 1, 0, 0);
        footer.FontSize = 10;
        footer.HorizontalAlignment = HorizontalAlignment.Right;

        var panel = new StackPanel { MinWidth = 204 };
        panel.Children.Add(message);
        panel.Children.Add(rows);
        panel.Children.Add(tokens);
        panel.Children.Add(footer);
        Content = new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = Frozen(Color.FromArgb(0xE6, 0x1A, 0x1B, 0x1F)),
            BorderBrush = Frozen(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 5, 8, 5),
            Child = panel,
        };

        MouseLeftButtonDown += (_, args) =>
        {
            if (args.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
                Moved?.Invoke();
            }
        };
        MouseRightButtonUp += (_, _) => MenuRequested?.Invoke();
        SourceInitialized += (_, _) =>
        {
            NativeMethods.SetExtendedStyle(Handle, NativeMethods.WsExToolWindow | NativeMethods.WsExNoActivate, true);
            ApplyClickThrough();
        };
    }

    /// <summary>Raised after the user dragged the window.</summary>
    public event Action? Moved;

    /// <summary>Raised on right-click; shows the tray menu.</summary>
    public event Action? MenuRequested;

    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    public bool ClickThrough
    {
        get => clickThrough;
        set
        {
            clickThrough = value;
            ApplyClickThrough();
        }
    }

    public void Render(OverlayState state, string? tokenLine)
    {
        message.Visibility = state.HasData ? Visibility.Collapsed : Visibility.Visible;
        message.Text = state.Message ?? "";
        rows.Visibility = state.HasData ? Visibility.Visible : Visibility.Collapsed;
        if (state.HasData)
        {
            fiveHour.Show(state.FiveHour!);
            sevenDay.Show(state.SevenDay!);
        }

        rows.Opacity = state.Stale ? 0.45 : 1;
        tokens.Visibility = tokenLine is null ? Visibility.Collapsed : Visibility.Visible;
        tokens.Text = tokenLine ?? "";
        footer.Visibility = state.AgeText is null ? Visibility.Collapsed : Visibility.Visible;
        footer.Text = state.AgeText ?? "";
    }

    private void ApplyClickThrough()
    {
        // The window is already layered (AllowsTransparency); WS_EX_TRANSPARENT alone lets clicks fall through.
        if (Handle != IntPtr.Zero)
        {
            NativeMethods.SetExtendedStyle(Handle, NativeMethods.WsExTransparent, clickThrough);
        }
    }

    private static TextBlock Text(Brush brush) => new() { Foreground = brush, VerticalAlignment = VerticalAlignment.Center };

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private sealed class RowView
    {
        private readonly TextBlock label = Text(TextBrush);
        private readonly Border fill = new() { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2) };
        private readonly TextBlock percent = Text(TextBrush);
        private readonly TextBlock detail = Text(DimTextBrush);

        public RowView(Grid grid, int row)
        {
            var track = new Border { Background = TrackBrush, CornerRadius = new CornerRadius(2), Width = BarWidth, Height = 7, Child = fill, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 8, 0) };
            percent.TextAlignment = TextAlignment.Right;
            percent.Margin = new Thickness(0, 0, 6, 0);
            label.Margin = new Thickness(0, 1, 0, 1);
            Place(grid, label, row, 0);
            Place(grid, track, row, 1);
            Place(grid, percent, row, 2);
            Place(grid, detail, row, 3);
        }

        public void Show(WindowRow model)
        {
            label.Text = model.Label;
            percent.Text = model.PercentText;
            detail.Text = model.Detail;
            fill.Visibility = model.Percent is null ? Visibility.Collapsed : Visibility.Visible;
            fill.Width = BarWidth * Math.Clamp(model.Percent ?? 0, 0, 100) / 100;
            fill.Background = model.Level switch
            {
                BarLevel.Critical => CriticalBrush,
                BarLevel.Warning => WarningBrush,
                _ => NormalBrush,
            };
        }

        private static void Place(Grid grid, UIElement element, int row, int column)
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            grid.Children.Add(element);
        }
    }
}
