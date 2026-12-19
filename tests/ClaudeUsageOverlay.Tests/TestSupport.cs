using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>A throwaway directory pair for data and Claude config, deleted on dispose.</summary>
internal sealed class TempDirectories : IDisposable
{
    public TempDirectories()
    {
        Root = Path.Combine(Path.GetTempPath(), "cuo-tests", Guid.NewGuid().ToString("N"));
        Paths = new AppPaths(Path.Combine(Root, "data"), Path.Combine(Root, "claude"));
        Directory.CreateDirectory(Paths.DataDirectory);
        Directory.CreateDirectory(Paths.ClaudeDirectory);
    }

    public string Root { get; }

    public AppPaths Paths { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // Best effort; the OS cleans the temp folder eventually.
        }
    }
}

internal static class Fixtures
{
    public static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
}
