using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClaudeUsageOverlay.Core;

/// <summary>The organisation a snapshot belongs to, as stored in the cache file.</summary>
/// <param name="Id">Claude's organisation UUID; it also names the per-account cache file.</param>
/// <param name="Plan">Display name of the plan, e.g. "Ultra" or "Team"; the default label.</param>
public sealed record AccountInfo(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("plan")] string? Plan,
    [property: JsonPropertyName("organization")] string? Organization);

/// <summary>
/// Reads which organisation Claude Code is signed in to from its state file <c>.claude.json</c>
/// (object <c>oauthAccount</c>). Nothing else in that file is looked at, and the token file is not touched.
/// </summary>
public static class AccountIdentity
{
    /// <summary>Null when the file is missing, half-written, has no account or an id unfit for a file name.</summary>
    public static AccountInfo? TryRead(string stateFile)
    {
        try
        {
            var content = AtomicFile.TryReadAllBytes(stateFile);
            if (content is null || content.Length == 0)
            {
                return null;
            }

            using var document = JsonDocument.Parse(content);
            if (JsonValues.Property(document.RootElement, "oauthAccount") is not { ValueKind: JsonValueKind.Object } account)
            {
                return null;
            }

            // Both of Holger's accounts share one login, so the organisation tells them apart, not the account.
            var id = Text(account, "organizationUuid") ?? Text(account, "accountUuid");
            if (id is null || !IsSafeId(id))
            {
                return null;
            }

            return new AccountInfo(id, Text(account, "planDisplayName"), Text(account, "organizationName"));
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The id becomes part of a file name: UUIDs pass, anything else is rejected.</summary>
    public static bool IsSafeId(string id) =>
        id.Length is > 0 and <= 64 && id.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    private static string? Text(JsonElement element, string name) =>
        JsonValues.Property(element, name) is { ValueKind: JsonValueKind.String } value && value.GetString() is { Length: > 0 } text ? text : null;
}
