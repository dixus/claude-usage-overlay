using System.Globalization;
using System.Runtime.InteropServices;

namespace ClaudeUsageOverlay.Core;

/// <summary>
/// Every text and number format the user sees, once per language. All members are required, so a missing
/// translation does not compile. Passed as a parameter; there is no global current language.
/// </summary>
public sealed class Texts
{
    /// <summary>Follow the display language of Windows.</summary>
    public const string Automatic = "auto";
    public const string GermanCode = "de";
    public const string EnglishCode = "en";

    // Overlay rows
    public required string Waiting { get; init; }
    public required string NoData { get; init; }
    public required string ResetPassed { get; init; }
    public required string Inactive { get; init; }
    public required Func<double, string> Percent { get; init; }
    public required IReadOnlyList<string> Weekdays { get; init; }
    public required IReadOnlyList<string> Months { get; init; }
    public required Func<int, string> MinutesAgo { get; init; }
    public required Func<int, string> HoursAgo { get; init; }
    public required Func<int, string> DaysAgo { get; init; }
    /// <summary>Arguments: time until used up, time until the reset.</summary>
    public required Func<string, string, string> RunsOutBeforeReset { get; init; }
    /// <summary>Arguments: time until used up, time until the reset.</summary>
    public required Func<string, string, string> LastsUntilReset { get; init; }

    // Token and line counter
    public required string ReadingTokens { get; init; }
    public required string ReadingLines { get; init; }
    /// <summary>Arguments: 7 days, month name, month.</summary>
    public required Func<string, string, string, string> TokenLine { get; init; }
    /// <summary>Arguments: 7 days, month name, month.</summary>
    public required Func<string, string, string, string> LineLine { get; init; }
    public required string Today { get; init; }
    public required string SevenDays { get; init; }
    public required Func<DateOnly, string> IncompleteBefore { get; init; }
    public required string DecimalSeparator { get; init; }
    public required string GroupSeparator { get; init; }
    public required string Thousand { get; init; }
    public required string Million { get; init; }
    public required string Billion { get; init; }
    public required TokenRow TokenHeader { get; init; }
    public required LineRow LineHeader { get; init; }

    // Activity
    public required Func<int, string> Sessions { get; init; }
    public required Func<int, string> Subagents { get; init; }
    public required Func<int, string> ActivityPeak { get; init; }
    public required string NotRecorded { get; init; }
    public required string Peak { get; init; }
    public required string NoSessionWorking { get; init; }
    public required Func<string, string> WorkingFor { get; init; }

    // Statusline and console
    public required string StatuslineWaiting { get; init; }
    public required string Usage { get; init; }
    public required Func<string, string> UnknownArgument { get; init; }
    public required Func<string, string> Error { get; init; }
    public required Func<string, string> Installed { get; init; }
    public required Func<string, string> InstalledWrapped { get; init; }
    public required string AlreadyInstalled { get; init; }
    public required Func<string, string> InvalidSettings { get; init; }
    public required Func<string, string> BackupNote { get; init; }
    public required Func<string, string> RestoredExactly { get; init; }
    public required string RestoredStatusLineOnly { get; init; }
    public required string NotInstalled { get; init; }
    public required string LeftUntouched { get; init; }

    // Tray
    public required string MenuToggle { get; init; }
    public required string MenuClickThrough { get; init; }
    public required string MenuOpacity { get; init; }
    public required string MenuAccount { get; init; }
    public required string MenuActiveSession { get; init; }
    public required string MenuAllAccounts { get; init; }
    public required string MenuAutomaticLanguage { get; init; }
    public required string MenuAutostart { get; init; }
    public required string MenuFallback { get; init; }
    public required string MenuFallbackHint { get; init; }
    public required string MenuTokens { get; init; }
    public required string MenuTokensHint { get; init; }
    public required string MenuLines { get; init; }
    public required string MenuLinesHint { get; init; }
    public required string MenuActivity { get; init; }
    public required string MenuActivityHint { get; init; }
    public required string MenuSettings { get; init; }
    public required string MenuAbout { get; init; }
    public required string MenuExit { get; init; }
    public required IReadOnlyList<(string Text, string Url)> AboutLinks { get; init; }
    public required string FirstStartNotice { get; init; }
    public required Func<string, string> AlreadyRunning { get; init; }

    public static Texts German { get; } = new()
    {
        Waiting = "Warte auf Claude Code",
        NoData = "keine Daten",
        ResetPassed = "zurückgesetzt?",
        Inactive = "inaktiv",
        Percent = value => $"{Rounded(value)} %",
        Weekdays = ["So", "Mo", "Di", "Mi", "Do", "Fr", "Sa"],
        Months = ["Jan", "Feb", "Mär", "Apr", "Mai", "Jun", "Jul", "Aug", "Sep", "Okt", "Nov", "Dez"],
        MinutesAgo = count => $"vor {count} min",
        HoursAgo = count => $"vor {count} h",
        DaysAgo = count => $"vor {count} d",
        RunsOutBeforeReset = (until, reset) => $"Bei gleichem Tempo in {until} aufgebraucht, Reset erst in {reset}",
        LastsUntilReset = (until, reset) => $"Bei gleichem Tempo reicht es bis zum Reset in {reset} (aufgebraucht wäre es in {until})",

        ReadingTokens = "Tokens: Logs werden gelesen …",
        ReadingLines = "Zeilen: Logs werden gelesen …",
        TokenLine = (week, monthName, month) => $"Tokens 7 T: {week} · {monthName}: {month}",
        LineLine = (week, monthName, month) => $"Zeilen 7 T: {week} · {monthName}: {month}",
        Today = "Heute",
        SevenDays = "7 Tage",
        IncompleteBefore = day => $"* vor dem {day:dd\\.MM\\.yyyy} evtl. unvollständig",
        DecimalSeparator = ",",
        GroupSeparator = ".",
        Thousand = " Tsd.",
        Million = " Mio.",
        Billion = " Mrd.",
        TokenHeader = new TokenRow("", "Output", "Input", "Cache geschr.", "Cache gelesen"),
        LineHeader = new LineRow("", "Hinzugefügt", "Entfernt", "Änderungen"),

        Sessions = count => count == 1 ? "1 Sitzung" : $"{count} Sitzungen",
        Subagents = count => count == 1 ? "1 Subagent" : $"{count} Subagents",
        ActivityPeak = count => $"3 h max {count}",
        NotRecorded = "nicht aufgezeichnet",
        Peak = "Spitze",
        NoSessionWorking = "Gerade arbeitet keine Sitzung.",
        WorkingFor = duration => $"seit {duration}",

        StatuslineWaiting = "warte auf Daten",
        Usage = """
            Claude Usage Overlay

              claude-usage-overlay.exe                         Overlay starten
              claude-usage-overlay.exe --install-statusline    In Claude Code als Statusline eintragen
              claude-usage-overlay.exe --uninstall-statusline  Eintrag entfernen, vorherigen Zustand herstellen
              claude-usage-overlay.exe --statusline [--wrap "<Kommando>"]
                                                               Wird von Claude Code aufgerufen (JSON auf stdin)
            """,
        UnknownArgument = argument => $"Unbekanntes Argument: {argument}",
        Error = message => $"Fehler: {message}",
        Installed = file => $"Statusline eingetragen in {file}.",
        InstalledWrapped = file => $"Statusline eingetragen in {file}; die bisherige Statusline läuft über --wrap weiter.",
        AlreadyInstalled = "Statusline ist bereits eingetragen.",
        InvalidSettings = file => $"{file} ist kein gültiges JSON. Nichts geändert.",
        BackupNote = file => $"Sicherung: {file}. Neue Claude-Code-Sessions übernehmen die Änderung.",
        RestoredExactly = file => $"{file} ist wiederhergestellt (bytegleich zum Stand vor der Einrichtung).",
        RestoredStatusLineOnly = "settings.json wurde seit der Einrichtung geändert: nur die Statusline wurde zurückgesetzt, alle anderen Änderungen bleiben.",
        NotInstalled = "Statusline war nicht über dieses Programm eingetragen.",
        LeftUntouched = "Die Statusline in settings.json gehört nicht mehr zu diesem Programm; nichts geändert.",

        MenuToggle = "Ein-/Ausblenden",
        MenuClickThrough = "Klick-Durchlässigkeit",
        MenuOpacity = "Deckkraft",
        MenuAccount = "Konto",
        MenuActiveSession = "Aktive Session",
        MenuAllAccounts = "Alle anzeigen",
        MenuAutomaticLanguage = "Automatisch (Windows)",
        MenuAutostart = "Autostart mit Windows",
        MenuFallback = "Abfrage bei api.anthropic.com (alle 5 Min.)",
        MenuFallbackHint = "Holt die Auslastung mit dem Token von Claude Code, solange keine Statusline-Daten kommen. Inoffizieller Endpunkt; das Token wird nie gespeichert.",
        MenuTokens = "Token-Zähler (7 Tage, Monat)",
        MenuTokensHint = "Zählt die Output-Tokens aus den lokalen Claude-Code-Logs dieses Rechners, über alle Konten. Details beim Zeigen auf die Zeile.",
        MenuLines = "Zeilen-Zähler (Code, 7 Tage, Monat)",
        MenuLinesHint = "Zählt die von Claude Code ausgeführten Dateiänderungen aus den lokalen Logs: hinzugefügte und entfernte Zeilen. Abgelehnte Änderungen und Änderungen per Shell-Befehl zählen nicht.",
        MenuActivity = "Aktivität (Sitzungen, Subagents)",
        MenuActivityHint = "Zeigt, wie viele Claude-Code-Sitzungen und Subagents auf diesem Rechner gerade arbeiten, mit Diagramm der letzten 3 Stunden.",
        MenuSettings = "Einstellungen öffnen",
        MenuAbout = "Über",
        MenuExit = "Beenden",
        AboutLinks =
        [
            ("Von Holger Kreißl", "https://bilanzdeszufalls.de/autor.html"),
            ("Buch: Die Bilanz des Zufalls", "https://bilanzdeszufalls.de/"),
            ("LinkedIn", "https://www.linkedin.com/in/kreissl/"),
            ("X (Twitter)", "https://x.com/dixus"),
            ("Instagram", "https://www.instagram.com/_dixus"),
            ("Quellcode auf GitHub", "https://github.com/dixus/claude-usage-overlay"),
        ],
        FirstStartNotice = "Holt die Auslastung alle 5 Minuten von api.anthropic.com mit dem Token von Claude Code. Abschaltbar im Menü.",
        AlreadyRunning = hotkey => $"Läuft bereits und ist eingeblendet. Rechtsklick auf das Fenster öffnet das Menü, {hotkey} blendet es aus und ein.",
    };

    public static Texts English { get; } = new()
    {
        Waiting = "Waiting for Claude Code",
        NoData = "no data",
        ResetPassed = "reset?",
        Inactive = "inactive",
        Percent = value => $"{Rounded(value)}%",
        Weekdays = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"],
        Months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"],
        MinutesAgo = count => $"{count} min ago",
        HoursAgo = count => $"{count} h ago",
        DaysAgo = count => $"{count} d ago",
        RunsOutBeforeReset = (until, reset) => $"At this pace used up in {until}, but the reset is {reset} away",
        LastsUntilReset = (until, reset) => $"At this pace it lasts until the reset in {reset} (it would be used up in {until})",

        ReadingTokens = "Tokens: reading logs …",
        ReadingLines = "Lines: reading logs …",
        TokenLine = (week, monthName, month) => $"Tokens 7d: {week} · {monthName}: {month}",
        LineLine = (week, monthName, month) => $"Lines 7d: {week} · {monthName}: {month}",
        Today = "Today",
        SevenDays = "7 days",
        IncompleteBefore = day => $"* may be incomplete before {day:yyyy-MM-dd}",
        DecimalSeparator = ".",
        GroupSeparator = ",",
        Thousand = "K",
        Million = "M",
        Billion = "B",
        TokenHeader = new TokenRow("", "Output", "Input", "Cache written", "Cache read"),
        LineHeader = new LineRow("", "Added", "Removed", "Edits"),

        Sessions = count => count == 1 ? "1 session" : $"{count} sessions",
        Subagents = count => count == 1 ? "1 subagent" : $"{count} subagents",
        ActivityPeak = count => $"3h max {count}",
        NotRecorded = "not recorded",
        Peak = "peak",
        NoSessionWorking = "No session is working right now.",
        WorkingFor = duration => $"for {duration}",

        StatuslineWaiting = "waiting for data",
        Usage = """
            Claude Usage Overlay

              claude-usage-overlay.exe                         Start the overlay
              claude-usage-overlay.exe --install-statusline    Register as the statusline in Claude Code
              claude-usage-overlay.exe --uninstall-statusline  Remove the entry and restore the previous state
              claude-usage-overlay.exe --statusline [--wrap "<command>"]
                                                               Called by Claude Code (JSON on stdin)
            """,
        UnknownArgument = argument => $"Unknown argument: {argument}",
        Error = message => $"Error: {message}",
        Installed = file => $"Statusline registered in {file}.",
        InstalledWrapped = file => $"Statusline registered in {file}; your previous statusline keeps running through --wrap.",
        AlreadyInstalled = "The statusline is already registered.",
        InvalidSettings = file => $"{file} is not valid JSON. Nothing changed.",
        BackupNote = file => $"Backup: {file}. New Claude Code sessions pick up the change.",
        RestoredExactly = file => $"{file} is restored (byte for byte as it was before the setup).",
        RestoredStatusLineOnly = "settings.json has changed since the setup: only the statusline was reset, all other changes stay.",
        NotInstalled = "The statusline was not registered by this program.",
        LeftUntouched = "The statusline in settings.json no longer belongs to this program; nothing changed.",

        MenuToggle = "Show/hide",
        MenuClickThrough = "Click-through",
        MenuOpacity = "Opacity",
        MenuAccount = "Account",
        MenuActiveSession = "Active session",
        MenuAllAccounts = "Show all",
        MenuAutomaticLanguage = "Automatic (Windows)",
        MenuAutostart = "Start with Windows",
        MenuFallback = "Query api.anthropic.com (every 5 min)",
        MenuFallbackHint = "Fetches the usage with Claude Code's token while no statusline data arrives. Unofficial endpoint; the token is never stored.",
        MenuTokens = "Token counter (7 days, month)",
        MenuTokensHint = "Counts the output tokens from the local Claude Code logs on this computer, across all accounts. Point at the line for details.",
        MenuLines = "Line counter (code, 7 days, month)",
        MenuLinesHint = "Counts the file changes Claude Code made, from the local logs: added and removed lines. Rejected changes and changes made by shell commands do not count.",
        MenuActivity = "Activity (sessions, subagents)",
        MenuActivityHint = "Shows how many Claude Code sessions and subagents are working on this computer right now, with a chart of the last 3 hours.",
        MenuSettings = "Open settings",
        MenuAbout = "About",
        MenuExit = "Exit",
        AboutLinks =
        [
            ("By Holger Kreißl", "https://ledgerofchance.com/author.html"),
            ("Book: The Ledger of Chance", "https://ledgerofchance.com/"),
            ("LinkedIn", "https://www.linkedin.com/in/kreissl/"),
            ("X (Twitter)", "https://x.com/dixus"),
            ("Instagram", "https://www.instagram.com/_dixus"),
            ("Source code on GitHub", "https://github.com/dixus/claude-usage-overlay"),
        ],
        FirstStartNotice = "Fetches your usage from api.anthropic.com every 5 minutes with Claude Code's token. You can switch this off in the menu.",
        AlreadyRunning = hotkey => $"Already running and visible. Right-click the window for the menu; {hotkey} hides and shows it.",
    };

    /// <param name="language">Value from the config; anything but "de" and "en" follows Windows.</param>
    public static Texts For(string language, bool germanWindows) => language switch
    {
        GermanCode => German,
        EnglishCode => English,
        _ => germanWindows ? German : English,
    };

    public static Texts For(OverlayConfig config) => For(config.Language, IsGermanWindows());

    /// <summary>
    /// Asks Windows itself: the program is built with InvariantGlobalization, so CurrentUICulture is always
    /// the invariant culture. The low 10 bits of a language id are the language without its region.
    /// </summary>
    private static bool IsGermanWindows() => (GetUserDefaultUILanguage() & 0x3FF) == 0x07;

    private static string Rounded(double value) => Math.Round(value, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);

    [DllImport("kernel32.dll")]
    private static extern ushort GetUserDefaultUILanguage();
}
