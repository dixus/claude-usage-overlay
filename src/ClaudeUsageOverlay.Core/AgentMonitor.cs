using System.Text.Json;

namespace ClaudeUsageOverlay.Core;

/// <summary>A session that is answering or has subagents running.</summary>
/// <param name="Busy">False when only its background subagents are still running.</param>
public sealed record ActiveSession(string Project, bool Busy, DateTimeOffset? Since, int Subagents);

/// <summary>
/// Finds the running agents from Claude Code's own bookkeeping: <c>sessions/&lt;pid&gt;.json</c> names every live
/// session with its status, <c>agent-*.meta.json</c> next to a subagent log gets <c>finished</c> when it ends.
/// Only these small files are read, never the logs or the key files beside the sessions.
/// </summary>
/// <param name="processStart">Start time of a process, null when there is none with that id.</param>
public sealed class AgentMonitor(AppPaths paths, TimeProvider clock, Func<int, DateTimeOffset?> processStart)
{
    /// <summary>An aborted subagent is never marked finished; after this silence it no longer counts.</summary>
    private static readonly TimeSpan SubagentSilence = TimeSpan.FromMinutes(30);

    private readonly HashSet<string> finished = [];

    public IReadOnlyList<ActiveSession> Read()
    {
        if (!Directory.Exists(paths.ClaudeSessionsDirectory))
        {
            return [];
        }

        var active = new List<ActiveSession>();
        foreach (var file in Directory.EnumerateFiles(paths.ClaudeSessionsDirectory, "*.json"))
        {
            if (ReadObject(file) is not { } session
                || JsonValues.Property(session, "pid") is not { ValueKind: JsonValueKind.Number } pidValue
                || !pidValue.TryGetInt32(out var pid)
                || !IsAlive(session, pid))
            {
                continue;
            }

            var busy = Text(session, "status") == "busy";
            var subagents = CountSubagents(session);
            if (busy || subagents > 0)
            {
                var project = Path.GetFileName(Path.TrimEndingDirectorySeparator(Text(session, "cwd") ?? ""));
                active.Add(new ActiveSession(project.Length > 0 ? project : "?", busy, busy ? Time(session, "statusUpdatedAt") : null, subagents));
            }
        }

        return active.OrderBy(session => session.Project, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The start time guards against a stale file whose process id was given to another program.</summary>
    private bool IsAlive(JsonElement session, int pid) =>
        processStart(pid) is { } started
        && (!long.TryParse(Text(session, "procStart"), out var expected)
            || Math.Abs(started.ToFileTime() - expected) < TimeSpan.TicksPerSecond);

    private int CountSubagents(JsonElement session)
    {
        // The id becomes part of a path, so accept nothing but a UUID.
        if (!Guid.TryParse(Text(session, "sessionId"), out var id)
            || Time(session, "startedAt") is not { } startedAt
            || !Directory.Exists(paths.ClaudeProjectsDirectory))
        {
            return 0;
        }

        var count = 0;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (var project in Directory.EnumerateDirectories(paths.ClaudeProjectsDirectory))
        {
            var directory = new DirectoryInfo(Path.Combine(project, id.ToString(), "subagents"));
            if (directory.Exists)
            {
                count += directory.EnumerateFiles("*.meta.json", options).Count(meta => IsRunning(meta, startedAt));
            }
        }

        return count;
    }

    private bool IsRunning(FileInfo meta, DateTimeOffset sessionStart)
    {
        // Leftovers of an earlier run of a resumed session are older than the process.
        if (finished.Contains(meta.FullName) || meta.LastWriteTimeUtc < sessionStart.UtcDateTime)
        {
            return false;
        }

        if (ReadObject(meta.FullName) is not { } agent)
        {
            return false;
        }

        if (JsonValues.Property(agent, "finished") is { ValueKind: JsonValueKind.True })
        {
            finished.Add(meta.FullName);
            return false;
        }

        var log = new FileInfo(meta.FullName[..^".meta.json".Length] + ".jsonl");
        var lastSign = log.Exists && log.LastWriteTimeUtc > meta.LastWriteTimeUtc ? log.LastWriteTimeUtc : meta.LastWriteTimeUtc;
        return clock.GetUtcNow().UtcDateTime - lastSign < SubagentSilence;
    }

    private static JsonElement? ReadObject(string path)
    {
        try
        {
            if (AtomicFile.TryReadAllBytes(path) is not { } content)
            {
                return null;
            }

            using var document = JsonDocument.Parse(content);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            // Being rewritten right now; the next poll reads it again.
            return null;
        }
    }

    private static string? Text(JsonElement element, string name) =>
        JsonValues.Property(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static DateTimeOffset? Time(JsonElement element, string name) =>
        JsonValues.Property(element, name) is { } value ? JsonValues.ReadTimestamp(value) : null;
}
