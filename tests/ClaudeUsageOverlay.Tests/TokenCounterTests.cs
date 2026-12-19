using System.Text.Json;
using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay.Tests;

public sealed class TokenCounterTests : IDisposable
{
    private const string Secret = "a message that must never be stored";
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 19);

    private readonly TempDirectories directories = new();
    private readonly FixedClock clock = new(Now);
    private TokenCounter counter;

    public TokenCounterTests() => counter = NewCounter();

    public void Dispose() => directories.Dispose();

    [Fact]
    public async Task Sums_all_files_including_subagents()
    {
        Append("p/a.jsonl", Line("m1", output: 10, input: 1, cacheWrite: 2, cacheRead: 3));
        Append("p/a/subagents/b.jsonl", Line("m2", output: 5));

        await Scan();

        Assert.Equal(new TokenCounts(1, 15, 2, 3), counter.History!.Days[Today]);
    }

    [Fact]
    public async Task Repeated_lines_of_a_message_count_once_with_the_highest_numbers()
    {
        Append("p/a.jsonl", Line("m1", output: 7) + Line("m2", output: 1) + Line("m1", output: 400) + Line("m1", output: 400));

        await Scan();

        Assert.Equal(401, counter.History!.Days[Today].Output);
    }

    [Fact]
    public async Task Only_appended_lines_are_added_also_after_a_restart()
    {
        Append("p/a.jsonl", Line("m1", output: 10));
        await Scan();
        counter = NewCounter();
        Append("p/a.jsonl", Line("m1", output: 12) + Line("m2", output: 5));

        await Scan();

        Assert.Equal(17, counter.History!.Days[Today].Output);
    }

    [Fact]
    public async Task An_unfinished_line_is_counted_once_it_is_complete()
    {
        var line = Line("m1", output: 10);
        Append("p/a.jsonl", line[..40]);
        await Scan();
        Assert.Empty(counter.History!.Days);

        Append("p/a.jsonl", line[40..]);
        await Scan();

        Assert.Equal(10, counter.History!.Days[Today].Output);
    }

    [Fact]
    public async Task Totals_survive_deleted_logs()
    {
        Append("p/a.jsonl", Line("m1", output: 10));
        await Scan();
        File.Delete(LogPath("p/a.jsonl"));
        counter = NewCounter();

        await Scan();

        Assert.Equal(10, counter.History!.Days[Today].Output);
    }

    [Fact]
    public async Task A_temporarily_missing_projects_directory_does_not_count_twice()
    {
        Append("p/a.jsonl", Line("m1", output: 10));
        await Scan();
        var projects = directories.Paths.ClaudeProjectsDirectory;
        Directory.Move(projects, projects + "-away");
        await Scan();
        Directory.Move(projects + "-away", projects);

        await Scan();

        Assert.Equal(10, counter.History!.Days[Today].Output);
    }

    [Fact]
    public async Task Other_and_broken_lines_are_ignored()
    {
        Append("p/a.jsonl",
            "{\"type\":\"user\",\"message\":{\"content\":\"\\\"usage\\\" \\\"assistant\\\"\"}}\n"
            + "{\"type\":\"assistant\",\"usage\" broken\n\n"
            + "{\"type\":\"assistant\",\"message\":{\"usage\":null}}\n"
            + Line("m1", output: 10));

        await Scan();

        Assert.Equal(10, counter.History!.Days[Today].Output);
    }

    [Fact]
    public async Task Lines_longer_than_the_read_buffer_are_handled()
    {
        Append("p/a.jsonl", Line("m1", output: 10, text: new string('x', 700_000)) + Line("m2", output: 5));

        await Scan();

        Assert.Equal(15, counter.History!.Days[Today].Output);
    }

    [Fact]
    public async Task Days_follow_the_local_time_zone()
    {
        Append("p/a.jsonl", Line("m1", output: 10, timestamp: "2026-12-18T23:30:00.000Z"));

        await Scan();

        Assert.Equal(Today, Assert.Single(counter.History!.Days).Key);
    }

    [Fact]
    public async Task A_second_scan_waits_for_the_interval()
    {
        await counter.ScanIfDueAsync();
        Append("p/a.jsonl", Line("m1", output: 10));

        await counter.ScanIfDueAsync();
        Assert.Empty(counter.History!.Days);

        await Scan();
        Assert.Single(counter.History!.Days);
    }

    [Fact]
    public async Task A_broken_state_file_is_kept_aside()
    {
        File.WriteAllText(directories.Paths.TokenStateFile, "{ broken");
        Append("p/a.jsonl", Line("m1", output: 10));

        await Scan();

        Assert.Equal(10, counter.History!.Days[Today].Output);
        Assert.Equal("{ broken", File.ReadAllText(directories.Paths.TokenStateFile + ".bad"));
    }

    [Fact]
    public async Task Message_contents_are_not_stored()
    {
        Append("p/a.jsonl", Line("m1", output: 10, text: Secret));

        await Scan();

        var stored = File.ReadAllText(directories.Paths.TokenStateFile);
        Assert.Contains("claude-opus-5-5", stored);
        Assert.DoesNotContain(Secret, stored);
    }

    private TokenCounter NewCounter() => new(
        directories.Paths,
        new ActivityLog(directories.Paths.LogFile, clock),
        clock,
        TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(1), "test", "test"));

    private Task Scan()
    {
        clock.Now += TokenCounter.Interval;
        return counter.ScanIfDueAsync();
    }

    private string LogPath(string name) => Path.Combine(directories.Paths.ClaudeProjectsDirectory, name);

    private void Append(string name, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath(name))!);
        File.AppendAllText(LogPath(name), content);
    }

    private static string Line(string id, long output, long input = 0, long cacheWrite = 0, long cacheRead = 0, string text = "hi", string timestamp = "2026-12-19T09:00:00.000Z") =>
        JsonSerializer.Serialize(new
        {
            type = "assistant",
            timestamp,
            message = new
            {
                id,
                model = "claude-opus-5-5",
                content = new[] { new { type = "text", text } },
                usage = new { input_tokens = input, output_tokens = output, cache_creation_input_tokens = cacheWrite, cache_read_input_tokens = cacheRead },
            },
        }) + "\n";
}
