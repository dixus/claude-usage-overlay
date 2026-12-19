using System.Text.Json.Serialization;

namespace ClaudeUsageOverlay.Core;

/// <summary>
/// Source-generated serializers. Reflection-based System.Text.Json costs about 40 ms on first use,
/// half of the whole start-up budget of statusline mode.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(UsageSnapshot))]
[JsonSerializable(typeof(StatuslineInstaller.InstallState))]
internal sealed partial class CacheJsonContext : JsonSerializerContext;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(OverlayConfig))]
internal sealed partial class ConfigJsonContext : JsonSerializerContext;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(TokenState))]
internal sealed partial class TokenJsonContext : JsonSerializerContext;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(List<ActivityPeak>))]
internal sealed partial class ActivityJsonContext : JsonSerializerContext;
