# Claude Usage Overlay

*[English version](README.md)*

Kleines Windows-Overlay, das den Verbrauch des Claude-Abos dauerhaft anzeigt: das 5-Stunden-Fenster und das 7-Tage-Fenster, jeweils mit Prozent und Zeit bis zum Reset. Konten ohne 5-Stunden-Limit (Ultra) zeigen nur das 7-Tage-Fenster. Gilt für ein Modell ein eigenes Wochenlimit (zum Beispiel Fable), bekommt es eine weitere Zeile; diesen Wert liefert nur die Abfrage bei api.anthropic.com. Die Werte kommen aus der Statusline von Claude Code; wer mit mehreren Konten arbeitet, schaltet die Anzeige zwischen ihnen um.

<img src="docs/overlay-de.png" width="242" alt="Das Overlay mit einem Ultra-Abo: 7d 89 %, Fable 95 %, beide bis Di 11:00; Token und geänderte Codezeilen, laufende Sitzungen und Subagents mit Diagramm">

Die Exe ist nicht signiert, Windows SmartScreen warnt deshalb beim ersten Start. Das Overlay nutzt standardmäßig das Token von Claude Code für eine nicht dokumentierte Schnittstelle von Anthropic; Einzelheiten und Abschalten siehe [Abfrage bei Anthropic](#abfrage-bei-anthropic-standardquelle-inoffiziell).

## Voraussetzungen

- Windows 10/11 (x64).
- Claude Code ab 2.1.80 (liefert `rate_limits` in der Statusline) mit Git for Windows, das Claude Code ohnehin braucht.
- Für das ZIP ist kein .NET nötig, die Laufzeit steckt in der Exe. Nur die kleine Exe braucht die [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0).

## Installation

1. Eine Variante von [Releases](https://github.com/dixus/claude-usage-overlay/releases/latest) herunterladen oder mit `.\scripts\publish.ps1` selbst nach `artifacts\` bauen:

   | Datei | Größe | Für wen |
   |---|---|---|
   | `claude-usage-overlay.zip` | 67 MB, entpackt 166 MB | Empfohlen: entpacken und starten, sonst nichts nötig |
   | `claude-usage-overlay-small.exe` | 0,9 MB | Wer die .NET 10 Desktop Runtime (x64) hat; startet langsamer, was vor allem die Statusline betrifft |
   | `claude-usage-overlay.exe` | 166 MB | Dieselbe Exe wie im ZIP, ungepackt |

2. Exe an einen festen Ort legen, zum Beispiel `%LOCALAPPDATA%\Programs\ClaudeUsageOverlay\`, und starten. Wer in Claude Code angemeldet ist, sieht nach wenigen Sekunden die Werte: Das Overlay fragt alle 5 Minuten die Usage-Schnittstelle von Anthropic ab (siehe unten). Im Tray-Menü „Autostart mit Windows“ einschalten.
3. Optional für Terminal-Nutzer, die Werte nach jeder Antwort sofort und ohne Netzwerkzugriff wollen:

   ```powershell
   claude-usage-overlay.exe --install-statusline
   ```

   Das trägt das Kommando in `%USERPROFILE%\.claude\settings.json` ein und sichert die Datei vorher nach `%LOCALAPPDATA%\ClaudeUsageOverlay\settings.backup.json`. Eine bereits vorhandene Statusline läuft über `--wrap` unverändert weiter; nach einem Umzug der Exe die Statusline neu eintragen. Wirkt ab der nächsten Session; die erste Payload jeder Session enthält noch keine Werte. Die VS-Code-Erweiterung von Claude Code führt die Statusline nicht aus, dort bleibt es bei der Abfrage.

Beim allerersten Start einer frisch gebauten Exe kann der Virenscanner einige Sekunden brauchen.

## Bedienung

- Fenster: ziehen zum Verschieben, Rechtsklick für das Menü, Doppelklick für das nächste Konto.
- Es läuft nur eine Instanz: Ein weiterer Start der Exe blendet das laufende Overlay ein und meldet sich mit einer Tray-Benachrichtigung.
- Hotkey `Strg+Alt+U`: Overlay ein- und ausblenden (in `config.json` änderbar).
- Tray-Menü: Ein-/Ausblenden, Klick-Durchlässigkeit, Deckkraft, Konto, Sprache, Autostart mit Windows, Abfrage bei api.anthropic.com, Token-Zähler (7 Tage, Monat), Zeilen-Zähler (Code), Aktivität (Sitzungen, Subagents), Einstellungen öffnen, Über (Version, Autor, Buch, Quellcode; öffnet den Browser), Beenden.
- Balkenfarbe: neutral unter 70 %, gelb ab 70 %, rot ab 90 %. Daten älter als 10 Minuten werden abgedimmt und mit „vor 14 min“ markiert. Ohne Daten steht „Warte auf Claude Code“; ist der Reset-Zeitpunkt überschritten, „zurückgesetzt?“.
- Prognose: Das Overlay merkt sich das Tempo der letzten halben Stunde. Reicht das 5-Stunden-Fenster bei gleichem Tempo nicht bis zum Reset, wird die Restzeit rot; der Tooltip darauf nennt, wann es aufgebraucht wäre. Die Prognose braucht mindestens zwei Messpunkte im Abstand von 10 Minuten.

## Konten

Wer mit mehreren Claude-Organisationen arbeitet, zum Beispiel dem Team-Plan der Firma und einem privaten Ultra-Abo, und die Anmeldung in Claude Code wechselt: Das Overlay merkt sich je Konto den letzten Stand. Im Menü „Konto“ stehen „Aktive Session“ (folgt der laufenden Session), jedes bekannte Konto und „Alle anzeigen“ (untereinander). Die Namen stammen aus dem Plan („Ultra“, „Team“) und lassen sich in `config.json` unter `account_labels` überschreiben.

Das Konto wird aus Claude Codes Zustandsdatei `.claude.json` gelesen (nur das Objekt `oauthAccount`). Die Anmeldung selbst wechselt das Overlay nicht.

## Konfiguration

`%LOCALAPPDATA%\ClaudeUsageOverlay\config.json`, über Tray → „Einstellungen öffnen“ erreichbar. Änderungen wirken sofort, fehlende Werte behalten ihre Standards:

```json
{
  "warning_threshold": 70,
  "critical_threshold": 90,
  "opacity": 0.9,
  "language": "auto",
  "click_through": false,
  "hotkey": "Ctrl+Alt+U",
  "visible": true,
  "stale_after_minutes": 10,
  "fallback_enabled": true,
  "token_counter_enabled": false,
  "line_counter_enabled": false,
  "activity_enabled": false,
  "account_view": "active",
  "account_labels": { "<organizationUuid>": "Firma" },
  "position": null
}
```

`hotkey`: Strg/Ctrl, Alt, Shift/Umschalt oder Win plus Buchstabe, Ziffer oder F1 bis F24. `account_view`: `active`, `all` oder eine Konto-Id (der Teil zwischen `usage.` und `.json` der Kontodatei). `language`: `auto` (Deutsch auf deutschem Windows, sonst Englisch), `de` oder `en`; auch im Tray-Menü unter „Sprache / Language“.

## Abfrage bei Anthropic (Standardquelle, inoffiziell)

Standardmäßig an, im Tray-Menü abschaltbar; der erste Start weist mit einer Tray-Meldung darauf hin. Das Overlay fragt `https://api.anthropic.com/api/oauth/usage` mit dem Token von Claude Code ab, sobald die Statusline länger als 5 Minuten nichts geliefert hat, also auch zwischen Sessions und im VS-Code-Panel. Ist für das Konto ein Wochenlimit je Modell bekannt, fragt es auch bei laufender Statusline alle 5 Minuten, weil sie diesen Wert nicht enthält. Das Token wird unmittelbar vor dem Aufruf aus `.credentials.json` gelesen, nie gespeichert und nie erneuert. Höchstens ein Aufruf alle 5 Minuten; bei 429 oder 5xx wartet das Overlay bis zu 30 Minuten, bei einer unverständlichen Antwort schaltet es die Abfrage bis zum Neustart ab. Der Endpoint ist von Anthropic nicht dokumentiert, die Nutzung des Tokens außerhalb von Claude Code nicht ausdrücklich freigegeben.

## Token-Zähler

Standardmäßig aus, im Tray-Menü einschaltbar. Eine dritte Zeile zeigt die Output-Tokens der letzten 7 Tage (heute und die 6 Tage davor) und des laufenden Monats. Zeigt die Maus auf die Zeile, erscheinen heute, 7 Tage, dieser und der vorige Monat mit Output, Input und Cache; bei eingeschalteter Klick-Durchlässigkeit geht das nicht.

- Quelle sind die Logs von Claude Code unter `%USERPROFILE%\.claude\projects`, nur auf diesem Rechner und über alle Konten zusammen. claude.ai und andere Geräte fehlen. Ausgewertet werden nur Zeitpunkt, Modell, Nachrichten-Id und Token-Zahlen, keine Inhalte.
- Claude Code löscht Logs standardmäßig nach 30 Tagen. Das Overlay speichert deshalb Tagessummen je Modell. Was vor dem ersten Einschalten schon gelöscht war, fehlt; ein betroffener Vormonat trägt ein `*`. Auch wenn der Zähler länger als 30 Tage aus ist, entstehen Lücken.
- Aus den Token-Zahlen lässt sich die Prozentanzeige nicht nachrechnen.

## Zeilen-Zähler

Standardmäßig aus, im Tray-Menü einschaltbar. Eine Zeile zeigt die Codezeilen, die Claude Code in den letzten 7 Tagen und im laufenden Monat hinzugefügt und entfernt hat, etwa `Zeilen 7 T: +5.793 / −2.531 · Dez: +9.102 / −3.400`. Zeigt die Maus auf die Zeile, erscheinen heute, 7 Tage, dieser und der vorige Monat mit hinzugefügten und entfernten Zeilen und der Zahl der Änderungen.

- Gezählt werden nur ausgeführte Änderungen über die Dateiwerkzeuge von Claude Code (Edit, Write). Abgelehnte Änderungen hinterlassen in den Logs nur eine Fehlermeldung und zählen nicht; Änderungen per Shell-Befehl (sed, Skripte, Generatoren) sind unsichtbar. Dieselbe Lücke hat die Zeilenstatistik von Claude Code selbst.
- Quelle sind dieselben Logs wie beim Token-Zähler, gelesen im selben Durchgang. Von jeder Patch-Zeile wird nur das Vorzeichen ausgewertet, der Text dahinter nicht gespeichert. Eine neue Datei zählt mit allen Zeilen ihres Inhalts.
- Beim ersten Start einer Version mit Zeilen-Zähler werden die bereits für Tokens gelesenen Logs einmal nachgelesen, soweit sie noch vorhanden sind.

## Aktivität

Standardmäßig aus, im Tray-Menü einschaltbar. Zeigt, wie viele Claude-Code-Sitzungen (blau) und Subagents (orange) auf diesem Rechner gerade arbeiten, alle 5 Sekunden aktualisiert. Das Diagramm darunter zeigt die letzten 3 Stunden; jeder Balken ist die höchste gleichzeitige Zahl innerhalb von 5 Minuten. Lücken heißen, dass das Overlay nicht aufgezeichnet hat.

Zeigt die Maus auf die Zahlen, erscheinen die arbeitenden Projekte; über dem Diagramm die Werte des Balkens. Offene, aber wartende Sitzungen zählen nicht. Gelesen werden nur die kleinen Statusdateien von Claude Code, keine Gespräche. Das Format ist nicht dokumentiert und kann sich mit einem Update ändern.

## Dateien

`%LOCALAPPDATA%\ClaudeUsageOverlay\`:

| Datei | Inhalt |
|---|---|
| `usage.json` | Stand der aktiven Session |
| `usage.<organizationUuid>.json` | Letzter Stand je Konto |
| `config.json` | Einstellungen |
| `tokens-state.json` | Token- und Zeilen-Zähler: Tagessummen und Lesepositionen der Logdateien. Löschen verwirft den Verlauf, der älter als die Logs ist |
| `activity.json` | Aktivität der letzten 3 Stunden, nur Anzahlen |
| `overlay.log` | Nur Zeitstempel, Quelle und Status, nie Payloads oder Token |
| `settings.backup.json`, `statusline-install.json` | Für `--uninstall-statusline` |

Die Umgebungsvariable `CLAUDE_USAGE_OVERLAY_DIR` verlegt dieses Verzeichnis; `CLAUDE_CONFIG_DIR` wird wie von Claude Code beachtet.

## Deinstallation

1. `claude-usage-overlay.exe --uninstall-statusline` stellt `settings.json` wieder her: bytegleich, wenn sie seit der Einrichtung unverändert ist, sonst nur den `statusLine`-Eintrag.
2. Overlay beenden (Tray → Beenden) und Autostart abschalten; der Eintrag heißt `ClaudeUsageOverlay` unter `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.
3. Exe und `%LOCALAPPDATA%\ClaudeUsageOverlay` löschen.

## Entwicklung

```powershell
dotnet build ClaudeUsageOverlay.sln
dotnet test ClaudeUsageOverlay.sln
.\scripts\publish.ps1
```

Spezifikation in `docs/spec.md`, geprüfte Befunde zu Claude Code und zum Usage-Endpoint in `docs/findings.md`.
