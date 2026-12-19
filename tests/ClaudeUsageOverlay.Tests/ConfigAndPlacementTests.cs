using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

public class OverlayConfigTests
{
    [Fact]
    public void MissingFile_GivesDefaults()
    {
        using var directories = new TempDirectories();

        var config = OverlayConfig.Load(directories.Paths.ConfigFile);

        Assert.Equal(new OverlayConfig(), config);
        Assert.False(config.FallbackEnabled);
        Assert.False(config.ClickThrough);
        Assert.Equal("Ctrl+Alt+U", config.Hotkey);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{\"opacity\": \"hoch\"}")]
    public void CorruptFile_GivesDefaults(string content)
    {
        using var directories = new TempDirectories();
        File.WriteAllText(directories.Paths.ConfigFile, content);

        Assert.Equal(new OverlayConfig(), OverlayConfig.Load(directories.Paths.ConfigFile));
    }

    [Fact]
    public void PartialFile_KeepsDefaultsForMissingValues()
    {
        using var directories = new TempDirectories();
        File.WriteAllText(directories.Paths.ConfigFile, "{\"opacity\": 0.8}");

        var config = OverlayConfig.Load(directories.Paths.ConfigFile);

        Assert.Equal(new OverlayConfig { Opacity = 0.8 }, config);
        Assert.True(config.Visible);
        Assert.Equal(70, config.WarningThreshold);
    }

    [Fact]
    public void SavedConfig_RoundTrips()
    {
        using var directories = new TempDirectories();
        var config = new OverlayConfig { Opacity = 0.55, ClickThrough = true, Position = new WindowPosition(-1200, 40, @"\\.\DISPLAY2"), FallbackEnabled = true };

        config.Save(directories.Paths.ConfigFile);

        Assert.Equal(config, OverlayConfig.Load(directories.Paths.ConfigFile));
        Assert.Contains("\"click_through\": true", File.ReadAllText(directories.Paths.ConfigFile));
    }

    [Fact]
    public void OutOfRangeValues_AreClampedOrReset()
    {
        using var directories = new TempDirectories();
        File.WriteAllText(directories.Paths.ConfigFile,
            "{ // hand-edited\n \"opacity\": 0.1, \"warning_threshold\": 95, \"critical_threshold\": 80, \"stale_after_minutes\": 0, \"hotkey\": \"\", }");

        var config = OverlayConfig.Load(directories.Paths.ConfigFile);

        Assert.Equal(0.4, config.Opacity);
        Assert.Equal(80, config.WarningThreshold);
        Assert.Equal(95, config.CriticalThreshold);
        Assert.Equal(10, config.StaleAfterMinutes);
        Assert.Equal("Ctrl+Alt+U", config.Hotkey);
    }
}

public class OverlayConfigAccountTests
{
    [Fact]
    public void AccountViewAndLabels_RoundTripAndCompareByContent()
    {
        using var directories = new TempDirectories();
        var config = new OverlayConfig { AccountView = "org-1", AccountLabels = new() { ["org-1"] = "Firma", ["org-2"] = "Privat" } };

        config.Save(directories.Paths.ConfigFile);
        var loaded = OverlayConfig.Load(directories.Paths.ConfigFile);

        Assert.Equal(config, loaded);
        Assert.Equal("Firma", loaded.AccountLabels["org-1"]);
        Assert.Contains("\"account_labels\": {", File.ReadAllText(directories.Paths.ConfigFile));
        Assert.NotEqual(config, config with { AccountLabels = new() { ["org-1"] = "Anders" } });
        Assert.Equal(new OverlayConfig(), new OverlayConfig { AccountLabels = new() });
    }

    [Theory]
    [InlineData("\"\"", "active")]
    [InlineData("\"all\"", "all")]
    [InlineData("\"../x\"", "active")]
    [InlineData("\"11111111-2222-3333-4444-555555555555\"", "11111111-2222-3333-4444-555555555555")]
    public void AccountView_IsNormalised(string json, string expected)
    {
        using var directories = new TempDirectories();
        File.WriteAllText(directories.Paths.ConfigFile, $"{{\"account_view\": {json}, \"account_labels\": null}}");

        var config = OverlayConfig.Load(directories.Paths.ConfigFile);

        Assert.Equal(expected, config.AccountView);
        Assert.Empty(config.AccountLabels);
    }
}

public class PlacementTests
{
    private static readonly MonitorArea Primary = new(@"\\.\DISPLAY1", new PixelRect(0, 0, 2560, 1392), true, 1.5);
    private static readonly MonitorArea Left = new(@"\\.\DISPLAY2", new PixelRect(-1920, 0, 1920, 1040), false, 1.0);

    [Fact]
    public void SavedPositionOnPresentMonitor_IsKept()
    {
        Assert.Equal((-1500, 300), Placement.Resolve(new WindowPosition(-1500, 300, @"\\.\DISPLAY2"), 330, 105, [Primary, Left]));
    }

    [Fact]
    public void SavedPositionOnRemovedMonitor_FallsBackToPrimaryTopRight()
    {
        Assert.Equal((2560 - 330 - 24, 24), Placement.Resolve(new WindowPosition(-1500, 300, @"\\.\DISPLAY2"), 330, 105, [Primary]));
    }

    [Fact]
    public void MostlyOffScreenPosition_FallsBack()
    {
        Assert.Equal((2206, 24), Placement.Resolve(new WindowPosition(2500, 1300, null), 330, 105, [Primary]));
    }

    [Fact]
    public void NoSavedPosition_GoesToPrimary()
    {
        Assert.Equal((2206, 24), Placement.Resolve(null, 330, 105, [Left, Primary]));
    }
}

public class HotkeyParserTests
{
    [Theory]
    [InlineData("Ctrl+Alt+U", HotkeyParser.ModControl | HotkeyParser.ModAlt, 'U')]
    [InlineData("strg + alt + u", HotkeyParser.ModControl | HotkeyParser.ModAlt, 'U')]
    [InlineData("Shift+Win+F9", HotkeyParser.ModShift | HotkeyParser.ModWin, 0x78)]
    [InlineData("Alt+1", HotkeyParser.ModAlt, '1')]
    public void ValidHotkeys(string text, uint modifiers, uint key)
    {
        Assert.Equal((modifiers, key), HotkeyParser.Parse(text));
    }

    [Theory]
    [InlineData("U")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+U+I")]
    [InlineData("Ctrl+Enter")]
    [InlineData("Ctrl+F25")]
    [InlineData("")]
    public void InvalidHotkeys(string text)
    {
        Assert.Null(HotkeyParser.Parse(text));
    }
}
