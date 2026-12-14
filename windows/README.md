# Safetyper for Windows

## Install on Windows

Run `Safetyper-Setup-<version>-win-x64.exe` on Windows 10 (build 19041 or later) or Windows 11. The installer bundles the .NET 8 runtime, installs for your Windows account, creates a **Safetyper** Start Menu shortcut, and optionally registers **Start Safetyper when I sign in**.

Opening **Safetyper** launches the desktop workspace and starts **Listening** immediately. Minimize the window to keep live correction active in the background, or close the window (`X`) to exit Safetyper completely. Launching Safetyper while it is already open brings the existing window to the front.

Run a newer installer to upgrade—your writing modes (`%LOCALAPPDATA%\Safetyper\writing-modes.json`) and DPAPI-encrypted provider settings (`%LOCALAPPDATA%\Safetyper\provider-settings.json`) are preserved automatically.

## Features & Shortcuts

- **Tab** — Accept the visible suggestion (`Ctrl+Alt+Shift+G` or clicking the card also accepts).
- **Esc** — Dismiss the suggestion or close the command menu.
- **Ctrl+Z** — Undo an accepted rewrite in one step.
- **Ctrl+Shift+F8** — Rewrite selected text (up to 1,200 characters).
- **Ctrl+Shift+F9** — Open the **Writing commands** menu (*Polish message*, *Draft email*, *Improve AI prompt*, *Organize notes*) on your selection or current field.

## Workspace Pages

- **Workbench** — Built-in **Rewrite Scratchpad** to test providers or run any writing command directly inside Safetyper, plus a live focused-app indicator and quick Pause/Resume control.
- **Writing Modes** — Set **Live**, **Shortcut only**, or **Off** rules per app or website, plus **Local only** for sensitive sites in Chrome and Edge.
- **Dictionary** — Manage protected names, acronyms, and phrases preserved verbatim during rewrites.
- **Settings** — Choose **Automatic**, **Local**, **Gemini**, or **Groq**, edit your Local OpenAI-compatible URL/model (`http://localhost:3002/v1/chat/completions`, `qwen3-30b-a3b-thinking`), save DPAPI-encrypted Gemini/Groq API keys, run **Test Connection**, and configure suggestion timing, nearby context, Gmail email actions, and Windows startup.

## Build from Source

```powershell
# Run directly with the .NET 8 SDK
dotnet run --project windows/Safetyper.Windows.csproj

# Build the self-contained x64 Release installer (requires Inno Setup)
.\windows\installer\Build-Installer.ps1
```

Pass `-- --paused` to start the app in a paused state.
