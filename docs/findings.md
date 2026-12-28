# Befunde Phase 0

Geprüft am 19.12.2026 auf dem Zielrechner (Windows 11, Claude Code 2.1.331, Team-Plan, Rate-Limit-Tier `default_claude_max_5x`).

## 1. Statusline-Payload enthält `rate_limits`

Geprüft mit einem Statusline-Kommando, das stdin in eine Datei schreibt (Claude Code über `--settings` mit einer Wegwerf-Konfiguration gestartet).

- Das Feld heißt `rate_limits` und enthält `five_hour` und `seven_day`, je `used_percentage` (Zahl, 0–100) und `resets_at`.
- **`resets_at` sind Epoch-Sekunden** (Zahl), keine ISO-Strings. Beispiel: `1797703200` = `2026-12-19T18:00:00Z`.
- **Die erste Payload einer Session hat kein `rate_limits`.** Claude Code zeichnet die Statusline beim Start, bevor eine API-Antwort da ist; erst ab der zweiten Payload (nach der ersten Antwort) ist das Feld enthalten.
  Folge für die Umsetzung: Eine Payload ohne `rate_limits` lässt die Cache-Datei **unverändert**. Würde sie `null` schreiben, löschte jeder Session-Start die gültigen Werte der vorigen Session.
- Bereinigte Payloads liegen als Testdaten unter `tests/ClaudeUsageOverlay.Tests/Fixtures/`.

## 2. Ablage der Credentials

- Datei `%USERPROFILE%\.claude\.credentials.json`, **nicht** die Windows-Anmeldeinformationsverwaltung.
- Struktur (nur Schlüssel): `claudeAiOauth.{accessToken, refreshToken, expiresAt, refreshTokenExpiresAt, scopes, subscriptionType, subscriptionTypeSource, rateLimitTier, accountUuid, organizationUuid}`, daneben `mcpOAuth`.
- Token-Feld: `claudeAiOauth.accessToken`. `expiresAt` ist ein Epoch-Wert in **Millisekunden**.
- Claude Code schreibt die Datei bei Token-Erneuerung neu (Änderungszeit lag Minuten vor der Prüfung).

## 3. Antwort des Usage-Endpoints

Ein einzelner Aufruf `GET https://api.anthropic.com/api/oauth/usage` mit `Authorization: Bearer …` und `anthropic-beta: oauth-2025-04-20`:

- HTTP 200, `application/json`.
- **Persönliche Werte des Team-Sitzes**, nicht leer: `seven_day.utilization = 100`, `resets_at = 2026-12-19T18:00:00+00:00`, identisch mit der Statusline-Payload derselben Minute.
- `five_hour.utilization = 0` mit `resets_at = null`, solange kein 5-Stunden-Fenster läuft. Das ist kein fehlendes Fenster, sondern ein inaktives: Das Overlay zeigt `0 %` ohne Countdown.
- `resets_at` ist hier ein **ISO-String mit Offset** (anders als in der Statusline).
- Zusätzliche Felder: `utilization_precise`, `limit_dollars`, `used_dollars`, `remaining_dollars`, `locked_reason` je Fenster; auf oberster Ebene u. a. `seven_day_opus`, `seven_day_sonnet`, `seven_day_oauth_apps` (alle `null`), `extra_usage`, `limits[]` (mit `kind`, `percent`, `severity`, `resets_at`), `meter` (`show_from`, `warning`, `critical`), `spend`, `seven_day_breakdown` sowie rund zwei Dutzend Felder mit Codenamen, die `null` sind. Das bestätigt das Risiko „Format kann sich ändern“: Der Parser liest nur `five_hour` und `seven_day` und ignoriert alles andere.

## 4. Toolchain

- Rust/Cargo: **nicht installiert**, MSVC Build Tools ebenfalls nicht. Tauri baut auf diesem Rechner nicht ohne mehrere GB Nachinstallation.
- .NET SDK 8.0.428 und 10.0.405 vorhanden.
- **Entscheidung (Holger, 19.12.2026):** Ausweichlösung aus der Spec, aber mit **.NET 10 (LTS) statt .NET 8**, WPF für das Fenster, WinForms nur für das Tray-Icon. Die Architektur (zwei Modi, Cache-Datei als einzige Schnittstelle) bleibt unverändert.

## 5. Shell der Statusline

Claude Code führt das `statusLine`-Kommando unter Windows über **Git Bash** aus (`$BASH_VERSION = 5.3.20`, `%COMSPEC%` wird nicht expandiert). Folgen:

- `--install-statusline` schreibt den Pfad der Exe mit Schrägstrichen und in Anführungszeichen, das bestehende Kommando für `--wrap` in einfachen Anführungszeichen (Bash-Quoting).
- `--wrap` startet das bestehende Kommando ebenfalls über Git Bash (`CLAUDE_CODE_GIT_BASH_PATH`, sonst `bash.exe` neben der Git-Installation), damit es sich exakt wie vorher verhält. `C:\Windows\System32\bash.exe` (WSL) wird bewusst nicht verwendet. Nur wenn keine Git Bash gefunden wird, fällt `--wrap` auf `cmd.exe /c` zurück.

## 6. Startzeit des Statusline-Modus

Gemessen am 19.12.2026 mit dem Release-Build (Self-contained Single-File mit ReadyToRun, 165 MB), Aufruf aus PowerShell mit vollständiger Payload, Median aus 10 bis 20 Läufen.

- Eingeschwungen **rund 80 ms** (Minimum 71 ms), davon etwa 20 ms Prozessstart-Grundkosten (`cmd /c exit`). Ohne Payload rund 55 ms. JIT-Schalter (`TieredPGO`, `TieredCompilation`) ändern nichts; ohne ReadyToRun kommen 100 ms dazu. Reflection-basiertes System.Text.Json kostete 40 ms, deshalb sind alle Serializer source-generiert.
- Framework-dependent (0,5 MB, braucht die .NET-10-Desktop-Runtime) und Self-contained als Ordner (253 Dateien) sind **nicht schneller**; der Debug-Build liegt bei 94 ms.
- **Der Virenscanner dominiert.** Auf dem Rechner läuft WithSecure Elements, Defender ist aus. Eine neu erzeugte Exe braucht beim ersten Start 11 bis 12 s und danach eine Zeit lang 450 bis 500 ms pro Start, bis der Scanner sie als bekannt behandelt; erst dann rund 80 ms. Exes unter `%TEMP%` werden bei jedem Start gescannt. Das trifft jede Build-Variante gleich.
- Git Bash kostet selbst rund 50 ms (`bash -c true`); Claude Code startet das Kommando darüber, die Gesamtlatenz liegt also bei etwa 130 ms.
- Unter 50 ms wäre nur mit Native AOT erreichbar. Das baut hier nicht (keine MSVC Build Tools, Abschnitt 4), und WPF ist nicht AOT-fähig.

Konsequenz: Das Budget in der Spec ist auf 100 ms angepasst, die Single-File-Exe bleibt.

Nachmessung mit Kontoerkennung (liest zusätzlich die echte `.claude.json`, 20 Läufe): Median 84 ms, Minimum 76 ms, p90 93 ms; ohne Payload 76 ms. Das Lesen der Zustandsdatei ist in der Streuung nicht sichtbar.

## 7. Kontoidentität für den Konto-Umschalter

Geprüft am 19.12.2026 mit Claude Code 2.1.353.

- Die Statusline-Payload enthält kein Feld für Konto oder Organisation. Die Doku (code.claude.com/docs/en/statusline) listet alle Top-Level-Felder, keines benennt das Konto. Sie sagt außerdem, `rate_limits` gebe es nur bei Pro, Max und Ultra; der Team-Sitz lieferte es in Abschnitt 1 trotzdem.
- `%USERPROFILE%\.claude.json` (Claude Codes Zustandsdatei, hier 239 KB) enthält `oauthAccount` mit `accountUuid`, `organizationUuid`, `organizationName`, `planDisplayName` („Ultra“), `organizationType`, `organizationRateLimitTier`, `emailAddress`, `displayName`. Holgers zwei Konten laufen unter derselben E-Mail; die **Organisation** unterscheidet sie, also ist `organizationUuid` der Schlüssel. Bei gesetztem `CLAUDE_CONFIG_DIR` liegt die Datei laut Doku („Directory locations“) in diesem Ordner.
- Lesen und Parsen der Datei kosten im Debug-Build 3,9 ms (Mittel aus 50 Läufen). Das Overlay wertet nur `oauthAccount` aus.
- Nebenbefund: `.claude.json` hält unter `cachedUsageUtilization` auch die letzte Antwort des Usage-Endpoints samt `accountUuid` und `fetchedAtMs`. Das Overlay nutzt das nicht, weil Format und Aktualität undokumentiert sind.

## 8. Speicherbedarf des Overlays

Gemessen am 19.12.2026, Release-Build, 15 bis 25 s nach dem Start, Werte aus `Process` (Working Set und Private Bytes).

- Mit WPF-Hardware-Rendering lag der Prozess bei **175 MB Working Set, 118 MB Private Bytes und 58 Threads**. Der Framework-abhängige Debug-Build war gleich groß (169/115 MB), das Single-File-Bundle ist also nicht die Ursache. GC- und JIT-Schalter (`gcConcurrent`, `GCConserveMemory`, `gen0size`, `TieredCompilation`, `TieredPGO`) änderten nichts.
- Ursache ist der Grafiktreiber: Mit dem D3D-Gerät lädt WPF die Intel-Treibermodule (`igc64.dll` 82 MB, `igd9trinity64.dll`, `igd9dxva64.dll`, `media_bin_64.dll`) in den Prozess, samt rund 40 Threads.
- Mit `RenderOptions.ProcessRenderMode = SoftwareOnly` (gesetzt vor dem Erzeugen der `Application`): **107 MB Working Set, 55 MB Private Bytes, 17 Threads**; nach 85 s 111/57 MB. Das Bild ist pixelgleich, der Inhalt sind ein paar Balken, die sich höchstens einmal pro Sekunde ändern.
- Der Rest des Working Sets sind überwiegend geteilte Seiten der Framework-DLLs (CoreLib 15 MB, PresentationFramework 15 MB, System.Windows.Forms 13 MB für das Tray-Icon). Das Ziel „unter 80 MB“ ist damit für die Private Bytes erreicht, nicht für den Working Set.

## 9. Token-Zahlen in den lokalen Logs

Geprüft am 19.12.2026 an 1.228 Dateien (4,5 GB) unter `~/.claude/projects`, einschließlich der Subagent-Dateien in Unterordnern.

- Antworten stehen als Zeilen mit `type: "assistant"`, `timestamp` (UTC) und `message.{id, model, usage}`; gezählt werden `input_tokens`, `output_tokens`, `cache_creation_input_tokens`, `cache_read_input_tokens`. Konto oder Organisation kommen nicht vor.
- **Eine Nachricht steht im Schnitt auf zwei Zeilen** (159.704 Zeilen, rund 77.700 Ids), höchstens 97 Zeilen auseinander. Bei 214 Ids wuchsen die Zahlen von Zeile zu Zeile, nie fielen sie. 15 Ids kamen in mehreren Dateien vor (0,02 %), das vernachlässigt der Zähler.
- `cleanupPeriodDays` ist nicht gesetzt, es gilt der Standard von 30 Tagen; einzelne Einträge reichen trotzdem bis September zurück.
- Der erste Scan brauchte im Release-Build 3,8 s (Dateien bereits im Dateicache des Systems), weitere rund 0,1 s. `tokens-state.json` war 435 KB groß, der Testprozess blieb bei 28 MB Private Bytes. Die Monatssummen stimmen bis auf die Kopien aus mehreren Dateien mit einer unabhängigen Gegenrechnung in Python überein.

## 10. Laufende Sitzungen und Subagents

Geprüft am 19.12.2026 mit Claude Code 2.1.352 (VS-Code-Erweiterung, zehn offene Sitzungen).

- `~/.claude/sessions/<pid>.json` enthält unter anderem `pid`, `procStart` (Startzeit des Prozesses als FILETIME, stimmte bei allen zehn exakt), `sessionId`, `cwd`, `startedAt`, `status` und `statusUpdatedAt`. Beobachtet wurden nur `busy` und `idle`; alle `busy`-Sitzungen arbeiteten laut Log wirklich, auch wenn der letzte Wechsel 47 Minuten zurücklag. Die `.key`-Dateien daneben sind tabu.
- `agent-<id>.meta.json` neben dem Log eines Subagents bekommt beim Ende `finished: true`. Von 1.058 Dateien fehlte es bei 52, alle mindestens acht Tage alt, also abgebrochene Läufe. Gegenprobe: Ein gestarteter Test-Subagent wurde sofort in der richtigen Sitzung gezählt.
- Eine Abfrage kostet rund 20 ms CPU, alle 5 Sekunden also etwa 0,4 % eines Kerns.

## 11. Dateiänderungen in den lokalen Logs

Geprüft am 19.12.2026 an den letzten 60 Transkripten dieses Rechners (Claude Code 2.1.353).

- Eine ausgeführte Änderung über Edit oder Write steht als `user`-Zeile mit dem Objekt `toolUseResult`: bei Edit und bei Write auf eine vorhandene Datei (`type: "update"`) mit `structuredPatch` (Hunks mit `lines`, Präfix `+`, `-` oder Leerzeichen), bei Write auf eine neue Datei (`type: "create"`) mit leerem `structuredPatch` und dem vollständigen `content`. `userModified` war in 816 von 817 Fällen false, einmal nicht gesetzt.
- Abgelehnte oder fehlgeschlagene Werkzeugaufrufe tragen in `toolUseResult` einen String („Error: Permission for this action was denied …“, „Error: File has not been read yet …“) und keinen Patch.
- Anders als Assistant-Nachrichten kommen diese Zeilen je einmal vor (1.429 Zeilen, keine doppelte `uuid`).
- `.claude.json` hält je Projekt nur `lastLinesAdded` und `lastLinesRemoved` der letzten Session; als Verlauf unbrauchbar. Die Admin-API von Anthropic liefert dieselben Zahlen je Nutzer und Tag, aber nur für Team- und Enterprise-Organisationen mit Admin-Schlüssel.
- Stichprobe über 40 Transkripte: 806 Änderungen, 5.793 Zeilen hinzugefügt, 2.531 entfernt. Änderungen per Shell-Befehl sind nicht enthalten.

## 12. Ultra ohne 5-Stunden-Limit

Geprüft am 28.12.2026 mit Claude Code 2.1.353 an der Endpoint-Antwort, die Claude Code selbst in `.claude.json` zwischenspeichert (Ultra, Rate-Limit-Tier `default_claude_max_20x`).

- `five_hour` ist `null`, und in `limits[]` fehlt der Eintrag `kind: "session"`. Beim Team-Konto (Abschnitt 3) lieferte ein inaktives Fenster dagegen `utilization: 0`. `null` neben einem vorhandenen `seven_day` heißt also: kein 5-Stunden-Limit.
- Laut Presseberichten hat Anthropic das Limit Ende Oktober 2026 für verifizierte Ultra-Konten gestrichen. Eine offizielle Seite dazu wurde nicht gefunden.
- Das Wochenlimit für ein einzelnes Modell steht nur in `limits[]`: `kind: "weekly_scoped"`, `scope.model.display_name` („Fable“), `percent`, `percent_precise`, `resets_at`. Die Felder `seven_day_opus` und `seven_day_sonnet` sind `null`. Es kann enger sein als das allgemeine Limit (hier 94,9 % gegen 87,4 %).
- Die aufgezeichneten Statusline-Payloads enthalten kein Limit je Modell.

## 13. Anzeigesprache von Windows

Geprüft am 28.12.2026. Das Programm wird mit `InvariantGlobalization` gebaut, deshalb ist `CultureInfo.CurrentUICulture` immer die neutrale Kultur. Die Anzeigesprache liefert `GetUserDefaultUILanguage` (kernel32); die unteren 10 Bit sind die Sprache ohne Region, `0x07` ist Deutsch.

## Ergebnis

Beide Quellen liefern Werte für dieses Konto. Die Arbeit geht über Phase 0 hinaus. Die Spec ist in `docs/spec.md` an die Befunde angepasst.
