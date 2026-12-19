using System.Text.Json.Serialization;

namespace ClaudeUsageOverlay.Core;

/// <summary>
/// Source-generated serializers. Reflection-based System.Text.Json costs about 40 ms on first use,
/// which alone would break the 50 ms budget of statusline mode.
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
