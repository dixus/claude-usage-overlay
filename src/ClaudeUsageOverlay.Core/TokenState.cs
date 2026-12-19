using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClaudeUsageOverlay.Core;

/// <summary>Token numbers of one or more answers, split the way Claude Code logs them.</summary>
public readonly record struct TokenCounts(long Input, long Output, long CacheWrite, long CacheRead)
{
    [JsonIgnore]
    public bool IsZero => this == default;

    public static TokenCounts operator +(TokenCounts a, TokenCounts b) =>
        new(a.Input + b.Input, a.Output + b.Output, a.CacheWrite + b.CacheWrite, a.CacheRead + b.CacheRead);

    public static TokenCounts operator -(TokenCounts a, TokenCounts b) =>
        new(a.Input - b.Input, a.Output - b.Output, a.CacheWrite - b.CacheWrite, a.CacheRead - b.CacheRead);

    public static TokenCounts Max(TokenCounts a, TokenCounts b) =>
        new(Math.Max(a.Input, b.Input), Math.Max(a.Output, b.Output), Math.Max(a.CacheWrite, b.CacheWrite), Math.Max(a.CacheRead, b.CacheRead));
}

/// <summary>
/// <c>tokens-state.json</c>: daily totals per model plus the read position of every log file. Both live in
/// one file so that an atomic write keeps them consistent. The totals outlive the logs, which Claude Code deletes.
/// </summary>
internal sealed class TokenState
{
    public DateOnly FirstScan { get; set; }

    /// <summary>Local day, then model id.</summary>
    public SortedDictionary<DateOnly, Dictionary<string, TokenCounts>> Days { get; set; } = new();

    /// <summary>Keyed by path relative to the projects directory.</summary>
    public Dictionary<string, TokenFileState> Files { get; set; } = new();

    /// <summary>Null when there is no usable state. An unreadable (locked) file throws instead, so it is never overwritten.</summary>
    public static TokenState? Load(string path)
    {
        var content = AtomicFile.TryReadAllBytes(path);
        if (content is null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(content, TokenJsonContext.Default.TokenState);
        }
        catch (JsonException)
        {
            // The history cannot be rebuilt from the logs; keep the broken file for a manual repair.
            File.Move(path, path + ".bad", overwrite: true);
            return null;
        }
    }

    public void Save(string path) => AtomicFile.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(this, TokenJsonContext.Default.TokenState));
}

internal sealed class TokenFileState
{
    /// <summary>Everything before this byte is counted; always the start of a line.</summary>
    public long Offset { get; set; }

    /// <summary>The last counted messages: Claude Code repeats a message on several nearby lines.</summary>
    public List<CountedMessage> Recent { get; set; } = [];
}

internal sealed record CountedMessage(string Id, TokenCounts Counts);
