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

## Ergebnis

Beide Quellen liefern Werte für dieses Konto. Die Arbeit geht über Phase 0 hinaus. Die Spec ist in `docs/spec.md` an die Befunde angepasst.
