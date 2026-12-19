using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using ClaudeUsageOverlay.Core;
using Forms = System.Windows.Forms;

namespace ClaudeUsageOverlay;

/// <summary>Callbacks and current states the tray menu needs; implemented by <see cref="OverlayController"/>.</summary>
internal interface ITrayActions
{
    bool OverlayVisible { get; }
    bool ClickThrough { get; }
    bool AutostartEnabled { get; }
    bool FallbackEnabled { get; }
    bool TokenCounterEnabled { get; }
    bool LineCounterEnabled { get; }
    bool ActivityEnabled { get; }
    double Opacity { get; }
    IReadOnlyList<(string Id, string Label)> KnownAccounts { get; }
    string AccountView { get; }

    void ToggleVisible();
    void SetClickThrough(bool enabled);
    void SetAutostart(bool enabled);
    void SetFallback(bool enabled);
    void SetTokenCounter(bool enabled);
    void SetLineCounter(bool enabled);
    void SetActivity(bool enabled);
    void SetOpacity(double opacity);
    void SetAccountView(string view);
    void OpenSettings();
    void Exit();
}

internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon icon;
    private readonly Icon image;
    private readonly ITrayActions actions;

    public TrayIcon(ITrayActions actions)
    {
        this.actions = actions;
        image = DrawIcon();
        var menu = new Forms.ContextMenuStrip();
        var toggle = new Forms.ToolStripMenuItem("Ein-/Ausblenden", null, (_, _) => actions.ToggleVisible()) { Font = new Font(Forms.Control.DefaultFont, FontStyle.Bold) };
        var clickThrough = new Forms.ToolStripMenuItem("Klick-Durchlässigkeit", null, (_, _) => actions.SetClickThrough(!actions.ClickThrough));
        var opacity = new Forms.ToolStripMenuItem("Deckkraft");
        foreach (var percent in new[] { 40, 60, 80, 90, 100 })
        {
            opacity.DropDownItems.Add(new Forms.ToolStripMenuItem($"{percent} %", null, (_, _) => actions.SetOpacity(percent / 100.0)) { Tag = percent });
        }

        var account = new Forms.ToolStripMenuItem("Konto");
        var autostart = new Forms.ToolStripMenuItem("Autostart mit Windows", null, (_, _) => actions.SetAutostart(!actions.AutostartEnabled));
        var fallback = new Forms.ToolStripMenuItem("Abfrage bei api.anthropic.com (alle 5 Min.)", null, (_, _) => actions.SetFallback(!actions.FallbackEnabled))
        {
            ToolTipText = "Holt die Auslastung mit dem Token von Claude Code, solange keine Statusline-Daten kommen. Inoffizieller Endpunkt; das Token wird nie gespeichert.",
        };
        var tokens = new Forms.ToolStripMenuItem("Token-Zähler (7 Tage, Monat)", null, (_, _) => actions.SetTokenCounter(!actions.TokenCounterEnabled))
        {
            ToolTipText = "Zählt die Output-Tokens aus den lokalen Claude-Code-Logs dieses Rechners, über alle Konten. Details beim Zeigen auf die Zeile.",
        };
        var lines = new Forms.ToolStripMenuItem("Zeilen-Zähler (Code, 7 Tage, Monat)", null, (_, _) => actions.SetLineCounter(!actions.LineCounterEnabled))
        {
            ToolTipText = "Zählt die von Claude Code ausgeführten Dateiänderungen aus den lokalen Logs: hinzugefügte und entfernte Zeilen. Abgelehnte Änderungen und Änderungen per Shell-Befehl zählen nicht.",
        };
        var activity = new Forms.ToolStripMenuItem("Aktivität (Sitzungen, Subagents)", null, (_, _) => actions.SetActivity(!actions.ActivityEnabled))
        {
            ToolTipText = "Zeigt, wie viele Claude-Code-Sitzungen und Subagents auf diesem Rechner gerade arbeiten, mit Diagramm der letzten 3 Stunden.",
        };
        menu.Items.AddRange([
            toggle,
            clickThrough,
            opacity,
            account,
            new Forms.ToolStripSeparator(),
            autostart,
            fallback,
            tokens,
            lines,
            activity,
            new Forms.ToolStripSeparator(),
            new Forms.ToolStripMenuItem("Einstellungen öffnen", null, (_, _) => actions.OpenSettings()),
            AboutMenu(),
            new Forms.ToolStripMenuItem("Beenden", null, (_, _) => actions.Exit()),
        ]);
        menu.Opening += (_, _) =>
        {
            RebuildAccountMenu(account);
            clickThrough.Checked = actions.ClickThrough;
            autostart.Checked = actions.AutostartEnabled;
            fallback.Checked = actions.FallbackEnabled;
            tokens.Checked = actions.TokenCounterEnabled;
            lines.Checked = actions.LineCounterEnabled;
            activity.Checked = actions.ActivityEnabled;
            foreach (Forms.ToolStripMenuItem item in opacity.DropDownItems)
            {
                item.Checked = Math.Abs((int)item.Tag! - actions.Opacity * 100) < 0.5;
            }
        };

        icon = new Forms.NotifyIcon { Icon = image, Text = "Claude Usage", ContextMenuStrip = menu, Visible = true };
        icon.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
            {
                actions.ToggleVisible();
            }
        };
    }

    public string Tooltip
    {
        set => icon.Text = value.Length <= 63 ? value : value[..63];
    }

    /// <summary>Active session, one entry per known account, all. Rebuilt on every opening: accounts appear over time.</summary>
    private void RebuildAccountMenu(Forms.ToolStripMenuItem account)
    {
        var previous = account.DropDownItems.Cast<Forms.ToolStripItem>().ToArray();
        account.DropDownItems.Clear();
        foreach (var item in previous)
        {
            item.Dispose();
        }

        account.DropDownItems.Add(ViewItem("Aktive Session", AccountViews.Active));
        var known = actions.KnownAccounts;
        if (known.Count == 0)
        {
            return;
        }

        account.DropDownItems.Add(new Forms.ToolStripSeparator());
        foreach (var (id, label) in known)
        {
            account.DropDownItems.Add(ViewItem(label, id));
        }

        account.DropDownItems.Add(new Forms.ToolStripSeparator());
        account.DropDownItems.Add(ViewItem("Alle anzeigen", AccountViews.All));
    }

    private Forms.ToolStripMenuItem ViewItem(string text, string view) =>
        new(text, null, (_, _) => actions.SetAccountView(view)) { Checked = actions.AccountView == view };

    /// <summary>Version, author and links; each link opens the default browser.</summary>
    private static Forms.ToolStripMenuItem AboutMenu()
    {
        var version = typeof(TrayIcon).Assembly.GetName().Version ?? new Version(0, 0, 0);
        var about = new Forms.ToolStripMenuItem("Über");
        about.DropDownItems.Add(new Forms.ToolStripMenuItem($"Claude Usage Overlay {version.Major}.{version.Minor}.{version.Build}") { Enabled = false });
        about.DropDownItems.Add(new Forms.ToolStripSeparator());
        foreach (var (text, url) in AboutLinks)
        {
            about.DropDownItems.Add(new Forms.ToolStripMenuItem(text, null, (_, _) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })));
        }

        return about;
    }

    private static readonly (string Text, string Url)[] AboutLinks =
    [
        ("Von Holger Kreißl", "https://bilanzdeszufalls.de/autor.html"),
        ("Buch: Die Bilanz des Zufalls", "https://bilanzdeszufalls.de/"),
        ("LinkedIn", "https://www.linkedin.com/in/kreissl/"),
        ("X (Twitter)", "https://x.com/dixus"),
        ("Instagram", "https://www.instagram.com/_dixus"),
        ("Quellcode auf GitHub", "https://github.com/dixus/claude-usage-overlay"),
    ];

    /// <summary>Balloon notification from the tray icon.</summary>
    public void Notify(string text) => icon.ShowBalloonTip(5000, "Claude Usage Overlay", text, Forms.ToolTipIcon.Info);

    /// <summary>Shows the tray menu at the cursor (right-click on the overlay).</summary>
    public void ShowMenuAtCursor() => icon.ContextMenuStrip!.Show(Forms.Cursor.Position);

    public void Dispose()
    {
        icon.Visible = false;
        icon.ContextMenuStrip?.Dispose();
        icon.Dispose();
        image.Dispose();
    }

    /// <summary>Two small bars, drawn at runtime so the repo needs no binary icon.</summary>
    private static Icon DrawIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);
            using var background = new SolidBrush(Color.FromArgb(0x1A, 0x1B, 0x1F));
            graphics.FillEllipse(background, 0, 0, 31, 31);
            using var track = new SolidBrush(Color.FromArgb(0x60, 0x80, 0x80, 0x80));
            using var blue = new SolidBrush(Color.FromArgb(0x8A, 0xA4, 0xC8));
            using var orange = new SolidBrush(Color.FromArgb(0xD9, 0x77, 0x57));
            graphics.FillRectangle(track, 6, 9, 20, 5);
            graphics.FillRectangle(orange, 6, 9, 13, 5);
            graphics.FillRectangle(track, 6, 18, 20, 5);
            graphics.FillRectangle(blue, 6, 18, 7, 5);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var temporary = Icon.FromHandle(handle);
            return (Icon)temporary.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(handle);
        }
    }
}
