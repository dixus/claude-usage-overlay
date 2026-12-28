# Spec: Claude Usage Overlay für Windows

19\. Dez. 2026 · @Holger

## Ziel und Abgrenzung

Ein kleines Windows-Overlay zeigt dauerhaft den Verbrauch des Claude-Abos: das 5-Stunden-Fenster und das 7-Tage-Fenster, jeweils als Prozentwert mit Countdown bis zum Reset. Es ersetzt den Blick in `/usage` bzw. Einstellungen → Nutzung.

Im Umfang:

- Rahmenloses Always-on-top-Fenster, ca. 220 × 70 px, frei verschiebbar
- Zwei Balken (Session 5 h, Woche 7 d) mit Prozent und Restzeit bis zum Reset
- Tray-Icon für Einstellungen, Ein-/Ausblenden und Beenden
- Optional zuschaltbar: Token-Zähler für 7 Tage und Monat aus den lokalen Logs
- Optional zuschaltbar: Zeilen-Zähler (hinzugefügte und entfernte Codezeilen) aus denselben Logs
- Optional zuschaltbar: laufende Sitzungen und Subagents mit Diagramm der letzten 3 Stunden

Nicht im Umfang:

- Kein Cloud-Dienst, kein eigenes Backend, keine Telemetrie
- Kein Lesen von Prompts, Code oder Chat-Inhalten
- Keine Unterstützung für API-Key-Abrechnung (Console); nur Abo-Limits
- Kein macOS/Linux in Version 1

## Datenquellen

Die Limits kommen aus zwei Quellen: der Statusline von Claude Code und dem inoffiziellen Usage-Endpoint. Anthropic bietet dafür keine dokumentierte öffentliche API.

Ursprünglich war die Statusline die Hauptquelle und der Endpoint ein abschaltbarer Fallback. Seit dem 19.12.2026 ist der Endpoint **standardmäßig an**: Die VS-Code-Erweiterung von Claude Code zeigt keine Statusline und führt das Kommando nach allem, was bekannt ist, auch nicht aus (Feature-Request anthropics/claude-code#20207, als „not planned“ geschlossen). Wer Claude Code im VS-Code-Panel nutzt, bekäme sonst nie Werte. Die Statusline bleibt die genauere Quelle für Terminal-Nutzer: Sie liefert nach jeder Antwort sofort und ohne Netzwerkzugriff; solange sie liefert, fragt der Poller nicht. Ausnahme (28.12.2026): Ist für das Konto ein Wochenlimit je Modell bekannt, das die Statusline nicht liefert, fragt er weiter alle 5 Minuten.

| Quelle | Liefert | Status | Einsatz |
| --- | --- | --- | --- |
| Statusline-JSON, Feld `rate_limits` | `five_hour` und `seven_day`, je `used_percentage` und `resets_at` (Epoch-Sekunden) | Offiziell, laut Changelog seit Claude Code 2.1.80 | Primärquelle |
| `GET https://api.anthropic.com/api/oauth/usage` | `five_hour`, `seven_day` (teils auch `seven_day_opus`, `seven_day_sonnet`, `extra_usage`), Wochenlimits je Modell in `limits[]`, je `utilization` (0–100) und `resets_at` (ISO-String, `null` bei inaktivem Fenster) | Inoffiziell, undokumentiert | Fallback, standardmäßig aus |
| JSONL-Logs unter `~/.claude/projects/` | Input-, Output- und Cache-Tokens je Nachricht; Patches ausgeführter Dateiänderungen | Lokale Dateien, Format nicht garantiert | Nur Token- und Zeilen-Zähler (Phase 4) |

Der Fallback-Aufruf braucht zwei Header: `Authorization: Bearer <OAuth-Token>` und `anthropic-beta: oauth-2025-04-20`. Das Token legt Claude Code beim Login lokal ab, unter Windows in `%USERPROFILE%\.claude\.credentials.json`, Feld `claudeAiOauth.accessToken`, Ablauf in `claudeAiOauth.expiresAt` (Epoch-Millisekunden); siehe `docs/findings.md`.

Die Statusline liefert nur Werte, während eine Claude-Code-Session läuft und die Statusline neu gezeichnet wird. Zwischen Sessions altern die Daten; das Overlay zeigt das an. Die erste Payload jeder Session kommt vor der ersten API-Antwort und hat noch kein `rate_limits`.

## Architektur und Tech-Stack

Eine einzige ausführbare Datei (`claude-usage-overlay.exe`) arbeitet in zwei Modi und tauscht Daten über eine lokale Cache-Datei aus. Stack: .NET 10 (C#) mit WPF für das Fenster und WinForms nur für das Tray-Icon, veröffentlicht als selbstständige Single-File-Exe. Ursprünglich geplant war Rust mit Tauri 2; auf dem Zielrechner fehlen Rust und die MSVC Build Tools, deshalb gilt die vorgesehene Ausweichlösung (Befund in `docs/findings.md`).

1. **Statusline-Modus** (`--statusline`): Claude Code ruft die Exe als `statusLine`-Kommando auf und übergibt JSON per stdin. Die Exe extrahiert `rate_limits`, schreibt die Cache-Datei atomar (Temp-Datei, dann Umbenennen), gibt eine kurze Statuszeile auf stdout aus und beendet sich. Laufzeit unter 100 ms (ursprünglich 50 ms; der .NET-Prozessstart allein liegt bei rund 80 ms, siehe `docs/findings.md`, Abschnitt 6).
   Eine Payload ohne `rate_limits` lässt die Cache-Datei unverändert, damit ein Session-Start die Werte der vorigen Session nicht löscht.
2. **Cache-Dateien**: `%LOCALAPPDATA%\ClaudeUsageOverlay\usage.json` hält den Stand der aktiven Session; daneben liegt je bekanntem Konto eine Kopie `usage.<organizationUuid>.json` (siehe „Konten“). Diese Dateien sind die einzige Schnittstelle zwischen beiden Modi.
3. **Overlay-Modus** (Standard ohne Argument): WPF-Fenster, das die Cache-Datei per File-Watcher beobachtet und neu zeichnet. Der Countdown läuft lokal im Sekundentakt, ohne neue Daten zu holen.
4. **Fallback-Poller** (standardmäßig an, im Tray abschaltbar): Thread im Overlay-Modus, der den OAuth-Endpoint abfragt, wenn der älteste Wert der Cache-Datei älter als 5 Minuten ist, und das Ergebnis in dieselbe Datei schreibt.

Schema der Cache-Datei:

```json
{
  "schema": 1,
  "source": "statusline",
  "fetched_at": "2026-12-19T08:40:00Z",
  "five_hour": { "used_pct": 42.0, "resets_at": "2026-12-19T11:00:00Z" },
  "seven_day": { "used_pct": 14.0, "resets_at": "2026-12-23T07:30:00Z" },
  "account": { "id": "<organizationUuid>", "plan": "Ultra", "organization": "…" },
  "scoped": [{ "label": "Fable", "used_pct": 94.9, "resets_at": "2026-12-23T07:30:00Z", "fetched_at": "2026-12-19T08:38:00Z" }]
}
```

`source` ist `statusline` oder `oauth`. `account` benennt die Organisation, mit der Claude Code beim Schreiben angemeldet war; ist sie nicht lesbar, ist das Feld `null`, und es entsteht keine Konto-Kopie. Fehlt ein Fenster in der Quelle, wird es als `null` geschrieben, nicht als 0. Ein inaktives Fenster (Prozent vorhanden, `resets_at` fehlt) wird mit `"resets_at": null` geschrieben und ohne Countdown angezeigt.

`scoped` hält die Wochenlimits je Modell (`null`, wenn keins bekannt ist), mit eigenem `fetched_at`: Nur der Endpoint liefert sie. Der Statusline-Modus übernimmt sie aus der Kopie desselben Kontos; ohne bekanntes Konto schreibt er `null`.

Wenn bereits eine eigene Statusline konfiguriert ist, reicht `--statusline --wrap "<bestehendes Kommando>"` stdin an dieses Kommando durch und gibt dessen Ausgabe unverändert zurück. Claude Code führt Statusline-Kommandos unter Windows über Git Bash aus; `--wrap` startet das bestehende Kommando deshalb ebenfalls über Git Bash (Rückfall `cmd.exe`).

## Funktionale Anforderungen

Das Overlay zeigt je Limit eine Zeile und bleibt über allen Fenstern sichtbar, ohne die Arbeit zu stören.

Anzeige:

- Zeile 1: `5h`, Balken, Prozent, Restzeit im Format `2h 35m`; entfällt, wenn die Quelle nur das 7-Tage-Fenster liefert (Ultra hat kein 5-Stunden-Limit, ergänzt 28.12.2026)
- Zeile 2: `7d`, Balken, Prozent, Reset als Wochentag und Uhrzeit in lokaler Zeitzone (`Mi 08:30`)
- Darunter je Modell mit eigenem Wochenlimit eine Zeile wie `7d`, beschriftet mit dem Modellnamen aus der Antwort (`Fable`); entfällt, wenn der Wert mehr als `stale_after_minutes` älter ist als die übrigen
- Balkenfarbe: neutral unter 70 %, gelb ab 70 %, rot ab 90 %; Schwellen konfigurierbar
- Daten älter als 10 Minuten: Anzeige abgedimmt plus Hinweis `vor 14 min`
- Keine Daten vorhanden: Text `Warte auf Claude Code`, keine 0-%-Balken
- Ist `resets_at` überschritten und kein neuer Wert da, wird das Fenster als `zurückgesetzt?` markiert statt den alten Prozentwert zu zeigen

Fenster:

- Rahmenlos, transparenter Hintergrund, immer im Vordergrund, nicht in der Taskleiste
- Verschiebbar per Drag; Position und Monitor werden gespeichert
- Klick-Durchlässigkeit umschaltbar (Standard: aus)
- Deckkraft einstellbar von 40 bis 100 %
- Globaler Hotkey zum Ein-/Ausblenden, Standard `Strg+Alt+U`
- Bleibt auf High-DPI- und Mehrmonitor-Setups scharf und an Ort und Stelle

Prognose (ergänzt 19.12.2026): Aus den Messpunkten der letzten 30 Minuten (mindestens 10 Minuten Abstand, je Konto, nur im Speicher) rechnet das Overlay hoch, wann das 5-Stunden-Fenster bei gleichem Tempo 100 % erreicht. Liegt dieser Zeitpunkt vor dem Reset, wird die Restzeit rot, und ein Tooltip nennt beide Zeiten. Ein neuer Reset-Zeitpunkt, ein Rückgang des Prozentwerts oder ein inaktives Fenster verwerfen die Messpunkte. Für das 7-Tage-Fenster gibt es keine Prognose: Das Tempo einer halben Stunde sagt über Tage nichts.

Tray-Menü: Ein-/Ausblenden, Klick-Durchlässigkeit, Deckkraft, Konto (siehe „Konten“), Sprache, Autostart mit Windows, Fallback an/aus, Einstellungen öffnen, Beenden; dazu „Über“ mit Version, Autor, Buch, LinkedIn, X, Instagram und Quellcode, deren Einträge den Browser öffnen (das Programm selbst spricht weiterhin nur mit api.anthropic.com).

Konfiguration liegt als `config.json` neben der Cache-Datei. Ein Befehl `--install-statusline` trägt das Kommando in `%USERPROFILE%\.claude\settings.json` ein, sichert die Datei vorher und wickelt eine vorhandene Statusline automatisch über `--wrap` ein. `--uninstall-statusline` stellt den vorherigen Zustand wieder her.

Sprache (ergänzt 28.12.2026): Deutsch auf deutschem Windows, sonst Englisch; `language` in `config.json` (`auto`, `de`, `en`) oder das Tray-Untermenü „Sprache / Language“ legt sie fest und wirkt sofort. Alle Texte und Zahlenformate stehen in `Texts.cs` und werden als Parameter durchgereicht. Der Statusline-Modus liest die Konfiguration nur, wenn er einen übersetzten Text ausgibt; Logs und Dateiformate sind sprachunabhängig. Die Beispiele in dieser Spec zeigen die deutsche Fassung.

## Konten

Holger arbeitet mit zwei Claude-Organisationen (Firma mit Team-Plan, privat mit Ultra) und wechselt die Anmeldung in Claude Code, wenn ein Kontingent erschöpft ist. Das Overlay merkt sich deshalb je Konto den letzten Stand und schaltet die **Anzeige** um. Die Anmeldung selbst wechselt es nie: Claude Code hält pro Konfigordner nur ein Token, und `.credentials.json` wird weder geschrieben noch kopiert (Entscheidung 19.12.2026).

- **Identität:** Die Statusline-Payload nennt kein Konto. Der Statusline-Modus und der Fallback lesen deshalb `oauthAccount` aus Claude Codes Zustandsdatei `.claude.json` (`%USERPROFILE%\.claude.json`, bei gesetztem `CLAUDE_CONFIG_DIR` in diesem Ordner): `organizationUuid` als Schlüssel, `planDisplayName` und `organizationName` für die Beschriftung. Nichts anderes aus der Datei wird ausgewertet. Beide Konten laufen unter derselben E-Mail, deshalb zählt die Organisation, nicht der Account.
- **Ablage:** Jeder Snapshot mit bekanntem Konto wird zusätzlich nach `usage.<organizationUuid>.json` geschrieben, atomar und als ganze Datei, damit zwei parallel laufende Sessions mit verschiedenen Konten einander nicht überschreiben.
- **Ansichten** (`account_view` in `config.json`): `active` folgt wie bisher `usage.json` und zeigt den Kontonamen als Titel, sobald mehr als ein Konto bekannt ist; `all` zeigt je Konto einen Block untereinander, sortiert nach Name; eine Konto-Id zeigt nur dieses Konto, ohne Daten als „Warte auf Claude Code“ unter seinem Namen. Jeder Block hat seine eigene Veraltet-Anzeige.
- **Beschriftung:** `account_labels[id]` aus `config.json`, sonst der Plan-Name („Ultra“, „Team“), sonst der Organisationsname, sonst die ersten 8 Zeichen der Id.
- **Umschalten:** Tray-Untermenü „Konto“ (Aktive Session, je Konto, Alle anzeigen) oder Doppelklick auf das Overlay, das der Reihe nach durchschaltet.

## Token-Zähler

Optional (`token_counter_enabled`, Standard aus). Eine dritte Zeile zeigt `Tokens 7 T: 14,0 Mio. · Dez: 36,2 Mio.`, der Tooltip der Zeile heute, 7 Tage, laufenden und vorigen Monat mit Output, Input, Cache geschrieben und Cache gelesen. Die Zeile nennt nur Output: Die Gesamtsumme besteht fast ganz aus gelesenem Cache und sagt wenig aus (Entscheidung 19.12.2026, ersetzt den ursprünglich geplanten Tageszähler).

- **Zeiträume:** Kalendertage in lokaler Zeitzone; „7 Tage“ ist heute plus die 6 Tage davor.
- **Lesen:** höchstens einmal pro Minute im Hintergrund, je Datei ab der gemerkten Position und nur vollständige Zeilen. Ausgewertet werden `type`, `timestamp`, `message.id`, `message.model` und `message.usage`, nie Inhalte.
- **Doppelte Zeilen:** Claude Code schreibt eine Nachricht mehrfach, teils mit wachsenden Zahlen. Je Nachrichten-Id zählt der höchste Wert, gemerkt werden die letzten 32 Ids je Datei. Kopien in anderen Dateien werden nicht erkannt (Befund in `docs/findings.md`, Abschnitt 9).
- **Ablage:** `tokens-state.json` hält Tagessummen je Modell und Lesepositionen in einer Datei, damit beide nach einem Abbruch zusammenpassen. Die Summen bleiben, wenn Claude Code die Logs löscht. Eine defekte Datei wird als `.bad` beiseitegelegt.
- **Konten:** Die Logs nennen kein Konto; der Zähler summiert über alle.

## Zeilen-Zähler

Optional (`line_counter_enabled`, Standard aus; ergänzt am 19.12.2026). Eine Zeile zeigt `Zeilen 7 T: +5.793 / −2.531 · Dez: +9.102 / −3.400`, der Tooltip heute, 7 Tage, laufenden und vorigen Monat mit hinzugefügten und entfernten Zeilen und der Zahl der Änderungen.

- **Quelle:** dieselben Logs und derselbe Lesedurchgang wie beim Token-Zähler. Eine ausgeführte Änderung über Edit oder Write hinterlässt eine `user`-Zeile mit `toolUseResult.structuredPatch`; gezählt werden die Patch-Zeilen mit `+` und `-`. Eine neue Datei (`type: create`) hat einen leeren Patch, gezählt werden die Zeilen von `content`. Abgelehnte oder fehlgeschlagene Änderungen tragen statt des Objekts einen Fehlertext und zählen nicht (Befund in `docs/findings.md`, Abschnitt 11).
- **Nicht erfasst:** Änderungen per Shell-Befehl. Das entspricht der Zeilenstatistik von Claude Code selbst.
- **Nachlesen:** Fehlt in `tokens-state.json` der Zeilenstand (Datei einer älteren Version), liest der Zähler die für Tokens bereits gelesenen Bereiche einmal nach und merkt sich den Tag als `lines_first_scan`; der Hinweis auf unvollständige Vormonate richtet sich danach.
- **Datenschutz:** Von jeder Patch-Zeile wird nur das erste Zeichen ausgewertet; Inhalte werden nicht gespeichert (Test `Message_and_file_contents_are_not_stored`).

## Aktivität

Optional (`activity_enabled`, Standard aus; ergänzt am 19.12.2026). Eine Zeile nennt die arbeitenden Sitzungen und laufenden Subagents und ist zugleich die Legende des gestapelten Balkendiagramms darunter.

- **Sitzungen:** `~/.claude/sessions/<pid>.json` mit `status: "busy"`, deren Prozess lebt und dieselbe Startzeit hat. Wartende Sitzungen zählen nicht.
- **Subagents:** `agent-*.meta.json` unter `projects/*/<sessionId>/subagents` ohne `finished: true`, jünger als der Sitzungsprozess und mit einem Lebenszeichen in den letzten 30 Minuten (abgebrochene Subagents werden nie als beendet markiert).
- **Diagramm:** 3 Stunden in 36 Balken zu 5 Minuten, je Balken der Moment mit den meisten Agents. Nicht aufgezeichnete Zeit bleibt ohne Grundlinie. Die Skala reicht mindestens bis 4.
- **Tooltip:** über den Zahlen die arbeitenden Projekte (Ordnername, Dauer, Subagents), über dem Diagramm die Werte des Balkens.
- **Abfrage und Ablage:** alle 5 Sekunden im Hintergrund; `activity.json` enthält nur Zeitpunkte und Anzahlen. Die `.key`-Dateien neben den Sitzungen werden nie gelesen.
- **Risiko:** Beide Formate sind undokumentiert. Fehlen Felder, zeigt das Widget 0 statt eines Fehlers.

## Sicherheit und Risiken

Das OAuth-Token ist gleichwertig mit einem Passwort und verlässt den Rechner nur in Richtung `api.anthropic.com`. Der Statusline-Pfad kommt ganz ohne Token aus.

Regeln für den Fallback:

- Token erst unmittelbar vor dem Aufruf aus der Credentials-Datei lesen und danach verwerfen; nie in Cache, Konfiguration oder Logs schreiben
- Nur HTTPS an genau einen Host (`api.anthropic.com`); keine weiteren Netzwerkziele im gesamten Programm
- Höchstens ein Aufruf alle 5 Minuten; bei HTTP 429 oder 5xx exponentiell zurückfahren bis 30 Minuten
- Abgelaufenes Token nicht selbst erneuern: ein eigener Refresh könnte die Anmeldung von Claude Code ungültig machen. Stattdessen Daten als veraltet anzeigen
- Credentials-Datei nur lesen, nie schreiben

Bekannte Risiken:

- **Inoffizieller Endpoint:** Pfad, Header und Antwortformat können sich ohne Ankündigung ändern. Unbekannte Felder ignorieren, fehlende tolerieren, bei Parse-Fehlern den Fallback still deaktivieren.
- **Nutzungsbedingungen:** Die Verwendung des Claude-Code-Tokens außerhalb von Claude Code ist nicht ausdrücklich freigegeben. Deshalb ist der Poller im Tray abschaltbar, dort und im README als inoffiziell gekennzeichnet, und der erste Start weist mit einer Tray-Meldung darauf hin.
- **Team-Plan:** Der Endpoint liefert bei Team-Konten möglicherweise die persönliche Organisation statt des Teams; für Enterprise-Pläne gibt er laut einem GitHub-Issue gar keine Nutzungsdaten zurück. Vor dem Bau verifizieren.
- **Fehlendes `rate_limits`-Feld:** Ein GitHub-Issue berichtet, dass das Feld zeitweise in der Statusline-Payload fehlte. Das Overlay behandelt das als „keine Daten“, nicht als Fehler.
- **Logs:** Das Programm loggt nur Zeitstempel, Quelle und HTTP-Status, niemals Header oder Payloads.

## Umsetzungsschritte und Akzeptanzkriterien

Die Umsetzung läuft in fünf Phasen; nach Phase 2 ist das Tool benutzbar. Jede Phase endet mit grünen Tests und einem Commit.

1. **Phase 0, Verifikation:** Die offenen Punkte aus dem letzten Abschnitt klären und die Ergebnisse in `docs/findings.md` festhalten. Bei Abweichungen diese Spec anpassen, bevor Code entsteht.
2. **Phase 1, Statusline-Modus:** `--statusline`, `--wrap`, Cache-Datei, `--install-statusline` und `--uninstall-statusline`. Unit-Tests mit aufgezeichneten Statusline-Payloads, auch einer ohne `rate_limits`.
3. **Phase 2, Overlay:** Fenster, Balken, Countdown, Veraltet-Anzeige, Tray, Hotkey, gespeicherte Position, Autostart.
4. **Phase 3, Fallback:** OAuth-Poller nach den Sicherheitsregeln, im Tray schaltbar, Tests gegen einen lokalen Mock-Server.
5. **Phase 4, Token-Zähler (optional):** umgesetzt am 19.12.2026 wie im Abschnitt „Token-Zähler“ beschrieben; Dateien nur lesen, Inhalte von Nachrichten nicht auswerten. Am selben Tag um den Zeilen-Zähler ergänzt (Abschnitt „Zeilen-Zähler“).

Ergänzung vom 19.12.2026, nach Phase 3 umgesetzt: der Konto-Umschalter aus dem Abschnitt „Konten“.

Akzeptanzkriterien:

- [ ] Die Werte im Overlay weichen höchstens 1 Prozentpunkt von `/usage` in Claude Code ab
- [ ] Nach einer neuen Statusline-Payload aktualisiert sich das Overlay innerhalb von 2 Sekunden
- [ ] `--statusline` braucht eingeschwungen unter 100 ms und gibt bei jedem Fehler trotzdem eine gültige Statuszeile mit Exit-Code 0 zurück
- [ ] Eine bestehende Statusline funktioniert nach `--install-statusline` unverändert weiter; `--uninstall-statusline` stellt `settings.json` bytegleich wieder her
- [ ] Ohne Cache-Datei, mit defekter Cache-Datei und mit fehlendem `rate_limits` stürzt nichts ab
- [ ] Bei deaktiviertem Fallback öffnet das Programm keine einzige Netzwerkverbindung
- [ ] Das Token taucht in keiner vom Programm geschriebenen Datei auf (Test durchsucht Cache, Konfiguration und Logs)
- [ ] Im Leerlauf unter 1 % CPU und unter 80 MB RAM (Private Bytes; Messung in `docs/findings.md`, Abschnitt 8)
- [ ] Position bleibt nach Neustart, Monitorwechsel und DPI-Änderung erhalten oder fällt sichtbar auf den Hauptmonitor zurück
- [ ] Nach einem Kontowechsel in Claude Code zeigt „Alle anzeigen“ beide Stände, den älteren mit Alter; die Anmeldung ändert das Overlay nie
- [ ] Ein Release-Build erzeugt eine einzelne portable Exe; README beschreibt Installation, Statusline-Einrichtung und Deinstallation

## Offene Punkte für Phase 0

Vier Annahmen dieser Spec stammen aus Community-Quellen und sind auf dem Zielrechner zu prüfen, bevor Code entsteht.

- [x] Enthält die Statusline-Payload auf diesem Rechner mit dem Team-Plan das Feld `rate_limits`? Prüfen mit einem Statusline-Kommando, das stdin in eine Datei schreibt. Feldnamen und Datumsformat (`resets_at` als ISO-String oder Epoch-Sekunden) notieren.
- [x] Wo legt die installierte Claude-Code-Version unter Windows die Credentials ab (Datei unter `%USERPROFILE%\.claude\` oder Windows-Anmeldeinformationsverwaltung) und wie heißt das Token-Feld?
- [x] Was liefert ein einzelner manueller Aufruf des Usage-Endpoints für dieses Konto: Team-Werte, persönliche Werte oder leere Felder? Antwortstruktur ohne Token dokumentieren.
- [x] Sind Rust-Toolchain und WebView2 vorhanden? Falls Tauri auf dem Rechner nicht baut, ist .NET 8 mit WPF die Ausweichlösung bei unveränderter Architektur.

Ergebnisse: `docs/findings.md` (19.12.2026). Beide Quellen liefern Werte, die Ausweichlösung .NET ist gewählt.

Liefert die Statusline kein `rate_limits` und der Endpoint keine Team-Werte, endet die Arbeit nach Phase 0 mit einem kurzen Befund statt mit einem Overlay.

## Quellen

- [Produktseite VibeTV „Claude TV“](https://vibetv.shop/products/claude-tv): Funktionsweise der Begleit-App, Hinweis zu Team-Tarifen
- [Claude Code Issue #40094](https://github.com/anthropics/claude-code/issues/40094): `rate_limits` in der Statusline seit 2.1.80, zeitweise fehlend
- [Claude Code Issue #34348](https://github.com/anthropics/claude-code/issues/34348): Usage-Endpoint ohne Daten für Enterprise-Pläne
- [cship, `usage_limits.rs`](https://docs.rs/crate/cship/1.7.0/source/src/usage_limits.rs): Endpoint, Header und Antwortfelder
- [Desk-Clock-Projekt auf DEV](https://dev.to/shavindrasn/turning-a-desk-clock-into-a-claude-code-usage-meter-p1p): JSONL-Logs unter `~/.claude/projects/`
