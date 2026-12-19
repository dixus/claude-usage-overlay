using System.Text.Json;

namespace ClaudeUsageOverlay.Core;

/// <summary>Daily totals over all models and daily line counts, as of the last scan.</summary>
public sealed record TokenHistory(
    DateOnly FirstScan,
    IReadOnlyDictionary<DateOnly, TokenCounts> Days,
    DateOnly LinesFirstScan,
    IReadOnlyDictionary<DateOnly, LineCounts> Lines);

/// <summary>
/// Sums the tokens and the changed lines in Claude Code's local logs. The first scan reads everything, later
/// ones only appended lines. Of each line only id, model, timestamp, the usage numbers and the sign of every
/// patch line are evaluated, never message or file contents.
/// </summary>
public sealed class TokenCounter(AppPaths paths, ActivityLog log, TimeProvider clock, TimeZoneInfo timeZone)
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private const int RecentMessages = 32;
    private static readonly TimeSpan RecentLifetime = TimeSpan.FromDays(1);

    private TokenState? state;
    private DateTimeOffset? lastScan;
    private int scanning;
    private volatile TokenHistory? history;

    /// <summary>Null until the first scan has finished.</summary>
    public TokenHistory? History => history;

    /// <summary>Scans on the thread pool when the last scan is old enough and none is running.</summary>
    public async Task ScanIfDueAsync()
    {
        if (Interlocked.Exchange(ref scanning, 1) == 1)
        {
            return;
        }

        try
        {
            if (lastScan is { } last && clock.GetUtcNow() - last < Interval)
            {
                return;
            }

            await Task.Run(Scan).ConfigureAwait(false);
            lastScan = clock.GetUtcNow();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Reload from disk next time: the state in memory may be ahead of the saved one.
            state = null;
            lastScan = clock.GetUtcNow();
            log.Write(ActivityLog.Source.Tokens, "scan-failed");
        }
        finally
        {
            Volatile.Write(ref scanning, 0);
        }
    }

    private void Scan()
    {
        var now = clock.GetUtcNow();
        var changed = false;
        if (state is null)
        {
            state = TokenState.Load(paths.TokenStateFile);
            if (state is null)
            {
                state = new TokenState { FirstScan = LocalDay(now) };
                changed = true;
            }
        }

        if (state.LinesFirstScan is null)
        {
            // Saved before lines were counted: catch up on what was already read for the tokens.
            CountEarlierLines(state);
            state.LinesFirstScan = LocalDay(now);
            changed = true;
        }

        // A missing directory says nothing about the files in it; keep their positions.
        if (Directory.Exists(paths.ClaudeProjectsDirectory))
        {
            changed |= ScanFiles(state, now);
        }

        if (changed)
        {
            state.Save(paths.TokenStateFile);
        }

        if (changed || history is null)
        {
            history = new TokenHistory(
                state.FirstScan,
                state.Days.ToDictionary(day => day.Key, day => day.Value.Values.Aggregate(default(TokenCounts), (sum, counts) => sum + counts)),
                state.LinesFirstScan.Value,
                new Dictionary<DateOnly, LineCounts>(state.Lines));
        }
    }

    private void CountEarlierLines(TokenState current)
    {
        foreach (var (key, file) in current.Files)
        {
            try
            {
                using var stream = Open(Path.Combine(paths.ClaudeProjectsDirectory, key));
                foreach (var (line, _) in Lines(stream, 0, Math.Min(file.Offset, stream.Length)))
                {
                    if (MayHavePatch(line.Span) && Parse(line) is { } document)
                    {
                        using (document)
                        {
                            CountPatch(document.RootElement, current);
                        }
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Deleted or locked: those lines stay uncounted.
            }
        }
    }

    private bool ScanFiles(TokenState current, DateTimeOffset now)
    {
        var changed = false;
        var seen = new HashSet<string>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (var info in new DirectoryInfo(paths.ClaudeProjectsDirectory).EnumerateFiles("*.jsonl", options))
        {
            var key = Path.GetRelativePath(paths.ClaudeProjectsDirectory, info.FullName);
            seen.Add(key);
            if (!current.Files.TryGetValue(key, out var file))
            {
                current.Files[key] = file = new TokenFileState();
                changed = true;
            }

            try
            {
                changed |= ReadAppended(info.FullName, file, current);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Locked or just deleted: the position marks what was counted, the next scan continues there.
            }

            if (file.Recent.Count > 0 && now - info.LastWriteTimeUtc > RecentLifetime)
            {
                file.Recent.Clear();
                changed = true;
            }
        }

        foreach (var deleted in current.Files.Keys.Where(key => !seen.Contains(key)).ToList())
        {
            current.Files.Remove(deleted);
            changed = true;
        }

        return changed;
    }

    private bool ReadAppended(string path, TokenFileState file, TokenState current)
    {
        using var stream = Open(path);
        if (stream.Length == file.Offset)
        {
            return false;
        }

        if (stream.Length < file.Offset)
        {
            // Rewritten by someone else: what is in it was counted before, so only count what comes next.
            file.Offset = stream.Length;
            return true;
        }

        var start = file.Offset;
        foreach (var (line, end) in Lines(stream, file.Offset, stream.Length))
        {
            CountLine(line, file, current);
            file.Offset = end;
        }

        return file.Offset != start;
    }

    private static FileStream Open(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0);

    /// <summary>The complete lines between two byte positions, each with the position right after it.</summary>
    private static IEnumerable<(ReadOnlyMemory<byte> Line, long End)> Lines(FileStream stream, long from, long to)
    {
        stream.Position = from;
        var lineStart = from;
        var buffer = new byte[128 * 1024];
        var filled = 0;
        int read;
        while (stream.Position < to && (read = stream.Read(buffer, filled, (int)Math.Min(buffer.Length - filled, to - stream.Position))) > 0)
        {
            filled += read;
            var consumed = 0;
            int length;
            while ((length = buffer.AsSpan(consumed, filled - consumed).IndexOf((byte)'\n')) >= 0)
            {
                lineStart += length + 1;
                yield return (buffer.AsMemory(consumed, length), lineStart);
                consumed += length + 1;
            }

            // Move the unfinished line to the front; a line longer than the buffer makes it grow.
            buffer.AsSpan(consumed, filled - consumed).CopyTo(buffer);
            filled -= consumed;
            if (filled == buffer.Length)
            {
                Array.Resize(ref buffer, buffer.Length * 2);
            }
        }
    }

    private void CountLine(ReadOnlyMemory<byte> line, TokenFileState file, TokenState current)
    {
        // Cheap filters first: most of the volume is tool output and text.
        var mayHaveUsage = line.Span.IndexOf("\"usage\""u8) >= 0 && line.Span.IndexOf("\"assistant\""u8) >= 0;
        var mayHavePatch = MayHavePatch(line.Span);
        if (!mayHaveUsage && !mayHavePatch || Parse(line) is not { } document)
        {
            return;
        }

        using (document)
        {
            if (mayHaveUsage)
            {
                CountTokens(document.RootElement, file, current);
            }

            if (mayHavePatch)
            {
                CountPatch(document.RootElement, current);
            }
        }
    }

    /// <summary>Every tool result has a <c>toolUseResult</c>; only file changes also have a patch.</summary>
    private static bool MayHavePatch(ReadOnlySpan<byte> line) =>
        line.IndexOf("\"toolUseResult\""u8) >= 0 && line.IndexOf("\"structuredPatch\""u8) >= 0;

    private void CountTokens(JsonElement root, TokenFileState file, TokenState current)
    {
        if (ParseUsage(root) is not { } entry)
        {
            return;
        }

        var index = file.Recent.FindIndex(message => message.Id == entry.Id);
        var before = index >= 0 ? file.Recent[index].Counts : default;
        // Repeated lines carry the same or, while the answer is streaming, growing numbers.
        var counts = TokenCounts.Max(before, entry.Counts);
        if (index >= 0)
        {
            file.Recent[index] = new CountedMessage(entry.Id, counts);
        }
        else
        {
            file.Recent.Add(new CountedMessage(entry.Id, counts));
            if (file.Recent.Count > RecentMessages)
            {
                file.Recent.RemoveAt(0);
            }
        }

        var added = counts - before;
        if (added.IsZero)
        {
            return;
        }

        var day = LocalDay(entry.Timestamp);
        if (!current.Days.TryGetValue(day, out var models))
        {
            current.Days[day] = models = new();
        }

        models[entry.Model] = models.GetValueOrDefault(entry.Model) + added;
    }

    /// <summary>
    /// A carried-out Edit or Write leaves a <c>toolUseResult</c> with a <c>structuredPatch</c>; a rejected or
    /// failed one leaves an error string instead. A new file has an empty patch and its lines in <c>content</c>.
    /// </summary>
    private void CountPatch(JsonElement root, TokenState current)
    {
        if (Text(root, "type") != "user"
            || JsonValues.Property(root, "toolUseResult") is not { ValueKind: JsonValueKind.Object } result
            || JsonValues.Property(result, "structuredPatch") is not { ValueKind: JsonValueKind.Array } patch
            || JsonValues.Property(root, "timestamp") is not { } time
            || JsonValues.ReadTimestamp(time) is not { } timestamp)
        {
            return;
        }

        long added = 0, removed = 0;
        foreach (var hunk in patch.EnumerateArray())
        {
            if (JsonValues.Property(hunk, "lines") is not { ValueKind: JsonValueKind.Array } lines)
            {
                continue;
            }

            foreach (var entry in lines.EnumerateArray())
            {
                // Only the sign is read; the text behind it is dropped with the document.
                switch (entry.ValueKind == JsonValueKind.String ? entry.GetString() : null)
                {
                    case ['+', ..]: added++; break;
                    case ['-', ..]: removed++; break;
                }
            }
        }

        if (patch.GetArrayLength() == 0 && Text(result, "type") == "create" && Text(result, "content") is { } content)
        {
            added = LineCount(content);
        }

        var day = LocalDay(timestamp);
        current.Lines[day] = current.Lines.GetValueOrDefault(day) + new LineCounts(added, removed, 1);
    }

    private static long LineCount(string content) =>
        content.Length == 0 ? 0 : content.Count(character => character == '\n') + (content[^1] == '\n' ? 0 : 1);

    private static JsonDocument? Parse(ReadOnlyMemory<byte> line)
    {
        try
        {
            return JsonDocument.Parse(line);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static (string Id, string Model, DateTimeOffset Timestamp, TokenCounts Counts)? ParseUsage(JsonElement root)
    {
        if (Text(root, "type") != "assistant"
            || JsonValues.Property(root, "message") is not { } message
            || JsonValues.Property(message, "usage") is not { ValueKind: JsonValueKind.Object } usage
            || Text(message, "id") is not { } id
            || JsonValues.Property(root, "timestamp") is not { } time
            || JsonValues.ReadTimestamp(time) is not { } timestamp)
        {
            return null;
        }

        var counts = new TokenCounts(
            Number(usage, "input_tokens"),
            Number(usage, "output_tokens"),
            Number(usage, "cache_creation_input_tokens"),
            Number(usage, "cache_read_input_tokens"));
        return (id, Text(message, "model") ?? "unknown", timestamp, counts);
    }

    private static string? Text(JsonElement element, string name) =>
        JsonValues.Property(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static long Number(JsonElement element, string name) =>
        JsonValues.Property(element, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt64(out var number) ? Math.Max(0, number) : 0;

    private DateOnly LocalDay(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, timeZone).DateTime);
}
