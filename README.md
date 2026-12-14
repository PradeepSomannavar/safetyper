<p align="center">
  <img src="windows/assets/Safetyper.png" alt="Safetyper Logo" width="88" height="88" />
</p>

<h1 align="center">Safetyper</h1>

<p align="center">
  <strong>Type rough. Send sharp.</strong><br/>
  A quiet, real-time AI writing assistant for Windows—works across WhatsApp, Gmail, social media, Slack, Chrome, Edge, Notepad, and Electron IDEs.
</p>

<p align="center">
  <a href="https://safetyper.vercel.app">
    <img src="https://img.shields.io/badge/website-safetyper.vercel.app-ffffff?style=flat-square&labelColor=08090A" alt="Website" />
  </a>
  <a href="https://github.com/PradeepSomannavar/safetyper/releases/latest">
    <img src="https://img.shields.io/github/v/release/PradeepSomannavar/safetyper?style=flat-square&color=111215&labelColor=08090A" alt="Latest Release" />
  </a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20x64-111215?style=flat-square&labelColor=08090A" alt="Windows 10/11 x64" />
  <img src="https://img.shields.io/badge/.NET-8.0-111215?style=flat-square&labelColor=08090A" alt=".NET 8" />
</p>

<p align="center">
  <a href="https://safetyper.vercel.app"><strong>Visit Website</strong></a> ·
  <a href="https://github.com/PradeepSomannavar/safetyper/releases/latest"><strong>Download Installer (.exe)</strong></a> ·
  <a href="windows/README.md"><strong>Windows App Docs</strong></a>
</p>

---

## Highlights

- **Works Everywhere on Windows** — Watches active editors via Windows UI Automation across **WhatsApp**, **Social Media**, **Gmail**, **Slack**, **Chrome & Edge**, **Notepad**, and **Electron IDEs** (such as Antigravity IDE).
- **Clean Monochrome Desktop App** — Native black-and-white WPF workspace with a built-in **Rewrite Scratchpad**, per-app Writing Modes, Personal Dictionary, and Settings. Starts listening on launch and exits cleanly when closed—no hidden system-tray maze.
- **Keyboard-First Workflow**
  - `Tab` — Accept the suggested rewrite in place
  - `Esc` — Dismiss the suggestion
  - `Ctrl+Z` — Undo an accepted rewrite in one step
  - `Ctrl+Shift+F8` — Rewrite selected text (up to 1,200 characters)
  - `Ctrl+Shift+F9` — Open **Writing Commands** (*Polish message*, *Improve AI prompt*, *Draft email*, *Organize notes*)
- **Local or Cloud AI Providers** — Switch between **Automatic**, **Local LLM** (vLLM, Qwen, Ollama, LM Studio, or any OpenAI-compatible server), **Google Gemini**, and **Groq** right inside **Settings**, with one-click **Test Connection**.
- **Privacy & Literal Preservation** — Cloud API keys are encrypted per Windows user via **DPAPI**. Pin sensitive browser domains to **Local only** so text never leaves your laptop. URLs, emails, `@handles`, inline `` `code` ``, times, and Personal Dictionary terms are preserved verbatim.

## Download & Install (Windows)

1. Download **`Safetyper-Setup-0.1.0-win-x64.exe`** from [safetyper.vercel.app](https://safetyper.vercel.app) or the [Latest GitHub Release](https://github.com/PradeepSomannavar/safetyper/releases/latest) (SHA-256 checksum included).
2. Run the per-user installer (`.NET 8` runtime is bundled—no separate runtime required).
3. Launch **Safetyper** from the Start Menu.
4. Open **Settings** to configure your Local LLM endpoint or save your Gemini / Groq API key, then click **Test Connection**.

> Settings are stored locally under `%LOCALAPPDATA%\Safetyper\` and preserved across upgrades.

## Build from Source

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows 10 (build 19041+) or Windows 11.

```powershell
# Run the Windows desktop app directly
dotnet run --project windows/Safetyper.Windows.csproj

# Build the self-contained Windows x64 installer (requires Inno Setup)
.\windows\installer\Build-Installer.ps1
```

## Project Layout

- `windows/` — Safetyper for Windows desktop application (WPF + Windows UI Automation + Inno Setup installer)
- `docs/` — Single-page monochrome download site hosted on Vercel ([safetyper.vercel.app](https://safetyper.vercel.app), configured via `vercel.json`)
- `src/` — Original browser extension (Chrome & Firefox, built with Bun/Vite)

## Browser Extension

```bash
bun install
bun run dev          # Chrome dev server
bun run dev:firefox  # Firefox dev server
bun run build        # Production build
```

## Privacy

When Safetyper checks or rewrites text, the active draft is sent only to your configured provider (**Local**, **Gemini**, or **Groq**). Use **Local** or per-site **Local only** rules to keep drafts strictly on your own machine. See [PRIVACY_POLICY.md](PRIVACY_POLICY.md).
