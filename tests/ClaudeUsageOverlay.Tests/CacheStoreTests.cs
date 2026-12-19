using System.Text.Json;
using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

public class CacheStoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 8, 40, 0, TimeSpan.Zero);

    [Fact]
    public void WrittenSnapshot_ReadsBackEqual()
    {
        using var directories = new TempDirectories();
        var cache = new CacheStore(directories.Paths.CacheFile);
        var snapshot = new UsageSnapshot(1, "statusline", Now, new UsageWindow(42, Now.AddHours(2)), new UsageWindow(14, Now.AddDays(3)));

        cache.Write(snapshot);

        Assert.Equal(snapshot, cache.TryRead());
    }

    [Fact]
    public void MissingWindow_IsWrittenAsExplicitNull()
    {
        using var directories = new TempDirectories();
        var cache = new CacheStore(directories.Paths.CacheFile);

        cache.Write(new UsageSnapshot(1, "oauth", Now, null, new UsageWindow(14, null)));

        using var document = JsonDocument.Parse(File.ReadAllText(cache.Path));
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("five_hour").ValueKind);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("seven_day").GetProperty("resets_at").ValueKind);
        Assert.Equal(1, document.RootElement.GetProperty("schema").GetInt32());
        Assert.Equal(14, document.RootElement.GetProperty("seven_day").GetProperty("used_pct").GetDouble());
    }

    [Fact]
    public void MissingFileAndMissingDirectory_ReadAsNull()
    {
        using var directories = new TempDirectories();

        Assert.Null(new CacheStore(directories.Paths.CacheFile).TryRead());
        Assert.Null(new CacheStore(Path.Combine(directories.Root, "nowhere", "usage.json")).TryRead());
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"schema\": 2, \"source\": \"statusline\", \"fetched_at\": \"2026-12-19T08:40:00Z\"}")]
    [InlineData("{\"schema\": 1, \"source\": \"statusline\", \"fetched_at\": \"yesterday\"}")]
    [InlineData("{\"schema\": 1, \"source\": \"statusline\", \"fetched_at\": \"2026-12-19T08:40:00Z\", \"five_hour\": {\"used_pct\": \"x\"}}")]
    public void CorruptFile_ReadsAsNull(string content)
    {
        using var directories = new TempDirectories();
        File.WriteAllText(directories.Paths.CacheFile, content);

        Assert.Null(new CacheStore(directories.Paths.CacheFile).TryRead());
    }

    [Fact]
    public void SnapshotWithAccount_IsAlsoKeptPerAccount()
    {
        using var directories = new TempDirectories();
        var cache = new CacheStore(directories.Paths.CacheFile);
        var snapshot = new UsageSnapshot(1, "statusline", Now, new UsageWindow(42, Now.AddHours(2)), null, new AccountInfo("org-1", "Ultra", "Privat"));

        cache.Write(snapshot);

        Assert.Equal(["usage.json", "usage.org-1.json"], Directory.GetFiles(directories.Paths.DataDirectory).Select(Path.GetFileName).Order());
        Assert.Equal(snapshot, cache.TryRead());
        Assert.Equal([snapshot], cache.ReadAccounts());
    }

    [Fact]
    public void ReadAccounts_SkipsBrokenMismatchedAndUntaggedFiles()
    {
        using var directories = new TempDirectories();
        var cache = new CacheStore(directories.Paths.CacheFile);
        var team = new UsageSnapshot(1, "statusline", Now, null, new UsageWindow(14, Now.AddDays(1)), new AccountInfo("org-team", "Team", null));
        cache.Write(team);
        cache.Write(new UsageSnapshot(1, "oauth", Now, new UsageWindow(1, null), null));
        File.WriteAllText(cache.AccountFile("broken"), "{");
        File.WriteAllText(cache.AccountFile("mismatch"), File.ReadAllText(cache.AccountFile("org-team")));

        Assert.Equal([team], cache.ReadAccounts());
        Assert.Null(cache.TryRead()!.Account);
    }

    [Fact]
    public void FileWithoutAccountField_ReadsWithNullAccount()
    {
        using var directories = new TempDirectories();
        File.WriteAllText(directories.Paths.CacheFile,
            "{\"schema\": 1, \"source\": \"statusline\", \"fetched_at\": \"2026-12-19T08:40:00Z\", \"five_hour\": {\"used_pct\": 42, \"resets_at\": null}, \"seven_day\": null}");

        var snapshot = new CacheStore(directories.Paths.CacheFile).TryRead();

        Assert.Equal(42, snapshot!.FiveHour!.UsedPct);
        Assert.Null(snapshot.Account);
    }

    [Fact]
    public void Write_LeavesNoTemporaryFilesBehind()
    {
        using var directories = new TempDirectories();
        var cache = new CacheStore(directories.Paths.CacheFile);

        for (var i = 0; i < 5; i++)
        {
            cache.Write(new UsageSnapshot(1, "statusline", Now, new UsageWindow(i, null), null));
        }

        Assert.Equal(["usage.json"], Directory.GetFiles(directories.Paths.DataDirectory).Select(Path.GetFileName));
    }

    [Fact]
    public void Write_SucceedsWhileAReaderHoldsTheFileOpen()
    {
        using var directories = new TempDirectories();
        var cache = new CacheStore(directories.Paths.CacheFile);
        cache.Write(new UsageSnapshot(1, "statusline", Now, new UsageWindow(1, null), null));

        using (new FileStream(cache.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            cache.Write(new UsageSnapshot(1, "statusline", Now, new UsageWindow(2, null), null));
        }

        Assert.Equal(2, cache.TryRead()!.FiveHour!.UsedPct);
    }
}
