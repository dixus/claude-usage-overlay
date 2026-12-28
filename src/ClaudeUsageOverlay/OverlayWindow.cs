using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay;

/// <summary>
/// The borderless, transparent, always-on-top window: one block per account (title, one row
/// per limit, an age footer), an optional token line and an optional activity chart. It only draws <see cref="OverlayState"/>s; the
/// rules live in <see cref="DisplayModel"/> and <see cref="AccountViews"/>.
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

    private readonly StackPanel blocks = new();
    private readonly List<BlockView> blockViews = [];
    private readonly TextBlock tokens = Text(DimTextBrush);
    private TokenDisplay? tokenDisplay;
    private readonly TextBlock lines = Text(DimTextBrush);
    private LineDisplay? lineDisplay;
    private readonly DockPanel activityPanel = new() { Margin = new Thickness(0, 4, 0, 1), Background = Brushes.Transparent, ToolTip = "" };
    private readonly TextBlock activeSessions = Text(TextBrush);
    private readonly TextBlock activeSubagents = Text(TextBrush);
    private readonly TextBlock activityPeak = Text(DimTextBrush);
    private readonly ActivityChart activityChart = new() { Height = 24, Margin = new Thickness(0, 3, 0, 0) };
    private ActivityDisplay? activityDisplay;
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

        tokens.Margin = new Thickness(0, 3, 0, 0);
        tokens.FontSize = 10;
        // Filled on opening, so the per-second redraw does not touch an open tooltip.
        tokens.ToolTip = "";
        tokens.ToolTipOpening += (_, args) =>
        {
            if (tokenDisplay is { Rows.Count: > 0 } display)
            {
                tokens.ToolTip = TokenTable(display);
            }
            else
            {
                args.Handled = true;
            }
        };

        lines.Margin = new Thickness(0, 1, 0, 0);
        lines.FontSize = 10;
        lines.ToolTip = "";
        lines.ToolTipOpening += (_, args) =>
        {
            if (lineDisplay is { Rows.Count: > 0 } display)
            {
                lines.ToolTip = LineTable(display);
            }
            else
            {
                args.Handled = true;
            }
        };

        var panel = new StackPanel { MinWidth = 204 };
        // Model names widen the label column; the bars of all blocks stay aligned.
        Grid.SetIsSharedSizeScope(blocks, true);
        panel.Children.Add(blocks);
        panel.Children.Add(tokens);
        panel.Children.Add(lines);
        BuildActivityPanel();
        panel.Children.Add(activityPanel);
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
            if (args.ClickCount == 2)
            {
                CycleRequested?.Invoke();
                return;
            }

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

    /// <summary>Raised on double-click; switches to the next account view.</summary>
    public event Action? CycleRequested;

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

    public void Render(IReadOnlyList<OverlayState> states, TokenDisplay? tokenInfo, LineDisplay? lineInfo, ActivityDisplay? activity)
    {
        while (blockViews.Count < states.Count)
        {
            var view = new BlockView(spaced: blockViews.Count > 0);
            blockViews.Add(view);
            blocks.Children.Add(view.Root);
        }

        for (var index = 0; index < blockViews.Count; index++)
        {
            var visible = index < states.Count;
            blockViews[index].Root.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (visible)
            {
                blockViews[index].Show(states[index]);
            }
        }

        tokenDisplay = tokenInfo;
        tokens.Visibility = tokenInfo is null ? Visibility.Collapsed : Visibility.Visible;
        tokens.Text = tokenInfo?.Line ?? "";

        lineDisplay = lineInfo;
        lines.Visibility = lineInfo is null ? Visibility.Collapsed : Visibility.Visible;
        lines.Text = lineInfo?.Line ?? "";

        activityDisplay = activity;
        activityPanel.Visibility = activity is null ? Visibility.Collapsed : Visibility.Visible;
        if (activity is not null)
        {
            activeSessions.Text = activity.Sessions;
            activeSubagents.Text = activity.Subagents;
            activityPeak.Text = activity.Peak;
            activityChart.Show(activity);
        }
    }

    /// <summary>The counts double as the legend of the chart below them.</summary>
    private void BuildActivityPanel()
    {
        var counts = new StackPanel { Orientation = Orientation.Horizontal };
        counts.Children.Add(Swatch(ActivityChart.SessionBrush));
        counts.Children.Add(activeSessions);
        counts.Children.Add(Swatch(ActivityChart.SubagentBrush));
        counts.Children.Add(activeSubagents);
        activeSessions.Margin = new Thickness(0, 0, 8, 0);
        activeSessions.FontSize = activeSubagents.FontSize = activityPeak.FontSize = 10;
        activityPeak.HorizontalAlignment = HorizontalAlignment.Right;

        var header = new DockPanel();
        DockPanel.SetDock(counts, Dock.Left);
        header.Children.Add(counts);
        header.Children.Add(activityPeak);
        DockPanel.SetDock(header, Dock.Top);
        activityPanel.Children.Add(header);
        activityPanel.Children.Add(activityChart);
        activityPanel.ToolTipOpening += (_, _) =>
        {
            // Over the chart the tooltip names the bar, over the counts the working projects.
            var bar = activityChart.IsMouseOver ? activityChart.BarAt(Mouse.GetPosition(activityChart).X) : null;
            activityPanel.ToolTip = bar?.Description ?? string.Join(Environment.NewLine, activityDisplay?.Details ?? []);
        };

        static Border Swatch(Brush brush) => new() { Width = 7, Height = 7, CornerRadius = new CornerRadius(2), Background = brush, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
    }

    private static StackPanel TokenTable(TokenDisplay display) => Table(
        display.Rows.Prepend(new TokenRow("", "Output", "Input", "Cache geschr.", "Cache gelesen"))
            .Select(row => new[] { row.Label, row.Output, row.Input, row.CacheWrite, row.CacheRead }),
        display.Note);

    private static StackPanel LineTable(LineDisplay display) => Table(
        display.Rows.Prepend(new LineRow("", "Hinzugefügt", "Entfernt", "Änderungen"))
            .Select(row => new[] { row.Label, row.Added, row.Removed, row.Edits }),
        display.Note);

    private static StackPanel Table(IEnumerable<string[]> rows, string? note)
    {
        var grid = new Grid();
        foreach (var cells in rows)
        {
            var index = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition());
            for (var column = 0; column < cells.Length; column++)
            {
                if (index == 0)
                {
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                }

                var cell = new TextBlock
                {
                    Text = cells[column],
                    TextAlignment = column == 0 ? TextAlignment.Left : TextAlignment.Right,
                    Margin = new Thickness(column == 0 ? 0 : 14, 1, 0, 1),
                };
                Grid.SetRow(cell, index);
                Grid.SetColumn(cell, column);
                grid.Children.Add(cell);
            }
        }

        var panel = new StackPanel();
        panel.Children.Add(grid);
        if (note is not null)
        {
            panel.Children.Add(new TextBlock { Text = note, Margin = new Thickness(0, 4, 0, 0) });
        }

        return panel;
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

    /// <summary>One account: the title, either the waiting message or the rows, and the age footer.</summary>
    private sealed class BlockView
    {
        private readonly TextBlock title = Text(DimTextBrush);
        private readonly TextBlock message = Text(TextBrush);
        private readonly Grid rows = new();
        private readonly List<RowView> rowViews = [];
        private readonly TextBlock footer = Text(DimTextBrush);

        public BlockView(bool spaced)
        {
            rows.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 20, SharedSizeGroup = "Label" });
            rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(BarWidth + 8) });
            rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });

            title.FontSize = 10;
            title.Margin = new Thickness(0, 0, 0, 1);
            message.Margin = new Thickness(2, 6, 2, 6);
            message.HorizontalAlignment = HorizontalAlignment.Center;
            footer.FontSize = 10;
            footer.HorizontalAlignment = HorizontalAlignment.Right;

            Root = new StackPanel { Margin = spaced ? new Thickness(0, 6, 0, 0) : new Thickness(0) };
            Root.Children.Add(title);
            Root.Children.Add(message);
            Root.Children.Add(rows);
            Root.Children.Add(footer);
        }

        public StackPanel Root { get; }

        public void Show(OverlayState state)
        {
            title.Visibility = state.Title is null ? Visibility.Collapsed : Visibility.Visible;
            title.Text = state.Title ?? "";
            message.Visibility = state.HasData ? Visibility.Collapsed : Visibility.Visible;
            message.Text = state.Message ?? "";
            rows.Visibility = state.HasData ? Visibility.Visible : Visibility.Collapsed;
            var models = state.Rows;
            while (rowViews.Count < models.Count)
            {
                rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                rowViews.Add(new RowView(rows, rowViews.Count));
            }

            for (var index = 0; index < rowViews.Count; index++)
            {
                rowViews[index].Show(index < models.Count ? models[index] : null);
            }

            rows.Opacity = state.Stale ? 0.45 : 1;
            footer.Visibility = state.AgeText is null ? Visibility.Collapsed : Visibility.Visible;
            footer.Text = state.AgeText ?? "";
        }
    }

    private sealed class RowView
    {
        private readonly TextBlock label = Text(TextBrush);
        private readonly Border track;
        private readonly Border fill = new() { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2) };
        private readonly TextBlock percent = Text(TextBrush);
        private readonly TextBlock detail = Text(DimTextBrush);

        public RowView(Grid grid, int row)
        {
            track = new Border { Background = TrackBrush, CornerRadius = new CornerRadius(2), Width = BarWidth, Height = 7, Child = fill, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 8, 0) };
            percent.TextAlignment = TextAlignment.Right;
            percent.Margin = new Thickness(0, 0, 6, 0);
            label.Margin = new Thickness(0, 1, 6, 1);
            Place(grid, label, row, 0);
            Place(grid, track, row, 1);
            Place(grid, percent, row, 2);
            Place(grid, detail, row, 3);
        }

        /// <summary>Null hides the row; its grid row then has no height.</summary>
        public void Show(WindowRow? model)
        {
            label.Visibility = track.Visibility = percent.Visibility = detail.Visibility = model is null ? Visibility.Collapsed : Visibility.Visible;
            if (model is null)
            {
                return;
            }

            label.Text = model.Label;
            percent.Text = model.PercentText;
            detail.Text = model.Detail;
            detail.Foreground = model.RunsOut ? CriticalBrush : DimTextBrush;
            if (!Equals(detail.ToolTip, model.Forecast))
            {
                detail.ToolTip = model.Forecast;
            }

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
