using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ClaudeUsageOverlay.Core;
using Microsoft.Win32;

namespace ClaudeUsageOverlay;

internal static class OverlayApplication
{
    public static int Run()
    {
        using var instance = new Mutex(true, @"Local\ClaudeUsageOverlay", out var isFirst);
        using var showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ClaudeUsageOverlay.Show");
        if (!isFirst)
        {
            // A second start (double-click on the exe) hands over to the running instance.
            showRequest.Set();
            return 0;
        }

        // A few bars updated once a second do not need the GPU. With hardware rendering the display
        // driver alone added about 70 MB private bytes and 40 threads to the process (see findings).
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        using var controller = new OverlayController(application, AppPaths.FromEnvironment());
        controller.Start(showRequest);
        application.Run();
        return 0;
    }
}

/// <summary>
/// Wires cache file, config, window and tray together. The cache is watched for changes;
/// the countdown is recomputed locally once a second without fetching anything.
/// </summary>
internal sealed class OverlayController(Application application, AppPaths paths) : ITrayActions, IDisposable
{
    private const int HotkeyId = 0x5543;

    private readonly CacheStore cache = new(paths.CacheFile);
    private readonly ActivityLog log = new(paths.LogFile, TimeProvider.System);
    private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer debounce = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private OverlayConfig config = new();
    private Texts texts = Texts.English;
    private OverlayWindow window = null!;
    private TrayIcon tray = null!;
    private FallbackPoller fallback = null!;
    private TokenCounter tokenCounter = null!;
    private ActivityTracker activityTracker = null!;
    private FileSystemWatcher? watcher;
    private RegisteredWaitHandle? showRequestWait;
    private UsageSnapshot? snapshot;
    private IReadOnlyList<UsageSnapshot> accounts = [];
    private readonly Dictionary<string, UsageTrend> trends = new();
    private DateTimeOffset? cacheWriteTime;
    private bool hotkeyRegistered;
    private string? registeredHotkey;

    public bool OverlayVisible => window.IsVisible;
    public bool ClickThrough => config.ClickThrough;
    public bool AutostartEnabled => Autostart.IsEnabled;
    public bool FallbackEnabled => config.FallbackEnabled;
    public bool TokenCounterEnabled => config.TokenCounterEnabled;
    public bool LineCounterEnabled => config.LineCounterEnabled;
    public bool ActivityEnabled => config.ActivityEnabled;
    public double Opacity => config.Opacity;
    public string Language => config.Language;
    public IReadOnlyList<(string Id, string Label)> KnownAccounts => AccountViews.Known(config, accounts);
    public string AccountView => config.AccountView;

    public void Start(WaitHandle showRequest)
    {
        Directory.CreateDirectory(paths.DataDirectory);
        config = OverlayConfig.Load(paths.ConfigFile);
        texts = Texts.For(config);
        var firstStart = !File.Exists(paths.ConfigFile);
        if (firstStart)
        {
            SaveConfig(config);
        }

        window = new OverlayWindow { Opacity = config.Opacity, ClickThrough = config.ClickThrough, Left = -32000, Top = -32000 };
        window.Moved += SavePosition;
        window.MenuRequested += () => tray.ShowMenuAtCursor();
        window.CycleRequested += () => SetAccountView(AccountViews.Next(config.AccountView, KnownAccounts));
        tray = new TrayIcon(this, texts);
        fallback = new FallbackPoller(cache, paths, log, TimeProvider.System, FallbackPoller.DefaultHandler());
        tokenCounter = new TokenCounter(paths, log, TimeProvider.System, TimeZoneInfo.Local);
        activityTracker = new ActivityTracker(paths, log, TimeProvider.System, ActivityTracker.ProcessStart);

        var handle = new WindowInteropHelper(window).EnsureHandle();
        HwndSource.FromHwnd(handle)!.AddHook(WindowProc);
        RegisterHotkey();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        ReloadCache();
        Refresh();
        if (config.Visible)
        {
            ShowAtSavedPosition();
        }

        watcher = new FileSystemWatcher(paths.DataDirectory, "*.json")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            EnableRaisingEvents = true,
        };
        watcher.Changed += OnFileEvent;
        watcher.Created += OnFileEvent;
        watcher.Renamed += OnFileEvent;
        debounce.Tick += (_, _) =>
        {
            debounce.Stop();
            ReloadConfig();
            ReloadCache();
            Refresh();
        };
        tick.Tick += (_, _) =>
        {
            // Safety net for missed watcher events: a stat per second is cheap.
            if (cache.LastWriteTime() != cacheWriteTime)
            {
                ReloadCache();
            }

            Refresh();
            if (config.FallbackEnabled)
            {
                // Runs on the thread pool; the cache write comes back through the file watcher.
                _ = fallback.PollIfDueAsync(snapshot?.OldestValueAt);
            }

            if (config.TokenCounterEnabled || config.LineCounterEnabled)
            {
                // Also on the thread pool; the next tick draws the new totals.
                _ = tokenCounter.ScanIfDueAsync();
            }

            if (config.ActivityEnabled)
            {
                _ = activityTracker.PollIfDueAsync();
            }
        };
        tick.Start();
        showRequestWait = ThreadPool.RegisterWaitForSingleObject(showRequest, (_, _) => application.Dispatcher.BeginInvoke(OnShowRequested), null, Timeout.Infinite, false);
        log.Write(ActivityLog.Source.Overlay, "started");
        if (firstStart && config.FallbackEnabled)
        {
            // The default source talks to the network with the user's token; say so once, up front.
            tray.Notify(texts.FirstStartNotice);
        }
    }

    public void ToggleVisible()
    {
        if (window.IsVisible)
        {
            window.Hide();
        }
        else
        {
            ShowAtSavedPosition();
        }

        SaveConfig(config with { Visible = window.IsVisible });
    }

    public void SetClickThrough(bool enabled)
    {
        window.ClickThrough = enabled;
        SaveConfig(config with { ClickThrough = enabled });
    }

    public void SetAutostart(bool enabled) => Autostart.Set(enabled);

    public void SetFallback(bool enabled)
    {
        if (enabled)
        {
            // Switching it on again also clears a self-disabling after a bad answer.
            fallback.Reset();
        }

        SaveConfig(config with { FallbackEnabled = enabled });
    }

    public void SetTokenCounter(bool enabled)
    {
        SaveConfig(config with { TokenCounterEnabled = enabled });
        Refresh();
    }

    public void SetLineCounter(bool enabled)
    {
        SaveConfig(config with { LineCounterEnabled = enabled });
        Refresh();
    }

    public void SetActivity(bool enabled)
    {
        SaveConfig(config with { ActivityEnabled = enabled });
        Refresh();
    }

    public void SetOpacity(double opacity)
    {
        window.Opacity = Math.Clamp(opacity, OverlayConfig.MinimumOpacity, 1);
        SaveConfig(config with { Opacity = window.Opacity });
    }

    public void SetLanguage(string language)
    {
        SaveConfig(config with { Language = language });
        // After the click has been handled: this replaces the menu the click came from.
        application.Dispatcher.BeginInvoke(ApplyLanguage);
    }

    public void SetAccountView(string view)
    {
        SaveConfig(config with { AccountView = view });
        Refresh();
    }

    public void OpenSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo(paths.ConfigFile) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // No program is associated with .json files.
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{paths.ConfigFile}\"") { UseShellExecute = false });
        }
    }

    public void Exit()
    {
        log.Write(ActivityLog.Source.Overlay, "stopped");
        application.Shutdown();
    }

    public void Dispose()
    {
        tick.Stop();
        debounce.Stop();
        showRequestWait?.Unregister(null);
        watcher?.Dispose();
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        if (hotkeyRegistered)
        {
            NativeMethods.UnregisterHotKey(window.Handle, HotkeyId);
        }

        fallback?.Dispose();
        tray?.Dispose();
    }

    /// <summary>The tray menu is built once per language; everything else takes the texts on the next redraw.</summary>
    private void ApplyLanguage()
    {
        var updated = Texts.For(config);
        if (updated == texts)
        {
            return;
        }

        texts = updated;
        tray.Dispose();
        tray = new TrayIcon(this, texts);
        Refresh();
    }

    private void Refresh()
    {
        var blocks = AccountViews.Resolve(config, snapshot, accounts);
        var states = DisplayModel.BuildBlocks(blocks, TimeProvider.System.GetUtcNow(), config, TimeZoneInfo.Local, texts, s => trends.TryGetValue(TrendKey(s), out var trend) ? trend.ExhaustsAt() : null);
        var tokens = config.TokenCounterEnabled ? TokenDisplay.Build(tokenCounter.History, DateOnly.FromDateTime(DateTime.Now), texts) : null;
        var lines = config.LineCounterEnabled ? LineDisplay.Build(tokenCounter.History, DateOnly.FromDateTime(DateTime.Now), texts) : null;
        var activity = config.ActivityEnabled ? ActivityDisplay.Build(activityTracker.State, TimeProvider.System.GetUtcNow(), TimeZoneInfo.Local, texts) : null;
        window.Render(states, tokens, lines, activity, texts);
        tray.Tooltip = DisplayModel.Tooltip(states[0]);
    }

    private void ReloadCache()
    {
        cacheWriteTime = cache.LastWriteTime();
        snapshot = cache.TryRead();
        // The per-account copies are written in the same breath as usage.json, so its write time covers both.
        accounts = cache.ReadAccounts();
        foreach (var sample in accounts.Prepend(snapshot).OfType<UsageSnapshot>())
        {
            // The same snapshot may arrive twice (usage.json and its account copy); Record ignores repeats.
            if (!trends.TryGetValue(TrendKey(sample), out var trend))
            {
                trends[TrendKey(sample)] = trend = new UsageTrend();
            }

            trend.Record(sample.FetchedAt, sample.FiveHour);
        }
    }

    private static string TrendKey(UsageSnapshot snapshot) => snapshot.Account?.Id ?? "";

    private void ReloadConfig()
    {
        var loaded = OverlayConfig.Load(paths.ConfigFile);
        if (loaded == config)
        {
            return;
        }

        config = loaded;
        window.Opacity = config.Opacity;
        window.ClickThrough = config.ClickThrough;
        RegisterHotkey();
        ApplyLanguage();
    }

    private void SaveConfig(OverlayConfig updated)
    {
        config = updated;
        try
        {
            config.Save(paths.ConfigFile);
        }
        catch (IOException)
        {
            log.Write(ActivityLog.Source.Overlay, "config-save-failed");
        }
    }

    private void OnFileEvent(object sender, FileSystemEventArgs args)
    {
        if (args.Name is { } name && (name.StartsWith("usage.", StringComparison.Ordinal) || name == "config.json"))
        {
            application.Dispatcher.BeginInvoke(() =>
            {
                debounce.Stop();
                debounce.Start();
            });
        }
    }

    private void ShowAtSavedPosition()
    {
        window.Show();
        window.UpdateLayout();
        var size = NativeMethods.GetWindowRect(window.Handle);
        var (x, y) = Placement.Resolve(config.Position, size.Width, size.Height, NativeMethods.Monitors());
        NativeMethods.MoveWindow(window.Handle, x, y);
    }

    private void SavePosition()
    {
        var rect = NativeMethods.GetWindowRect(window.Handle);
        SaveConfig(config with { Position = new WindowPosition(rect.Left, rect.Top, NativeMethods.MonitorName(window.Handle)) });
    }

    /// <summary>After a monitor was removed or rearranged, pull the window back where it can be seen.</summary>
    private void EnsureOnScreen()
    {
        if (!window.IsVisible)
        {
            return;
        }

        var rect = NativeMethods.GetWindowRect(window.Handle);
        var monitors = NativeMethods.Monitors();
        if (!Placement.IsVisible(rect, monitors))
        {
            var (x, y) = Placement.Resolve(config.Position, rect.Width, rect.Height, monitors);
            NativeMethods.MoveWindow(window.Handle, x, y);
            log.Write(ActivityLog.Source.Overlay, "repositioned");
        }
    }

    /// <summary>Another instance was started: make sure the window is on screen and say so.</summary>
    private void OnShowRequested()
    {
        if (!window.IsVisible)
        {
            ShowAtSavedPosition();
            SaveConfig(config with { Visible = true });
        }
        else
        {
            EnsureOnScreen();
        }

        tray.Notify(texts.AlreadyRunning(config.Hotkey));
        log.Write(ActivityLog.Source.Overlay, "show-requested");
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs args) =>
        application.Dispatcher.BeginInvoke(DispatcherPriority.Background, EnsureOnScreen);

    private void RegisterHotkey()
    {
        if (registeredHotkey == config.Hotkey)
        {
            return;
        }

        if (hotkeyRegistered)
        {
            NativeMethods.UnregisterHotKey(window.Handle, HotkeyId);
            hotkeyRegistered = false;
        }

        registeredHotkey = config.Hotkey;
        if (HotkeyParser.Parse(config.Hotkey) is { } hotkey)
        {
            hotkeyRegistered = NativeMethods.RegisterHotKey(window.Handle, HotkeyId, hotkey.Modifiers | NativeMethods.ModNoRepeat, hotkey.VirtualKey);
        }

        if (!hotkeyRegistered)
        {
            log.Write(ActivityLog.Source.Overlay, "hotkey-unavailable");
        }
    }

    private IntPtr WindowProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (message)
        {
            case NativeMethods.WmHotkey when wParam.ToInt32() == HotkeyId:
                ToggleVisible();
                handled = true;
                break;
            case NativeMethods.WmDpiChanged or NativeMethods.WmDisplayChange:
                application.Dispatcher.BeginInvoke(DispatcherPriority.Background, EnsureOnScreen);
                break;
        }

        return IntPtr.Zero;
    }
}
