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
    /// <summary>Reads the config; only for paths that print a translated text.</summary>
    private static Texts ConfiguredTexts() => Texts.For(OverlayConfig.Load(AppPaths.FromEnvironment().ConfigFile));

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
                    Console.WriteLine(ConfiguredTexts().Usage);
                    return 0;
                });
            case null:
                return RunOverlay();
            default:
                return WithConsole(() =>
                {
                    Console.Error.WriteLine(ConfiguredTexts().UnknownArgument(args[0]));
                    Console.WriteLine(ConfiguredTexts().Usage);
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
            var mode = new StatuslineMode(new CacheStore(paths.CacheFile), new ShellRunner(TimeSpan.FromSeconds(10)), TimeProvider.System, paths.ClaudeStateFile, ConfiguredTexts);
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
        var texts = ConfiguredTexts();
        Console.WriteLine(outcome switch
        {
            InstallOutcome.Installed => texts.Installed(paths.ClaudeSettingsFile),
            InstallOutcome.InstalledWrapped => texts.InstalledWrapped(paths.ClaudeSettingsFile),
            InstallOutcome.AlreadyInstalled => texts.AlreadyInstalled,
            InstallOutcome.InvalidSettings => texts.InvalidSettings(paths.ClaudeSettingsFile),
            _ => outcome.ToString(),
        });
        Console.WriteLine(texts.BackupNote(paths.SettingsBackupFile));
        return outcome == InstallOutcome.InvalidSettings ? 1 : 0;
    }

    private static int Uninstall()
    {
        var paths = AppPaths.FromEnvironment();
        var outcome = new StatuslineInstaller(paths).Uninstall();
        var texts = ConfiguredTexts();
        Console.WriteLine(outcome switch
        {
            UninstallOutcome.RestoredExactly => texts.RestoredExactly(paths.ClaudeSettingsFile),
            UninstallOutcome.RestoredStatusLineOnly => texts.RestoredStatusLineOnly,
            UninstallOutcome.NotInstalled => texts.NotInstalled,
            UninstallOutcome.LeftUntouched => texts.LeftUntouched,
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
            Console.Error.WriteLine(ConfiguredTexts().Error(exception.Message));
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
