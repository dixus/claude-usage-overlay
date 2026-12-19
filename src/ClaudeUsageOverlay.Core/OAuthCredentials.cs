using System.Text.Json;

namespace ClaudeUsageOverlay.Core;

/// <summary>
/// The access token Claude Code stored at login. It is read right before a request and dropped
/// afterwards; nothing in the program keeps, logs or writes it.
/// </summary>
public sealed record OAuthToken(string AccessToken, DateTimeOffset? ExpiresAt)
{
    public bool IsExpired(DateTimeOffset now) => ExpiresAt is { } expiresAt && expiresAt <= now;

    /// <summary>Records print their members; this one must never end up in a log or message.</summary>
    public override string ToString() => "OAuthToken(redacted)";
}

/// <summary>Reads <c>claudeAiOauth.accessToken</c> from <c>.credentials.json</c>. Only ever reads the file.</summary>
public static class OAuthCredentials
{
    /// <summary>Null when the file, the token or its structure is missing or unreadable.</summary>
    public static OAuthToken? TryRead(string credentialsFile)
    {
        try
        {
            var content = AtomicFile.TryReadAllBytes(credentialsFile);
            if (content is null || content.Length == 0)
            {
                return null;
            }

            using var document = JsonDocument.Parse(content);
            if (JsonValues.Property(document.RootElement, "claudeAiOauth") is not { ValueKind: JsonValueKind.Object } oauth)
            {
                return null;
            }

            var token = JsonValues.Property(oauth, "accessToken") is { ValueKind: JsonValueKind.String } tokenElement ? tokenElement.GetString() : null;
            if (string.IsNullOrWhiteSpace(token))
            {
                return null;
            }

            // expiresAt is in epoch milliseconds; ReadTimestamp tells seconds and milliseconds apart.
            var expiresAt = JsonValues.Property(oauth, "expiresAt") is { } expiresElement ? JsonValues.ReadTimestamp(expiresElement) : null;
            return new OAuthToken(token, expiresAt);
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
