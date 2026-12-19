namespace ClaudeUsageOverlay.Core;

/// <summary>File locations. Every path can be redirected by environment variable, which the tests use.</summary>
public sealed class AppPaths(string dataDirectory, string claudeDirectory)
{
    /// <summary>Overrides <c>%LOCALAPPDATA%\ClaudeUsageOverlay</c>.</summary>
    public const string DataDirectoryVariable = "CLAUDE_USAGE_OVERLAY_DIR";

    /// <summary>Claude Code's own override for <c>%USERPROFILE%\.claude</c>.</summary>
    public const string ClaudeConfigDirectoryVariable = "CLAUDE_CONFIG_DIR";

    public string DataDirectory { get; } = dataDirectory;
    public string ClaudeDirectory { get; } = claudeDirectory;

    public string CacheFile => Path.Combine(DataDirectory, "usage.json");
    public string ConfigFile => Path.Combine(DataDirectory, "config.json");
    public string LogFile => Path.Combine(DataDirectory, "overlay.log");
    public string InstallStateFile => Path.Combine(DataDirectory, "statusline-install.json");
    public string SettingsBackupFile => Path.Combine(DataDirectory, "settings.backup.json");
    public string TokenStateFile => Path.Combine(DataDirectory, "tokens-state.json");

    public string ClaudeSettingsFile => Path.Combine(ClaudeDirectory, "settings.json");
    public string ClaudeCredentialsFile => Path.Combine(ClaudeDirectory, ".credentials.json");
    public string ClaudeProjectsDirectory => Path.Combine(ClaudeDirectory, "projects");

    public static AppPaths FromEnvironment()
    {
        var dataDirectory = Environment.GetEnvironmentVariable(DataDirectoryVariable);
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            dataDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaudeUsageOverlay");
        }

        var claudeDirectory = Environment.GetEnvironmentVariable(ClaudeConfigDirectoryVariable);
        if (string.IsNullOrWhiteSpace(claudeDirectory))
        {
            claudeDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        }

        return new AppPaths(dataDirectory, claudeDirectory);
    }
}
