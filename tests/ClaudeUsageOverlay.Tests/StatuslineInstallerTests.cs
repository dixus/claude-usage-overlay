using System.Text;
using System.Text.Json.Nodes;
using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

public class StatuslineInstallerTests
{
    private const string Exe = @"C:\Tools\claude-usage-overlay.exe";

    private static JsonObject ReadSettings(AppPaths paths) => (JsonObject)JsonNode.Parse(File.ReadAllText(paths.ClaudeSettingsFile))!;

    [Fact]
    public void WithoutSettingsFile_InstallCreatesItAndUninstallRemovesIt()
    {
        using var directories = new TempDirectories();
        var installer = new StatuslineInstaller(directories.Paths);

        Assert.Equal(InstallOutcome.Installed, installer.Install(Exe));
        var statusLine = ReadSettings(directories.Paths)["statusLine"]!;
        Assert.Equal("command", statusLine["type"]!.GetValue<string>());
        Assert.Equal("\"C:/Tools/claude-usage-overlay.exe\" --statusline", statusLine["command"]!.GetValue<string>());

        Assert.Equal(UninstallOutcome.RestoredExactly, installer.Uninstall());
        Assert.False(File.Exists(directories.Paths.ClaudeSettingsFile));
        Assert.False(File.Exists(directories.Paths.InstallStateFile));
    }

    [Theory]
    [InlineData("{\n  \"theme\": \"dark\",\n  \"hooks\": {\"SessionStart\": []}\n}\n")]
    [InlineData("{\r\n    \"theme\":   \"dunkel – ü\",\r\n    \"x\": 1.50\r\n}")]
    [InlineData("{\"model\":\"opus\",\"statusLine\":{\"type\":\"command\",\"command\":\"bash ~/.claude/line.sh 'a b'\",\"padding\":0}}")]
    public void InstallThenUninstall_RestoresSettingsByteForByte(string original)
    {
        using var directories = new TempDirectories();
        var originalBytes = Encoding.UTF8.GetBytes(original);
        File.WriteAllBytes(directories.Paths.ClaudeSettingsFile, originalBytes);
        var installer = new StatuslineInstaller(directories.Paths);

        installer.Install(Exe);
        Assert.NotEqual(originalBytes, File.ReadAllBytes(directories.Paths.ClaudeSettingsFile));
        Assert.Equal(UninstallOutcome.RestoredExactly, installer.Uninstall());

        Assert.Equal(originalBytes, File.ReadAllBytes(directories.Paths.ClaudeSettingsFile));
        Assert.False(File.Exists(directories.Paths.SettingsBackupFile));
    }

    [Fact]
    public void ExistingStatusline_IsWrappedAndOtherSettingsAndPropertiesSurvive()
    {
        using var directories = new TempDirectories();
        File.WriteAllText(directories.Paths.ClaudeSettingsFile,
            "{\"theme\":\"dark\",\"statusLine\":{\"type\":\"command\",\"command\":\"node 'my line.js' --name \\\"it's\\\"\",\"padding\":2}}");

        Assert.Equal(InstallOutcome.InstalledWrapped, new StatuslineInstaller(directories.Paths).Install(Exe));

        var settings = ReadSettings(directories.Paths);
        Assert.Equal("dark", settings["theme"]!.GetValue<string>());
        Assert.Equal(2, settings["statusLine"]!["padding"]!.GetValue<int>());
        Assert.Equal(
            "\"C:/Tools/claude-usage-overlay.exe\" --statusline --wrap 'node '\\''my line.js'\\'' --name \"it'\\''s\"'",
            settings["statusLine"]!["command"]!.GetValue<string>());
    }

    [Fact]
    public void SecondInstall_ReportsAlreadyInstalledAndDoesNotWrapItself()
    {
        using var directories = new TempDirectories();
        var installer = new StatuslineInstaller(directories.Paths);
        installer.Install(Exe);
        var afterFirst = File.ReadAllBytes(directories.Paths.ClaudeSettingsFile);

        Assert.Equal(InstallOutcome.AlreadyInstalled, installer.Install(Exe));
        Assert.Equal(afterFirst, File.ReadAllBytes(directories.Paths.ClaudeSettingsFile));
    }

    [Fact]
    public void InvalidSettings_AreLeftUntouched()
    {
        using var directories = new TempDirectories();
        File.WriteAllText(directories.Paths.ClaudeSettingsFile, "{ broken");

        Assert.Equal(InstallOutcome.InvalidSettings, new StatuslineInstaller(directories.Paths).Install(Exe));
        Assert.Equal("{ broken", File.ReadAllText(directories.Paths.ClaudeSettingsFile));
        Assert.False(File.Exists(directories.Paths.InstallStateFile));
    }

    [Fact]
    public void SettingsEditedAfterInstall_UninstallRestoresOnlyTheStatusLine()
    {
        using var directories = new TempDirectories();
        File.WriteAllText(directories.Paths.ClaudeSettingsFile, "{\"statusLine\":{\"type\":\"command\",\"command\":\"old\"}}");
        var installer = new StatuslineInstaller(directories.Paths);
        installer.Install(Exe);
        var settings = ReadSettings(directories.Paths);
        settings["theme"] = "light";
        File.WriteAllText(directories.Paths.ClaudeSettingsFile, settings.ToJsonString());

        Assert.Equal(UninstallOutcome.RestoredStatusLineOnly, installer.Uninstall());

        var restored = ReadSettings(directories.Paths);
        Assert.Equal("light", restored["theme"]!.GetValue<string>());
        Assert.Equal("old", restored["statusLine"]!["command"]!.GetValue<string>());
    }

    [Fact]
    public void Uninstall_WithoutInstall_ReportsNotInstalled()
    {
        using var directories = new TempDirectories();

        Assert.Equal(UninstallOutcome.NotInstalled, new StatuslineInstaller(directories.Paths).Uninstall());
    }

    [Fact]
    public void GeneratedWrapCommand_RunsTheOriginalCommandThroughGitBash()
    {
        // Claude Code itself requires Git Bash on Windows, so it is a valid precondition here.
        Assert.NotNull(ShellRunner.FindGitBash());
        var original = "read -r line; echo \"wrapped:$line\" 'it'\\''s'";
        var command = StatuslineInstaller.BuildCommand("unused.exe", original);
        // What Bash hands to the exe as the --wrap argument is the original command, unchanged:
        var wrapArgument = new ShellRunner(TimeSpan.FromSeconds(10)).Run($"printf %s {command[(command.IndexOf("--wrap ", StringComparison.Ordinal) + 7)..]}", "");
        Assert.Equal(original, wrapArgument);

        Assert.Equal("wrapped:hello it's\n", new ShellRunner(TimeSpan.FromSeconds(10)).Run(wrapArgument, "hello\n"));
    }
}
