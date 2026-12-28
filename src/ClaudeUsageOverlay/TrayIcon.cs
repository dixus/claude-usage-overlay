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
    string Language { get; }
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
    void SetLanguage(string language);
    void OpenSettings();
    void Exit();
}

internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon icon;
    private readonly Icon image;
    private readonly ITrayActions actions;
    private readonly Texts texts;

    public TrayIcon(ITrayActions actions, Texts texts)
    {
        this.actions = actions;
        this.texts = texts;
        image = DrawIcon();
        var menu = new Forms.ContextMenuStrip();
        var toggle = new Forms.ToolStripMenuItem(texts.MenuToggle, null, (_, _) => actions.ToggleVisible()) { Font = new Font(Forms.Control.DefaultFont, FontStyle.Bold) };
        var clickThrough = new Forms.ToolStripMenuItem(texts.MenuClickThrough, null, (_, _) => actions.SetClickThrough(!actions.ClickThrough));
        var opacity = new Forms.ToolStripMenuItem(texts.MenuOpacity);
        foreach (var percent in new[] { 40, 60, 80, 90, 100 })
        {
            opacity.DropDownItems.Add(new Forms.ToolStripMenuItem(texts.Percent(percent), null, (_, _) => actions.SetOpacity(percent / 100.0)) { Tag = percent });
        }

        var account = new Forms.ToolStripMenuItem(texts.MenuAccount);
        // Named in both languages, so it can be found from the wrong one.
        var language = new Forms.ToolStripMenuItem("Sprache / Language");
        foreach (var (text, code) in new[] { (texts.MenuAutomaticLanguage, Texts.Automatic), ("Deutsch", Texts.GermanCode), ("English", Texts.EnglishCode) })
        {
            language.DropDownItems.Add(new Forms.ToolStripMenuItem(text, null, (_, _) => actions.SetLanguage(code)) { Tag = code });
        }

        var autostart = new Forms.ToolStripMenuItem(texts.MenuAutostart, null, (_, _) => actions.SetAutostart(!actions.AutostartEnabled));
        var fallback = new Forms.ToolStripMenuItem(texts.MenuFallback, null, (_, _) => actions.SetFallback(!actions.FallbackEnabled))
        {
            ToolTipText = texts.MenuFallbackHint,
        };
        var tokens = new Forms.ToolStripMenuItem(texts.MenuTokens, null, (_, _) => actions.SetTokenCounter(!actions.TokenCounterEnabled))
        {
            ToolTipText = texts.MenuTokensHint,
        };
        var lines = new Forms.ToolStripMenuItem(texts.MenuLines, null, (_, _) => actions.SetLineCounter(!actions.LineCounterEnabled))
        {
            ToolTipText = texts.MenuLinesHint,
        };
        var activity = new Forms.ToolStripMenuItem(texts.MenuActivity, null, (_, _) => actions.SetActivity(!actions.ActivityEnabled))
        {
            ToolTipText = texts.MenuActivityHint,
        };
        menu.Items.AddRange([
            toggle,
            clickThrough,
            opacity,
            account,
            language,
            new Forms.ToolStripSeparator(),
            autostart,
            fallback,
            tokens,
            lines,
            activity,
            new Forms.ToolStripSeparator(),
            new Forms.ToolStripMenuItem(texts.MenuSettings, null, (_, _) => actions.OpenSettings()),
            AboutMenu(),
            new Forms.ToolStripMenuItem(texts.MenuExit, null, (_, _) => actions.Exit()),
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
            foreach (Forms.ToolStripMenuItem item in language.DropDownItems)
            {
                item.Checked = (string)item.Tag! == actions.Language;
            }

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

        account.DropDownItems.Add(ViewItem(texts.MenuActiveSession, AccountViews.Active));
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
        account.DropDownItems.Add(ViewItem(texts.MenuAllAccounts, AccountViews.All));
    }

    private Forms.ToolStripMenuItem ViewItem(string text, string view) =>
        new(text, null, (_, _) => actions.SetAccountView(view)) { Checked = actions.AccountView == view };

    /// <summary>Version, author and links; each link opens the default browser.</summary>
    private Forms.ToolStripMenuItem AboutMenu()
    {
        var version = typeof(TrayIcon).Assembly.GetName().Version ?? new Version(0, 0, 0);
        var about = new Forms.ToolStripMenuItem(texts.MenuAbout);
        about.DropDownItems.Add(new Forms.ToolStripMenuItem($"Claude Usage Overlay {version.Major}.{version.Minor}.{version.Build}") { Enabled = false });
        about.DropDownItems.Add(new Forms.ToolStripSeparator());
        foreach (var (text, url) in texts.AboutLinks)
        {
            about.DropDownItems.Add(new Forms.ToolStripMenuItem(text, null, (_, _) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })));
        }

        return about;
    }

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
