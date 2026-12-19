using System.Text.Json;

namespace ClaudeUsageOverlay.Core;

/// <summary>Daily totals over all models, as of the last scan.</summary>
public sealed record TokenHistory(DateOnly FirstScan, IReadOnlyDictionary<DateOnly, TokenCounts> Days);

/// <summary>
/// Sums the tokens in Claude Code's local logs. The first scan reads everything, later ones only appended
/// lines. Of each line only id, model, timestamp and the usage numbers are evaluated, never message contents.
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
                state.Days.ToDictionary(day => day.Key, day => day.Value.Values.Aggregate(default(TokenCounts), (sum, counts) => sum + counts)));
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
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0);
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

        stream.Position = file.Offset;
        var start = file.Offset;
        var buffer = new byte[128 * 1024];
        var filled = 0;
        int read;
        while ((read = stream.Read(buffer, filled, buffer.Length - filled)) > 0)
        {
            filled += read;
            var consumed = 0;
            int length;
            while ((length = buffer.AsSpan(consumed, filled - consumed).IndexOf((byte)'\n')) >= 0)
            {
                CountLine(buffer.AsMemory(consumed, length), file, current);
                consumed += length + 1;
                file.Offset += length + 1;
            }

            // Move the unfinished line to the front; a line longer than the buffer makes it grow.
            buffer.AsSpan(consumed, filled - consumed).CopyTo(buffer);
            filled -= consumed;
            if (filled == buffer.Length)
            {
                Array.Resize(ref buffer, buffer.Length * 2);
            }
        }

        return file.Offset != start;
    }

    private void CountLine(ReadOnlyMemory<byte> line, TokenFileState file, TokenState current)
    {
        // Cheap filter first: most of the volume is tool output.
        if (line.Span.IndexOf("\"usage\""u8) < 0 || line.Span.IndexOf("\"assistant\""u8) < 0)
        {
            return;
        }

        if (ParseLine(line) is not { } entry)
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

    private static (string Id, string Model, DateTimeOffset Timestamp, TokenCounts Counts)? ParseLine(ReadOnlyMemory<byte> line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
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
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement element, string name) =>
        JsonValues.Property(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static long Number(JsonElement element, string name) =>
        JsonValues.Property(element, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt64(out var number) ? Math.Max(0, number) : 0;

    private DateOnly LocalDay(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, timeZone).DateTime);
}
