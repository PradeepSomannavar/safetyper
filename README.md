<p align="center">
  <img src="windows/assets/Safetyper.png" alt="Safetyper Logo" width="88" height="88" />
</p>

<h1 align="center">Safetyper</h1>

<p align="center">
  <strong>Real-time AI writing, spelling, and prompt assistant for Windows.</strong><br/>
  Works across native Windows apps, browsers, and Electron editors—powered by your local LLM, Gemini, or Groq.
</p>

<p align="center">
  <a href="https://github.com/PradeepSomannavar/safetyper/releases/latest">
    <img src="https://img.shields.io/github/v/release/PradeepSomannavar/safetyper?style=flat-square&color=111215&labelColor=08090A" alt="Latest Release" />
  </a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20x64-111215?style=flat-square&labelColor=08090A" alt="Windows 10/11 x64" />
  <img src="https://img.shields.io/badge/.NET-8.0-111215?style=flat-square&labelColor=08090A" alt=".NET 8" />
</p>

---

## Highlights

- **Monochrome Desktop Application** — Clean black-and-white WPF workspace with a built-in **Rewrite Scratchpad**, per-app rules, dictionary management, and in-app provider configuration. No hidden tray-only workflow; starts listening immediately when opened and exits cleanly when closed.
- **Live Typing Assistance Across Apps** — Watches active editors via Windows UI Automation (Notepad, Chrome, Edge, Slack, WhatsApp, Gmail, and Electron/IDE inputs). Offers a single clear rewrite after a short pause while preserving your meaning, tone, URLs, emails, inline code, and protected terms.
- **Instant Keyboard Controls**
  - `Tab` — Accept the suggested rewrite
  - `Esc` — Dismiss the suggestion
  - `Ctrl+Z` — Undo the rewrite in one step
  - `Ctrl+Shift+F8` — Rewrite selected text (up to 1,200 characters)
  - `Ctrl+Shift+F9` — Open the **Writing Commands** menu (*Polish message*, *Draft email*, *Improve AI prompt*, *Organize notes*)
- **Local or Cloud AI Providers** — Switch seamlessly between **Automatic**, **Local** (vLLM, Ollama, LM Studio, or any OpenAI-compatible endpoint such as `http://localhost:3002/v1/chat/completions`), **Google Gemini**, and **Groq**. API keys saved in-app are encrypted for your Windows account via **Windows DPAPI** (environment variables remain supported as fallback).
- **Per-App & Per-Site Writing Modes** — Set **Live**, **Shortcut only**, or **Off** per application or website, plus **Local only** for sensitive browser sites so their text never leaves your machine.
- **Personal Dictionary** — Protect names, product terms, and acronyms verbatim while Safetyper polishes surrounding prose.

## Download & Install (Windows)

1. Download **`Safetyper-Setup-0.1.0-win-x64.exe`** from the [Latest Release](https://github.com/PradeepSomannavar/safetyper/releases/latest) (SHA-256 digest included).
2. Run the installer (per-user install, bundles the .NET 8 runtime—no separate runtime install required).
3. Launch **Safetyper** from the Start Menu.
4. Open **Settings** inside the app to configure your Local model endpoint or save your Gemini / Groq API key, then click **Test Connection**.

> Settings are stored locally under `%LOCALAPPDATA%\Safetyper\` and preserved across upgrades.

## Build from Source

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows 10 (build 19041+) or Windows 11.

```powershell
# Run the Windows desktop app directly
dotnet run --project windows/Safetyper.Windows.csproj

# Build the self-contained Windows x64 installer (requires Inno Setup)
.\windows\installer\Build-Installer.ps1
```

See [windows/README.md](windows/README.md) for detailed Windows desktop documentation.

## Browser Extension

This repository also includes the original Safetyper browser extension (Chrome and Firefox) built with Bun/Vite:

```bash
bun install
bun run dev          # Chrome dev server
bun run dev:firefox  # Firefox dev server
bun run build        # Production build
```

## Privacy

When Safetyper checks or transforms text, the active draft is sent only to your configured provider (**Local**, **Gemini**, or **Groq**). Use **Local** or per-site **Local only** rules to keep drafts strictly on your own machine. See [PRIVACY_POLICY.md](PRIVACY_POLICY.md).
