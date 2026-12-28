# Claude Usage Overlay – Project Context

Small Windows overlay that shows the Claude subscription usage (5-hour and 7-day window, percent and time to reset).
The authoritative description is [docs/spec.md](docs/spec.md); verified facts about Claude Code and the usage endpoint are in [docs/findings.md](docs/findings.md). Read both before changing behaviour.

Project of Holger (GitHub `dixus/claude-usage-overlay`). General working rules: [.claude/rules/instincts.md](.claude/rules/instincts.md).

## Layout

| Path | Content |
|---|---|
| `src/ClaudeUsageOverlay.Core` | Everything testable without a UI: statusline parsing, cache files, account identity and views, config, settings installer, display model, OAuth fallback, token counter |
| `src/ClaudeUsageOverlay` | The single exe: argument dispatch, WPF overlay window, tray icon, hotkey, autostart |
| `tests/ClaudeUsageOverlay.Tests` | xUnit tests; `Fixtures/` holds recorded (sanitised) statusline and endpoint payloads |

## Build & test

```powershell
dotnet build ClaudeUsageOverlay.sln
dotnet test ClaudeUsageOverlay.sln
.\scripts\publish.ps1        # portable exe, zip and small exe (needs .NET runtime) under artifacts\
```

## Rules that hold for every change

- The cache files `%LOCALAPPDATA%\ClaudeUsageOverlay\usage.json` (active session) and `usage.<organizationUuid>.json` (last state per account) are the only interface between statusline mode and overlay mode.
- Account identity comes from `oauthAccount` in Claude Code's `.claude.json` only; nothing else in that file is read, and the overlay never switches or copies a login.
- A statusline payload without `rate_limits` never touches the cache (the first payload of every session has none).
- `--statusline` must always print a status line and exit 0, also on any error; keep it free of WPF/WinForms types so it starts fast.
- The OAuth token is read right before the request and never stored, logged or written anywhere. Logs carry only timestamp, source and HTTP status.
- The only network target in the whole program is `https://api.anthropic.com`, and only while the fallback is enabled (on by default, switchable in the tray). Never refresh the OAuth token; never write `.credentials.json`.
- Code, comments and test names in English; user-facing texts (overlay, tray, console) in German and English, all of them in `Texts.cs`. `README.md` is English, `README.de.md` German; keep both in step.

## Commits

`<emoji> <type>(<scope>): <short description>` in English, imperative, under 72 characters (✨ feat, 🐛 fix, ✅ test, 📝 docs, ♻️ refactor, 🔧 chore). One concern per commit; each spec phase ends with green tests and its own commit.
