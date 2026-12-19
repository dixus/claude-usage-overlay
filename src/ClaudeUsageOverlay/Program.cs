using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using ClaudeUsageOverlay.Core;

namespace ClaudeUsageOverlay;

/// <summary>
/// Entry point. Statusline mode must start fast, so nothing on its path may touch WPF or WinForms types:
/// the overlay lives behind <see cref="RunOverlay"/>, which the JIT compiles only when it is called.
/// </summary>
internal static partial class Program
{
    private const string Usage = """
        Claude Usage Overlay

          claude-usage-overlay.exe                         Overlay starten
          claude-usage-overlay.exe --install-statusline    In Claude Code als Statusline eintragen
          claude-usage-overlay.exe --uninstall-statusline  Eintrag entfernen, vorherigen Zustand herstellen
          claude-usage-overlay.exe --statusline [--wrap "<Kommando>"]
                                                           Wird von Claude Code aufgerufen (JSON auf stdin)
        """;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--statusline"))
        {
            return RunStatusline(args);
        }

        switch (args.FirstOrDefault())
        {
            case "--install-statusline":
                return WithConsole(Install);
            case "--uninstall-statusline":
                return WithConsole(Uninstall);
            case "--help" or "-h" or "/?":
                return WithConsole(() =>
                {
                    Console.WriteLine(Usage);
                    return 0;
                });
            case null:
                return RunOverlay();
            default:
                return WithConsole(() =>
                {
                    Console.Error.WriteLine($"Unbekanntes Argument: {args[0]}");
                    Console.WriteLine(Usage);
                    return 2;
                });
        }
    }

    private static int RunStatusline(string[] args)
    {
        try
        {
            var wrapIndex = Array.IndexOf(args, "--wrap");
            var wrapCommand = wrapIndex >= 0 && wrapIndex + 1 < args.Length ? args[wrapIndex + 1] : null;
            var utf8 = new UTF8Encoding(false);
            using var input = new StreamReader(Console.OpenStandardInput(), utf8);
            using var output = new StreamWriter(Console.OpenStandardOutput(), utf8);
            var paths = AppPaths.FromEnvironment();
            var mode = new StatuslineMode(new CacheStore(paths.CacheFile), new ShellRunner(TimeSpan.FromSeconds(10)), TimeProvider.System, paths.ClaudeStateFile);
            return mode.Run(input, output, wrapCommand);
        }
        catch (Exception)
        {
            // Even a broken stdout must not turn into a non-zero exit for Claude Code.
            return 0;
        }
    }

    private static int Install()
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Exe path unknown.");
        var paths = AppPaths.FromEnvironment();
        var outcome = new StatuslineInstaller(paths).Install(executable);
        Console.WriteLine(outcome switch
        {
            InstallOutcome.Installed => $"Statusline eingetragen in {paths.ClaudeSettingsFile}.",
            InstallOutcome.InstalledWrapped => $"Statusline eingetragen in {paths.ClaudeSettingsFile}; die bisherige Statusline läuft über --wrap weiter.",
            InstallOutcome.AlreadyInstalled => "Statusline ist bereits eingetragen.",
            InstallOutcome.InvalidSettings => $"{paths.ClaudeSettingsFile} ist kein gültiges JSON. Nichts geändert.",
            _ => outcome.ToString(),
        });
        Console.WriteLine($"Sicherung: {paths.SettingsBackupFile}. Neue Claude-Code-Sessions übernehmen die Änderung.");
        return outcome == InstallOutcome.InvalidSettings ? 1 : 0;
    }

    private static int Uninstall()
    {
        var paths = AppPaths.FromEnvironment();
        var outcome = new StatuslineInstaller(paths).Uninstall();
        Console.WriteLine(outcome switch
        {
            UninstallOutcome.RestoredExactly => $"{paths.ClaudeSettingsFile} ist wiederhergestellt (bytegleich zum Stand vor der Einrichtung).",
            UninstallOutcome.RestoredStatusLineOnly => $"settings.json wurde seit der Einrichtung geändert: nur die Statusline wurde zurückgesetzt, alle anderen Änderungen bleiben.",
            UninstallOutcome.NotInstalled => "Statusline war nicht über dieses Programm eingetragen.",
            UninstallOutcome.LeftUntouched => "Die Statusline in settings.json gehört nicht mehr zu diesem Programm; nichts geändert.",
            _ => outcome.ToString(),
        });
        return 0;
    }

    /// <summary>A WinExe has no console; attach to the caller's console so command output is visible.</summary>
    private static int WithConsole(Func<int> action)
    {
        if (!Console.IsOutputRedirected)
        {
            AttachConsole(AttachParentProcess);
        }

        try
        {
            return action();
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Fehler: {exception.Message}");
            return 1;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunOverlay() => OverlayApplication.Run();

    private const int AttachParentProcess = -1;

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(int processId);
}
