using System.Text.Json;
using System.Text.Json.Nodes;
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
    public async Task Message_and_file_contents_are_not_stored()
    {
        Append("p/a.jsonl", Line("m1", output: 10, text: Secret) + EditLine(["+" + Secret]) + CreateLine(Secret));

        await Scan();

        var stored = File.ReadAllText(directories.Paths.TokenStateFile);
        Assert.Contains("claude-opus-5-5", stored);
        Assert.DoesNotContain(Secret, stored);
    }

    [Fact]
    public async Task Counts_the_lines_of_carried_out_edits_and_new_files()
    {
        Append("p/a.jsonl", EditLine(["+a", "-b", " c"], ["+d"]) + CreateLine("x\ny\n") + Line("m1", output: 10));

        await Scan();

        Assert.Equal(new LineCounts(Added: 4, Removed: 1, Edits: 2), counter.History!.Lines[Today]);
        Assert.Equal(Today, counter.History.LinesFirstScan);
        Assert.Equal(10, counter.History.Days[Today].Output);
    }

    [Fact]
    public async Task Rejected_edits_and_other_tool_results_count_no_lines()
    {
        Append("p/a.jsonl",
            ResultLine("Error: Permission for this action was denied by the user")
            + ResultLine(new { stdout = "+a\n-b", interrupted = false })
            + Line("m1", output: 10, text: "\"toolUseResult\" \"structuredPatch\""));

        await Scan();

        Assert.Empty(counter.History!.Lines);
        Assert.Equal(10, counter.History.Days[Today].Output);
    }

    [Fact]
    public async Task Logs_read_before_lines_were_counted_are_caught_up_once()
    {
        Append("p/a.jsonl", EditLine(["+a", "+b"]) + Line("m1", output: 10));
        await Scan();
        ForgetLines();
        counter = NewCounter();
        Append("p/a.jsonl", EditLine(["-c"]));

        await Scan();

        Assert.Equal(new LineCounts(Added: 2, Removed: 1, Edits: 2), counter.History!.Lines[Today]);
        Assert.Equal(10, counter.History.Days[Today].Output);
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

    /// <summary>Turns the state file into one written before the line counter existed.</summary>
    private void ForgetLines()
    {
        var state = JsonNode.Parse(File.ReadAllText(directories.Paths.TokenStateFile))!.AsObject();
        state.Remove("lines_first_scan");
        state.Remove("lines");
        File.WriteAllText(directories.Paths.TokenStateFile, state.ToJsonString());
    }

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

    private static string EditLine(params string[][] hunks) => ResultLine(new
    {
        filePath = "C:\\code\\file.cs",
        structuredPatch = hunks.Select(lines => new { oldStart = 1, lines }),
        userModified = false,
    });

    private static string CreateLine(string content) =>
        ResultLine(new { type = "create", filePath = "C:\\code\\new.cs", content, structuredPatch = Array.Empty<object>() });

    private static string ResultLine(object result) =>
        JsonSerializer.Serialize(new
        {
            type = "user",
            timestamp = "2026-12-19T09:00:00.000Z",
            message = new { role = "user", content = new[] { new { type = "tool_result", tool_use_id = "t1" } } },
            toolUseResult = result,
        }) + "\n";
}
