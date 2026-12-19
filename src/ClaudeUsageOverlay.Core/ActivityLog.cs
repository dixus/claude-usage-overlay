using System.Globalization;

namespace ClaudeUsageOverlay.Core;

/// <summary>
/// The program's only log. By design it records nothing but a timestamp, a source and a status
/// (an HTTP status code or a fixed event name) — never headers, payloads, tokens or paths.
/// </summary>
public sealed class ActivityLog(string path, TimeProvider clock)
{
    private const long MaximumBytes = 256 * 1024;
    private readonly Lock gate = new();

    public enum Source
    {
        Overlay,
        OAuth,
        Tokens,
        Activity,
    }

    public void Write(Source source, string status)
    {
        if (status.Length > 40 || status.Any(character => !(char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.')))
        {
            throw new ArgumentException("Status must be a short fixed identifier.", nameof(status));
        }

        try
        {
            lock (gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaximumBytes)
                {
                    File.Move(path, path + ".1", overwrite: true);
                }

                var timestamp = clock.GetUtcNow().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                File.AppendAllText(path, $"{timestamp} {source.ToString().ToLowerInvariant()} {status}\n");
            }
        }
        catch (IOException)
        {
            // Logging must never take the overlay down.
        }
    }
}
