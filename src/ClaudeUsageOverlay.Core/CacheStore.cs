using System.Text.Json;

namespace ClaudeUsageOverlay.Core;

/// <summary>
/// Reads and writes <c>usage.json</c>, the state of the active session, and keeps a copy per
/// organisation in <c>usage.&lt;account id&gt;.json</c> whenever a snapshot carries its account.
/// </summary>
public sealed class CacheStore(string path)
{
    public string Path { get; } = path;

    public void Write(UsageSnapshot snapshot)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(snapshot, CacheJsonContext.Default.UsageSnapshot);
        AtomicFile.WriteAllBytes(Path, bytes);
        if (snapshot.Account is { } account && AccountIdentity.IsSafeId(account.Id))
        {
            // One file per account, written whole: two sessions with different accounts never overwrite each other.
            AtomicFile.WriteAllBytes(AccountFile(account.Id), bytes);
        }
    }

    /// <summary>Returns the cached snapshot, or null when the file is missing, corrupt or of an unknown schema.</summary>
    public UsageSnapshot? TryRead() => TryRead(Path);

    /// <summary>The last snapshot of one account, or null when there is none.</summary>
    public UsageSnapshot? TryReadAccount(string id) => TryRead(AccountFile(id));

    /// <summary>The last snapshot of every known account. Files that do not parse or do not match their name are skipped.</summary>
    public IReadOnlyList<UsageSnapshot> ReadAccounts()
    {
        var fullPath = System.IO.Path.GetFullPath(Path);
        var directory = System.IO.Path.GetDirectoryName(fullPath)!;
        if (!Directory.Exists(directory))
        {
            return [];
        }

        var stem = System.IO.Path.GetFileNameWithoutExtension(fullPath) + ".";
        var extension = System.IO.Path.GetExtension(fullPath);
        var accounts = new List<UsageSnapshot>();
        foreach (var file in Directory.EnumerateFiles(directory, $"{stem}*{extension}"))
        {
            var name = System.IO.Path.GetFileName(file);
            if (!name.EndsWith(extension, StringComparison.OrdinalIgnoreCase) || name.Length <= stem.Length + extension.Length)
            {
                continue;
            }

            var id = name[stem.Length..^extension.Length];
            if (AccountIdentity.IsSafeId(id) && TryRead(file) is { Account: { } account } snapshot && account.Id == id)
            {
                accounts.Add(snapshot);
            }
        }

        return accounts;
    }

    /// <summary><c>usage.&lt;id&gt;.json</c> next to the main cache file.</summary>
    public string AccountFile(string id)
    {
        var fullPath = System.IO.Path.GetFullPath(Path);
        return System.IO.Path.Combine(
            System.IO.Path.GetDirectoryName(fullPath)!,
            $"{System.IO.Path.GetFileNameWithoutExtension(fullPath)}.{id}{System.IO.Path.GetExtension(fullPath)}");
    }

    /// <summary>Last write time of the cache file, or null when it does not exist.</summary>
    public DateTimeOffset? LastWriteTime()
    {
        var info = new FileInfo(Path);
        return info.Exists ? info.LastWriteTimeUtc : null;
    }

    private static UsageSnapshot? TryRead(string file)
    {
        try
        {
            var content = AtomicFile.TryReadAllBytes(file);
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
}
