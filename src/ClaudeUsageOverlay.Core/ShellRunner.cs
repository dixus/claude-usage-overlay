using System.Diagnostics;
using System.Text;

namespace ClaudeUsageOverlay.Core;

public interface IShellRunner
{
    /// <summary>Runs a shell command, feeds <paramref name="standardInput"/> and returns its standard output.</summary>
    string Run(string command, string standardInput);
}

/// <summary>
/// Runs a wrapped statusline command the way Claude Code does on Windows: through Git Bash,
/// falling back to <c>cmd.exe</c> only when no Git Bash is found.
/// </summary>
public sealed class ShellRunner(TimeSpan timeout) : IShellRunner
{
    public const string GitBashVariable = "CLAUDE_CODE_GIT_BASH_PATH";

    public string Run(string command, string standardInput)
    {
        var bash = FindGitBash();
        var startInfo = new ProcessStartInfo
        {
            FileName = bash ?? Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
        };
        if (bash is not null)
        {
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add(command);
        }
        else
        {
            // cmd.exe does its own quote parsing; /s keeps the command line verbatim.
            startInfo.Arguments = $"/d /s /c \"{command}\"";
        }

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Process did not start.");
        process.ErrorDataReceived += static (_, _) => { };
        process.BeginErrorReadLine();
        var output = process.StandardOutput.ReadToEndAsync();
        try
        {
            process.StandardInput.Write(standardInput);
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The command may exit without reading stdin.
        }

        if (!output.Wait(timeout))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("Wrapped statusline command timed out.");
        }

        process.WaitForExit();
        return output.Result;
    }

    /// <summary>Git Bash location; never the WSL <c>bash.exe</c> in System32.</summary>
    public static string? FindGitBash()
    {
        var configured = Environment.GetEnvironmentVariable(GitBashVariable);
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
        {
            return configured;
        }

        foreach (var root in CandidateGitRoots())
        {
            var bash = Path.Combine(root, "bin", "bash.exe");
            if (File.Exists(bash))
            {
                return bash;
            }
        }

        return null;
    }

    private static IEnumerable<string> CandidateGitRoots()
    {
        // git.exe lives in <root>\cmd or <root>\bin; bash.exe in <root>\bin.
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            if (directory.Length > 0 && File.Exists(Path.Combine(directory, "git.exe")))
            {
                var parent = Directory.GetParent(directory.TrimEnd('\\', '/'));
                if (parent is not null)
                {
                    yield return parent.FullName;
                }
            }
        }

        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var programFiles = Environment.GetFolderPath(folder);
            if (programFiles.Length > 0)
            {
                yield return Path.Combine(programFiles, "Git");
            }
        }

        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Git");
    }
}
