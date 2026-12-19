using System.Text.Json;

namespace ClaudeUsageOverlay.Core;

/// <summary>Reads and writes <c>usage.json</c>.</summary>
public sealed class CacheStore(string path)
{
    public string Path { get; } = path;

    public void Write(UsageSnapshot snapshot) =>
        AtomicFile.WriteAllBytes(Path, JsonSerializer.SerializeToUtf8Bytes(snapshot, CacheJsonContext.Default.UsageSnapshot));

    /// <summary>Returns the cached snapshot, or null when the file is missing, corrupt or of an unknown schema.</summary>
    public UsageSnapshot? TryRead()
    {
        try
        {
            var content = AtomicFile.TryReadAllBytes(Path);
            if (content is null || content.Length == 0)
            {
                return null;
            }

            var snapshot = JsonSerializer.Deserialize(content, CacheJsonContext.Default.UsageSnapshot);
            return snapshot is { Schema: UsageSnapshot.CurrentSchema, Source: not null } ? snapshot : null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Last write time of the cache file, or null when it does not exist.</summary>
    public DateTimeOffset? LastWriteTime()
    {
        var info = new FileInfo(Path);
        return info.Exists ? info.LastWriteTimeUtc : null;
    }
}
