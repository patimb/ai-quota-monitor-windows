# AI Quota Monitor for Windows

A native Windows 11 dashboard for Claude Code, Codex, Antigravity, and Grok usage quotas. The app uses WPF on .NET 10 LTS and runs locally.

![Detailed mode, active agents](docs/captures/preview-active.png)
![Detailed mode, quota alerts](docs/captures/preview-detailed.png)
![Compact mode](docs/captures/preview-compact.png)

*Screenshots rendered from the release build with forced sample values (`AIQuotaMonitor.exe --preview-alerts <folder>`).*

## Features

- One card per provider with the five-hour (session) and weekly remaining percentage, bars, and reset countdowns.
- **LIVE** cards show quotas measured from the provider's own tools. **SIM** cards show simulated values: Grok is always simulated (no account connected), and clicking Codex or Antigravity starts a temporary simulation. **OFF** means no signed-in account; **ERR** means the read failed.
- Quota alerts per window: red at 0–10 % remaining, orange (`#F59E0B`) above 10 % up to 20 %. The card shows the most critical level. Unavailable values never raise an alert.
- Active agent indicator: a thin animated ring around the logo and a 1 px card border in the agent's color.
- Compact and Detailed modes, Always on Top, Launch at login, notification-area menu, and a 3× PNG copy of the dashboard.

## Requirements and compatibility

- Windows 11 x64 (verified). Windows 10 x64 is untested.
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) to run the release build; the .NET 10 SDK to build.
- The provider CLIs you want to monitor, signed in: Claude Code, Codex, and optionally the Antigravity CLI.

## Install from a release

Download `AIQuotaMonitor-win-x64.zip` from [Releases](../../releases), extract it to a folder, and run `AIQuotaMonitor.exe`. The binaries are not code-signed, so Windows SmartScreen or Smart App Control may block them; building from source is the alternative.

## Limitations

- Grok has no live quota source and is simulation only.
- Antigravity live quotas need the official CLI feed or a supported loopback service; otherwise the card shows `ERR`.
- The Claude Code card needs a dedicated, empty probe folder (see below).
- The Touch Bar indicator of the macOS version does not exist on Windows.

## Build and run

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and run these commands from the project directory.

```powershell
dotnet build -c Release
.\bin\Release\net10.0-windows\AIQuotaMonitor.exe
```

Drag the window by its top grip. Click its Windows taskbar button to restore it, or right-click the taskbar button to pin it. Right-click the dashboard or notification-area icon to toggle **Always on Top**, minimize the window with **Hide**, or quit. The tray menu also has **Show**. Launching the app again restores the running dashboard. The camera copies a 3× PNG with transparent corners and excludes the header controls. The pin button toggles **Always on Top**. The app saves the window position and pin preference in `%LOCALAPPDATA%\AI Quota Monitor\preferences.json`.

Click Codex or Antigravity to animate the card and subtract seven points from its available five-hour percentage and two from its weekly percentage. The 20-second simulation extends with each click. Hold for one second or focus the card and press **R** to restore the latest live values. The Claude Code card animates while keeping its measured quotas.

## Providers

- **Claude Code** uses the native `/usage` command in a Windows pseudoconsole with Claude Code's safe mode. It displays measured subscription windows and the model and effort shown by the probe session when available. It keeps OAuth credentials inside Claude Code and sends no model prompt.
- **Codex** uses the existing ChatGPT login through the [Codex App Server](https://learn.chatgpt.com/docs/app-server#6-rate-limits-chatgpt). It discovers `codex.exe` on `PATH` or in the installed OpenAI Codex package. Set `CODEX_CLI_PATH` to an absolute executable path to override discovery.
- **Antigravity** prefers the Gemini Models buckets in the official [CLI status-line feed](https://antigravity.google/docs/cli/statusline). It can also read supported Windows app or `agy` loopback services using the [CodexBar provider notes](https://github.com/steipete/CodexBar/blob/main/docs/antigravity.md). The inspected Antigravity 2.36 desktop service requires a private host-bridge session. When the CLI feed and loopback service are unavailable, the dashboard displays `ERR` and `--`.

Live reads run on startup and every five minutes. Reset countdowns update every second. `LIVE` indicates measured quota, `SIM` indicates a simulation, `OFF` indicates a provider reporting no authenticated account, and `ERR` indicates a retrieval failure. Hover over a card to see its status detail. An unavailable quota displays `--`.

The display mode button switches between **Compact**, with the five-hour bar and weekly percentage, and **Detailed**, which adds the weekly bar and reset countdown. The dashboard saves your selection and copies screenshots in the selected mode.

**Launch at login** is off by default. Enable it from the dashboard or notification-area menu to start the monitor automatically for your Windows account.

The refresh button reads live quotas immediately. With the official Antigravity CLI installed, it runs `agy --print /usage` to refresh Gemini quotas without a model prompt.

### Claude Code quota probe

Sign in to Claude Code, then use an empty folder outside the project and any Git repository for the quota probe. Open Claude Code there once and approve that folder only. Write its absolute path on one line in `%LOCALAPPDATA%\AI Quota Monitor\claude-probe-path.txt`. The dashboard uses that folder for the CLI's read-only quota command. Keep it empty. If Claude Code asks for trust again, the dashboard reports the issue and leaves the decision to you.

### Antigravity CLI feed

Install the [official Antigravity CLI](https://antigravity.google/docs/getting-started?tab=cli) and run the following from this project in PowerShell.

```powershell
.\AntigravityQuota.ps1
```

Finish any CLI sign-in and trust prompts for the dedicated CLI folder. Keep the CLI session open while using the feed. The script attaches the quota exporter to this session only. It writes the Gemini five-hour and weekly percentages, reset times, and reported model and reasoning level under `%LOCALAPPDATA%\AI Quota Monitor`. The dashboard discards reports older than ten minutes and individual windows whose reset has passed. The CLI publishes snapshots on status changes. Run `/usage` in that session to ask the CLI to refresh quotas from Google. No AI prompt is needed.

## Credits

The Windows layout follows Patrick Imbault’s AI Quota Monitor reference. The Codex card displays OpenAI’s official white Blossom from the [OpenAI brand assets](https://openai.com/brand/). Provider names and marks belong to their respective owners.

© 2026 Patrick Imbault  *Be kind to your thoughts*

## License

The source code is released under the [MIT License](LICENSE). Provider names, logos, and marks (Anthropic/Claude, OpenAI/Codex, Google/Antigravity/Gemini, xAI/Grok) are not covered by this license and belong to their respective owners.
