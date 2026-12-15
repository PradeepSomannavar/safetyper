# Safetyper for Windows

Native black-and-white WPF desktop application powered by Windows UI Automation, local/cloud LLMs, and open-source voice dictation.

## Install & Upgrade

Run `Safetyper-Setup-0.2.0-win-x64.exe` on Windows 10 (build 19041+) or Windows 11. The installer bundles the `.NET 8` runtime, installs per-user without admin elevation, closes any running Safetyper instance cleanly on upgrade, and creates Start Menu and Desktop shortcuts.

- Launching **Safetyper** opens the desktop workspace and starts **Listening** immediately.
- Minimize the window to keep live rewriting active in the background, or close (`X`) to exit completely—no hidden system-tray icon.
- Launching Safetyper while it is already running brings the existing window to the front.

All user data lives in `%LOCALAPPDATA%\Safetyper\` and is preserved across upgrades:
- `provider-settings.json` — Provider URLs, STT config, and DPAPI-encrypted Gemini/Groq API keys
- `writing-modes.json` — Per-app and per-site behavior & tone overrides
- `voice-profile.json` — Personal name, role, email sign-off, and style rules
- `history.json` — Last 50 rewrites and generated drafts

## Shortcuts

| Shortcut | Action |
| --- | --- |
| `Tab` | Apply suggestion (`Ctrl+Alt+Shift+G` or clicking the card also applies) |
| `Esc` | Dismiss suggestion or close command menu |
| `Ctrl+Z` | Undo the last applied rewrite |
| `Ctrl+Shift+Space` | Open **Quick-Draft Bar** to generate a message or structured email from an instruction |
| `Ctrl+Shift+F9` | Open **Writing Commands** (*Polish*, *Make concise*, *Make professional*, *Draft email*, *Improve prompt*, *Organize notes*) |
| `Ctrl+Shift+F8` | Rewrite selected text (up to 1,200 characters) |
| `Hold Right Alt` | Push-to-Talk voice dictation (configurable to `Right Ctrl` or `F10`) |

## Workspace Pages

- **Workbench** — Built-in **Rewrite Scratchpad** to test providers or run any command (`Rewrite`, `Polish`, `Concise`, `Professional`, `Draft email`, `Improve prompt`, `Organize notes`, `Clean dictation`) directly inside Safetyper, plus a live focused-app indicator and Pause/Resume toggle.
- **History** — View, copy, or reload your recent rewrites and email drafts.
- **Writing Modes** — Configure **Live**, **Shortcut only**, or **Off** plus per-app/site tone (**Auto**, **Casual**, **Balanced**, **Professional**, **Prompt**) and **Local only** privacy rules for sensitive websites.
- **Dictionary** — Protected names, acronyms, and phrases preserved verbatim during rewrites.
- **Settings** — Switch between **Automatic**, **Local**, **Gemini**, and **Groq**; auto-detect local servers (`llama.cpp :8081`, `Ollama :11434`, `LM Studio :1234`, `vLLM :3002`); configure DPAPI-encrypted cloud keys, Personal Voice Profile, Open-Source STT endpoint, Gmail structured drafting, and Windows startup.

## Build from Source

```powershell
# Run directly with the .NET 8 SDK
dotnet run --project windows/Safetyper.Windows.csproj

# Publish a self-contained Release build
dotnet publish windows/Safetyper.Windows.csproj -c Release -r win-x64 --self-contained true -o D:\Safetyper-App

# Build the self-contained x64 installer (requires Inno Setup)
.\windows\installer\Build-Installer.ps1
```

Pass `-- --paused` to start the app in a paused state.
