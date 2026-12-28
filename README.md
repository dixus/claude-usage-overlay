# Claude Usage Overlay

*[Deutsche Fassung](README.de.md)*

A small, free Windows overlay that always shows how much of your Claude subscription is used: percent and time to reset, at the edge of your screen instead of behind a command.

<img src="docs/overlay-en.png" width="242" alt="The overlay on an Ultra plan: 7d 89%, Fable 95%, both reset Tue 11:00; tokens and changed code lines of 7 days and the month; running sessions and subagents with a small chart">

- **Limits:** the 5-hour window, the 7-day window and separate weekly limits per model (Fable, for example), each only if your plan has it.
- **Forecast:** the countdown turns red if the 5-hour window will run out before it resets at your current pace.
- **Accounts:** remembers the last state per organisation, for example a company Team plan and a private Ultra plan.
- **Optional:** output tokens, code lines added and removed by Claude Code, running sessions and subagents with a chart.
- **Languages:** English and German; follows Windows, switchable in the tray menu.

Download the latest version from [Releases](https://github.com/dixus/claude-usage-overlay/releases/latest). It was built with Claude Code; the story is on [ledgerofchance.com/behind-the-scenes.html](https://ledgerofchance.com/behind-the-scenes.html).

## Before you install

- **It uses Claude Code's sign-in token.** By default the overlay queries Anthropic's usage endpoint every 5 minutes. It reads the token right before the request, never stores or refreshes it, and sends it only to `api.anthropic.com`. You can switch this off; the statusline path needs no token.
- **The endpoint is undocumented.** Anthropic may change it at any time, and has not explicitly approved using the token outside Claude Code.
- **The exe is not signed.** Windows SmartScreen warns on the first start ("More info", then "Run anyway"). If you would rather not trust it, build it yourself with `.\scripts\publish.ps1`.
- There is no server behind it and no telemetry.

This is a private project, not affiliated with Anthropic.

## Requirements

- Windows 10/11 (x64).
- Claude Code, signed in with a Claude subscription. The statusline needs version 2.1.80 or later and Git for Windows.
- The ZIP needs no .NET, the runtime is inside the exe. Only the small exe needs the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0).

## Installation

1. Download one variant from [Releases](https://github.com/dixus/claude-usage-overlay/releases/latest), or build it into `artifacts\` with `.\scripts\publish.ps1`:

   | File | Size | For whom |
   |---|---|---|
   | `claude-usage-overlay.zip` | 67 MB, 166 MB unpacked | Recommended: unpack and start, nothing else needed |
   | `claude-usage-overlay-small.exe` | 0.9 MB | If you have the .NET 10 Desktop Runtime (x64); starts more slowly, which mostly affects the statusline |
   | `claude-usage-overlay.exe` | 166 MB | The same exe as in the ZIP, not packed |

2. Put the exe somewhere permanent, for example `%LOCALAPPDATA%\Programs\ClaudeUsageOverlay\`, and start it. If you are signed in to Claude Code, the values appear within seconds. Switch on "Start with Windows" in the tray menu if you like.
3. Optional, for terminal users who want the values right after every answer and without network access:

   ```powershell
   claude-usage-overlay.exe --install-statusline
   ```

   This registers the command in `%USERPROFILE%\.claude\settings.json` and first backs the file up to `%LOCALAPPDATA%\ClaudeUsageOverlay\settings.backup.json`. An existing statusline keeps running unchanged through `--wrap`. Register again after moving the exe. It takes effect with the next session; the first payload of every session carries no values yet. The VS Code extension of Claude Code does not run the statusline, so there the query remains the source.

To update, exit the overlay in the tray menu, replace the exe and start it again. Settings and history stay.

## Use

- Window: drag to move, right-click for the menu, double-click for the next account. If it does not react to the mouse, "Click-through" is on; switch it off in the tray menu.
- Hotkey `Ctrl+Alt+U` shows and hides the overlay (changeable in `config.json`).
- Only one instance runs. Starting the exe again brings the running overlay back.
- Bar colour: neutral below 70%, yellow from 70%, red from 90%. Data older than 10 minutes is dimmed and marked "14 min ago". Without data it says "Waiting for Claude Code"; once the reset time has passed, "reset?".
- Forecast: it uses your pace of the last half hour and needs two samples at least 10 minutes apart. Point at the countdown for the details.

## Accounts

If you switch the Claude Code sign-in between organisations, the overlay remembers the last state of each. The "Account" menu offers the active session, every known account and "Show all" (one below the other). Names come from the plan ("Ultra", "Team") and can be changed under `account_labels` in `config.json`.

The account is read from Claude Code's state file `.claude.json` (only the object `oauthAccount`). The overlay never switches the sign-in itself.

## Configuration

`%LOCALAPPDATA%\ClaudeUsageOverlay\config.json`, also via tray → "Open settings". Changes apply at once, missing values keep their defaults:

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
  "account_labels": { "<organizationUuid>": "Company" },
  "position": null
}
```

- `language`: `auto` (German on a German Windows, otherwise English), `en` or `de`.
- `hotkey`: Ctrl, Alt, Shift or Win plus a letter, a digit or F1 to F24.
- `account_view`: `active`, `all` or an account id (the part between `usage.` and `.json` of the account file).

## Querying Anthropic (default source, unofficial)

On by default, can be switched off in the tray menu; a notification says so on the first start. The overlay queries `https://api.anthropic.com/api/oauth/usage` with Claude Code's token whenever the statusline has delivered nothing for 5 minutes, so also between sessions and in the VS Code panel. If a weekly limit per model is known for the account, it queries every 5 minutes even while the statusline runs, because the statusline does not carry that value.

There is at most one call every 5 minutes. On 429 or 5xx the overlay waits up to 30 minutes; if the answer makes no sense, it stops querying until the next start.

## Token counter

Off by default. Shows the output tokens of the last 7 days (today and the 6 days before) and of the current month. Point at the line for today, 7 days, this and the previous month with output, input and cache; this does not work while click-through is on.

- The source is Claude Code's logs under `%USERPROFILE%\.claude\projects`, on this computer only and across all accounts. claude.ai and other devices are missing. Only time, model, message id and token counts are evaluated.
- Claude Code deletes logs after 30 days by default, so the overlay keeps daily totals. Whatever was deleted before you first switched the counter on is missing; an affected previous month carries a `*`.
- The percentages cannot be recalculated from the token counts.

## Line counter

Off by default. Shows the code lines Claude Code added and removed in the last 7 days and the current month, for example `Lines 7d: +5,793 / −2,531 · Dec: +9,102 / −3,400`.

- Only executed changes through Claude Code's file tools (Edit, Write) count. Rejected changes do not count, and changes made by shell commands are invisible.
- The source is the same logs. Of each patch line only the sign is evaluated; file contents are never stored.

## Activity

Off by default. Shows how many Claude Code sessions (blue) and subagents (orange) are working on this computer, updated every 5 seconds. The chart covers the last 3 hours; each bar is the highest number at one time within 5 minutes. Gaps mean the overlay was not recording.

Point at the counts for the working projects, or at the chart for the values of a bar. Open but waiting sessions do not count. Only Claude Code's small status files are read, no conversations. Their format is undocumented and may change.

## Files

In `%LOCALAPPDATA%\ClaudeUsageOverlay\`:

| File | Content |
|---|---|
| `usage.json` | State of the active session |
| `usage.<organizationUuid>.json` | Last state per account |
| `config.json` | Settings |
| `tokens-state.json` | Token and line counter: daily totals and read positions. Deleting it discards history older than the logs |
| `activity.json` | Activity of the last 3 hours, counts only |
| `overlay.log` | Only timestamp, source and status, never payloads or tokens |
| `settings.backup.json`, `statusline-install.json` | For `--uninstall-statusline` |

The environment variable `CLAUDE_USAGE_OVERLAY_DIR` moves this folder; `CLAUDE_CONFIG_DIR` is respected as in Claude Code.

## Uninstall

1. `claude-usage-overlay.exe --uninstall-statusline` restores `settings.json`: byte for byte if it has not changed since the setup, otherwise only the `statusLine` entry.
2. Switch off "Start with Windows" and exit the overlay in the tray menu.
3. Delete the exe and `%LOCALAPPDATA%\ClaudeUsageOverlay`.

## Development

```powershell
dotnet build ClaudeUsageOverlay.sln
dotnet test ClaudeUsageOverlay.sln
.\scripts\publish.ps1
```

The specification ([docs/spec.md](docs/spec.md)) and the verified findings about Claude Code and the usage endpoint ([docs/findings.md](docs/findings.md)) are in German.
