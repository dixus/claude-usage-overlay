using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

public class StatuslineModeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 8, 40, 0, TimeSpan.Zero);

    private sealed class RecordingShell(Func<string, string, string> behaviour) : IShellRunner
    {
        public List<(string Command, string Input)> Calls { get; } = [];

        public string Run(string command, string standardInput)
        {
            Calls.Add((command, standardInput));
            return behaviour(command, standardInput);
        }
    }

    private static (int ExitCode, string Output) Run(TempDirectories directories, string payload, string? wrap = null, IShellRunner? shell = null)
    {
        var output = new StringWriter();
        var cache = new CacheStore(directories.Paths.CacheFile);
        var mode = new StatuslineMode(cache, shell ?? new RecordingShell((_, _) => throw new InvalidOperationException()), new FixedClock(Now), directories.Paths.ClaudeStateFile, () => Texts.German);
        var exitCode = mode.Run(new StringReader(payload), output, wrap);
        return (exitCode, output.ToString());
    }

    [Fact]
    public void PayloadWithRateLimits_UpdatesCacheAndPrintsOwnLine()
    {
        using var directories = new TempDirectories();
        var cache = new CacheStore(directories.Paths.CacheFile);

        var (exitCode, output) = Run(directories, Fixtures.Read("statusline-with-rate-limits.json"));

        Assert.Equal(0, exitCode);
        Assert.Equal(42, cache.TryRead()!.FiveHour!.UsedPct);
        Assert.Equal("5h 42% (4h 00m) · 7d 15% (9h 20m)", output);
        // No .claude.json here: the snapshot has no account and there is no per-account copy.
        Assert.Null(cache.TryRead()!.Account);
        Assert.Equal(["usage.json"], Directory.GetFiles(directories.Paths.DataDirectory).Select(Path.GetFileName));
    }

    [Fact]
    public void SignedInOrganisation_IsStoredWithTheSnapshotAndPerAccount()
    {
        using var directories = new TempDirectories();
        ClaudeState.Write(directories.Paths, plan: "Ultra");
        var cache = new CacheStore(directories.Paths.CacheFile);

        Run(directories, Fixtures.Read("statusline-with-rate-limits.json"));

        Assert.Equal(new AccountInfo(ClaudeState.OrganizationId, "Ultra", "Test Org"), cache.TryRead()!.Account);
        Assert.Equal(cache.TryRead(), Assert.Single(cache.ReadAccounts()));
        Assert.True(File.Exists(cache.AccountFile(ClaudeState.OrganizationId)));
    }

    [Theory]
    [InlineData(ClaudeState.OrganizationId, true)]
    [InlineData("other-org", false)]
    public void ModelLimit_IsKeptFromTheSameAccountOnly(string cachedAccount, bool kept)
    {
        using var directories = new TempDirectories();
        ClaudeState.Write(directories.Paths, plan: "Ultra");
        var cache = new CacheStore(directories.Paths.CacheFile);
        var fable = new ScopedWindow("Fable", 95, Now.AddDays(1), Now.AddMinutes(-3));
        cache.Write(new UsageSnapshot(1, "oauth", Now.AddMinutes(-3), null, new UsageWindow(88, Now.AddDays(1)), new AccountInfo(cachedAccount, null, null), [fable]));

        Run(directories, Fixtures.Read("statusline-with-rate-limits.json"));

        var snapshot = cache.TryRead()!;
        Assert.Equal("statusline", snapshot.Source);
        Assert.Equal(kept ? [fable] : null, snapshot.Scoped);
        Assert.Equal(kept ? Now.AddMinutes(-3) : Now, snapshot.OldestValueAt);
    }

    [Fact]
    public void HalfWrittenStateFile_StillYieldsALineAndAnUntaggedSnapshot()
    {
        using var directories = new TempDirectories();
        File.WriteAllText(directories.Paths.ClaudeStateFile, "{\"oauthAccount\": {\"organizationUuid\": \"11");

        var (exitCode, output) = Run(directories, Fixtures.Read("statusline-with-rate-limits.json"));

        Assert.Equal(0, exitCode);
        Assert.StartsWith("5h 42%", output);
        Assert.Null(new CacheStore(directories.Paths.CacheFile).TryRead()!.Account);
    }

    [Fact]
    public void PayloadWithoutRateLimits_LeavesCacheByteForByteAndShowsCachedValues()
    {
        using var directories = new TempDirectories();
        var cache = new CacheStore(directories.Paths.CacheFile);
        Run(directories, Fixtures.Read("statusline-with-rate-limits.json"));
        var before = File.ReadAllBytes(cache.Path);

        var (exitCode, output) = Run(directories, Fixtures.Read("statusline-without-rate-limits.json"));

        Assert.Equal(0, exitCode);
        Assert.Equal(before, File.ReadAllBytes(cache.Path));
        Assert.StartsWith("5h 42%", output);
    }

    [Fact]
    public void NoPayloadAndNoCache_PrintsWaitingLineWithoutCreatingCache()
    {
        using var directories = new TempDirectories();
        var cache = new CacheStore(directories.Paths.CacheFile);

        var (exitCode, output) = Run(directories, Fixtures.Read("statusline-without-rate-limits.json"));

        Assert.Equal(0, exitCode);
        Assert.Equal("Claude-Usage: warte auf Daten", output);
        Assert.False(File.Exists(cache.Path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{garbage")]
    public void BrokenPayload_StillPrintsALineAndExitsZero(string payload)
    {
        using var directories = new TempDirectories();

        var (exitCode, output) = Run(directories, payload);

        Assert.Equal(0, exitCode);
        Assert.NotEmpty(output);
    }

    [Fact]
    public void UnwritableCache_StillPrintsALineAndExitsZero()
    {
        using var directories = new TempDirectories();
        // A directory where the cache file should be makes every write fail.
        Directory.CreateDirectory(directories.Paths.CacheFile);

        var (exitCode, output) = Run(directories, Fixtures.Read("statusline-with-rate-limits.json"));

        Assert.Equal(0, exitCode);
        Assert.NotEmpty(output);
    }

    [Fact]
    public void Wrap_PassesStdinThroughAndReturnsWrappedOutputUnchanged()
    {
        using var directories = new TempDirectories();
        var cache = new CacheStore(directories.Paths.CacheFile);
        var payload = Fixtures.Read("statusline-with-rate-limits.json");
        var shell = new RecordingShell((_, _) => "\u001b[32mmy line\u001b[0m\nsecond line\n");

        var (exitCode, output) = Run(directories, payload, "~/.claude/statusline.sh", shell);

        Assert.Equal(0, exitCode);
        Assert.Equal("\u001b[32mmy line\u001b[0m\nsecond line\n", output);
        Assert.Equal([("~/.claude/statusline.sh", payload)], shell.Calls);
        Assert.Equal(42, cache.TryRead()!.FiveHour!.UsedPct);
    }

    [Fact]
    public void FailingWrappedCommand_FallsBackToAFixedLine()
    {
        using var directories = new TempDirectories();
        var shell = new RecordingShell((_, _) => throw new TimeoutException());

        var (exitCode, output) = Run(directories, "{}", "slow-command", shell);

        Assert.Equal(0, exitCode);
        Assert.Equal(StatuslineMode.FallbackLine, output);
    }

    [Fact]
    public void OwnLine_LeavesOutWindowsWhoseResetHasPassed()
    {
        var snapshot = new UsageSnapshot(1, "statusline", Now.AddHours(-6), new UsageWindow(80, Now.AddMinutes(-5)), new UsageWindow(30, Now.AddDays(2)));

        Assert.Equal("7d 30% (2d 0h)", StatuslineMode.OwnLine(snapshot, Now, () => Texts.German));
        Assert.Equal("Claude-Usage: zurückgesetzt?", StatuslineMode.OwnLine(snapshot with { SevenDay = null }, Now, () => Texts.German));
    }

    [Fact]
    public void OwnLine_InactiveWindowHasNoCountdown()
    {
        var snapshot = new UsageSnapshot(1, "oauth", Now, new UsageWindow(0, null), new UsageWindow(99.6, Now.AddMinutes(90)));

        Assert.Equal("5h 0% · 7d 100% (1h 30m)", StatuslineMode.OwnLine(snapshot, Now, () => Texts.German));
    }
}
