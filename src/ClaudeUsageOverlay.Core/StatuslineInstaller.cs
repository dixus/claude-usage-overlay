using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ClaudeUsageOverlay.Core;

public enum InstallOutcome
{
    Installed,
    InstalledWrapped,
    AlreadyInstalled,
    InvalidSettings,
}

public enum UninstallOutcome
{
    RestoredExactly,
    RestoredStatusLineOnly,
    NotInstalled,
    LeftUntouched,
}

/// <summary>
/// Enters the overlay as <c>statusLine</c> command in Claude Code's <c>settings.json</c> and takes it out again.
/// The original file is backed up byte for byte; an existing statusline is kept running via <c>--wrap</c>.
/// </summary>
public sealed class StatuslineInstaller(AppPaths paths)
{
    private const string Marker = "--statusline";

    public InstallOutcome Install(string executablePath)
    {
        var originalBytes = AtomicFile.TryReadAllBytes(paths.ClaudeSettingsFile);
        JsonObject settings;
        try
        {
            settings = originalBytes is null || originalBytes.Length == 0
                ? []
                : JsonNode.Parse(originalBytes, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject
                  ?? throw new JsonException("settings.json is not an object.");
        }
        catch (JsonException)
        {
            return InstallOutcome.InvalidSettings;
        }

        var existing = settings["statusLine"] as JsonObject;
        var existingCommand = existing?["command"]?.GetValueKind() == JsonValueKind.String
            ? existing["command"]!.GetValue<string>()
            : null;
        if (existingCommand is not null && IsOwnCommand(existingCommand) && File.Exists(paths.InstallStateFile))
        {
            return InstallOutcome.AlreadyInstalled;
        }

        var newStatusLine = existing is null ? new JsonObject() : (JsonObject)existing.DeepClone();
        newStatusLine["type"] = "command";
        var wrapped = !string.IsNullOrWhiteSpace(existingCommand) && !IsOwnCommand(existingCommand);
        newStatusLine["command"] = wrapped ? BuildCommand(executablePath, existingCommand) : BuildCommand(executablePath, null);
        settings["statusLine"] = newStatusLine;

        var newBytes = Serialize(settings, originalBytes);

        Directory.CreateDirectory(paths.DataDirectory);
        if (originalBytes is not null)
        {
            AtomicFile.WriteAllBytes(paths.SettingsBackupFile, originalBytes);
        }

        var state = new InstallState(
            SettingsExisted: originalBytes is not null,
            InstalledSha256: Sha256(newBytes),
            OriginalStatusLine: existing?.ToJsonString());
        AtomicFile.WriteAllBytes(paths.InstallStateFile, JsonSerializer.SerializeToUtf8Bytes(state, CacheJsonContext.Default.InstallState));
        AtomicFile.WriteAllBytes(paths.ClaudeSettingsFile, newBytes);
        return wrapped ? InstallOutcome.InstalledWrapped : InstallOutcome.Installed;
    }

    public UninstallOutcome Uninstall()
    {
        var stateBytes = AtomicFile.TryReadAllBytes(paths.InstallStateFile);
        if (stateBytes is null)
        {
            return UninstallOutcome.NotInstalled;
        }

        var state = JsonSerializer.Deserialize(stateBytes, CacheJsonContext.Default.InstallState)
            ?? throw new InvalidOperationException("Install state is empty.");
        var currentBytes = AtomicFile.TryReadAllBytes(paths.ClaudeSettingsFile);

        UninstallOutcome outcome;
        if (currentBytes is not null && Sha256(currentBytes) == state.InstalledSha256)
        {
            // Untouched since installation: restore the original byte for byte.
            if (state.SettingsExisted)
            {
                AtomicFile.WriteAllBytes(paths.ClaudeSettingsFile, File.ReadAllBytes(paths.SettingsBackupFile));
            }
            else
            {
                File.Delete(paths.ClaudeSettingsFile);
            }

            outcome = UninstallOutcome.RestoredExactly;
        }
        else
        {
            outcome = RevertStatusLineOnly(currentBytes, state);
        }

        File.Delete(paths.InstallStateFile);
        File.Delete(paths.SettingsBackupFile);
        return outcome;
    }

    /// <summary>The settings were edited after installation: only put the previous statusLine back.</summary>
    private UninstallOutcome RevertStatusLineOnly(byte[]? currentBytes, InstallState state)
    {
        if (currentBytes is null)
        {
            return UninstallOutcome.LeftUntouched;
        }

        JsonObject settings;
        try
        {
            settings = JsonNode.Parse(currentBytes, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject
                ?? throw new JsonException("settings.json is not an object.");
        }
        catch (JsonException)
        {
            return UninstallOutcome.LeftUntouched;
        }

        var command = (settings["statusLine"] as JsonObject)?["command"];
        if (command?.GetValueKind() != JsonValueKind.String || !IsOwnCommand(command.GetValue<string>()))
        {
            return UninstallOutcome.LeftUntouched;
        }

        if (state.OriginalStatusLine is null)
        {
            settings.Remove("statusLine");
        }
        else
        {
            settings["statusLine"] = JsonNode.Parse(state.OriginalStatusLine);
        }

        AtomicFile.WriteAllBytes(paths.ClaudeSettingsFile, Serialize(settings, currentBytes));
        return UninstallOutcome.RestoredStatusLineOnly;
    }

    /// <summary>Claude Code runs the command through Git Bash: forward slashes, Bash single-quote escaping.</summary>
    public static string BuildCommand(string executablePath, string? wrappedCommand)
    {
        var command = $"\"{executablePath.Replace('\\', '/')}\" {Marker}";
        return wrappedCommand is null ? command : $"{command} --wrap {BashQuote(wrappedCommand)}";
    }

    public static string BashQuote(string value) => "'" + value.Replace("'", "'\\''") + "'";

    public static bool IsOwnCommand(string command) =>
        command.Contains(Marker, StringComparison.Ordinal)
        && command.Contains("claude-usage-overlay", StringComparison.OrdinalIgnoreCase);

    private static byte[] Serialize(JsonObject settings, byte[]? template)
    {
        var templateText = template is null ? "" : Encoding.UTF8.GetString(template);
        var newLine = templateText.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            NewLine = newLine,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        var text = settings.ToJsonString(options);
        if (template is null || templateText.EndsWith('\n'))
        {
            text += newLine;
        }

        return Encoding.UTF8.GetBytes(text);
    }

    private static string Sha256(byte[] content) => Convert.ToHexString(SHA256.HashData(content));

    internal sealed record InstallState(
        [property: JsonPropertyName("settings_existed")] bool SettingsExisted,
        [property: JsonPropertyName("installed_sha256")] string InstalledSha256,
        [property: JsonPropertyName("original_status_line")] string? OriginalStatusLine);
}
