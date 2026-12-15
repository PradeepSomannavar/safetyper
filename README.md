<p align="center">
  <img src="windows/assets/Safetyper.png" alt="Safetyper Logo" width="84" height="84" />
</p>

<h1 align="center">Safetyper</h1>

<p align="center">
  <strong>Type rough. Send sharp.</strong><br/>
  A quiet, monochrome AI writing &amp; voice assistant for <strong>Windows</strong> and <strong>Android</strong>—built for real-time rewrites, structured Gmail drafts, inline quick-drafting, and local Rust ONNX voice dictation across every app you use.
</p>

<p align="center">
  <a href="https://safetyper.vercel.app">
    <img src="https://img.shields.io/badge/website-safetyper.vercel.app-ffffff?style=flat-square&labelColor=08090A" alt="Website" />
  </a>
  <a href="https://github.com/PradeepSomannavar/safetyper/releases/latest">
    <img src="https://img.shields.io/badge/release-v0.2.0-111215?style=flat-square&labelColor=08090A" alt="Release v0.2.0" />
  </a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-111215?style=flat-square&labelColor=08090A" alt="Windows 10/11 x64" />
  <img src="https://img.shields.io/badge/Android-8.0%2B%20APK-111215?style=flat-square&labelColor=08090A" alt="Android 8.0+ APK" />
  <img src="https://img.shields.io/badge/voice-Rust%20%2B%20ONNX-111215?style=flat-square&labelColor=08090A" alt="Rust + ONNX Voice" />
</p>

<p align="center">
  <a href="https://safetyper.vercel.app"><strong>Visit Website</strong></a> &nbsp;·&nbsp;
  <a href="https://github.com/PradeepSomannavar/safetyper/releases/latest"><strong>Windows Installer (.exe)</strong></a> &nbsp;·&nbsp;
  <a href="https://safetyper.vercel.app/downloads/Safetyper-Android-0.2.0.apk"><strong>Android Keyboard (.apk)</strong></a> &nbsp;·&nbsp;
  <a href="windows/README.md"><strong>Windows Docs</strong></a> &nbsp;·&nbsp;
  <a href="android/README.md"><strong>Android Docs</strong></a>
</p>

---

## Why Safetyper

Most writing tools live in a browser tab or force you to copy-paste into a chat window. **Safetyper** runs as a clean, native black-and-white Windows desktop workspace and watches your active editor via Windows UI Automation—working seamlessly across **Gmail, WhatsApp, Slack, X/LinkedIn, Chrome, Edge, Notepad, and Electron IDEs** (like Antigravity IDE, VS Code, and Cursor).

### Core Capabilities

| Capability | What it does |
| --- | --- |
| **Live Inline Rewrite** | Polishes grammar, clarity, and phrasing right where you type. Press `Tab` to apply in place, `Esc` to dismiss, or `Ctrl+Z` to undo. |
| **Structured Gmail Drafting** | Turns rough notes in Gmail into clean, multi-paragraph emails—greeting on its own line, scannable paragraphs or `- ` bullets, and your personal sign-off—or finishes a half-written email in place. |
| **Inline Quick-Draft Bar** | Press `Ctrl+Shift+Space` in any empty box (or over an existing draft) to describe what you want to say and insert a ready-to-send message immediately. |
| **Writing Command Palette** | Press `Ctrl+Shift+F9` to run **Polish message**, **Make concise**, **Make professional**, **Draft email**, **Improve AI prompt**, or **Organize notes**. |
| **Open-Source Voice Dictation** | Hold **Right Alt** (configurable to Right Ctrl / F10) to dictate through local `whisper.cpp` or any OpenAI-compatible STT server, with automatic filler removal and mid-sentence self-correction. |
| **Mid-Sentence Self-Correction** | Automatically resolves spoken or typed corrections—e.g. `"meet at 4:00 pm no actually 3:30 pm"` becomes `"Let's meet at 3:30 pm."` |
| **App-Adaptive Auto-Tone** | Adapts automatically to context: casual in WhatsApp/Discord, professional in Gmail/Outlook/LinkedIn, and structured in IDEs & AI chat tools—with per-app overrides. |
| **Personal Voice Profile** | Configure your name, role, preferred email sign-off, and style rules once so every draft sounds like you. |
| **Rewrite History & Workbench** | Browse, copy, or reload your last 50 rewrites, or test drafts and commands directly in the built-in **Rewrite Scratchpad**. |

---

## Keyboard Shortcuts

| Shortcut | Action |
| --- | --- |
| `Tab` | Apply the suggested rewrite or drafted email in place |
| `Esc` | Dismiss the floating suggestion card or close a menu |
| `Ctrl+Z` | Undo an applied rewrite in one step |
| `Ctrl+Shift+Space` | Open the **Quick-Draft Bar** to generate a message from an instruction |
| `Ctrl+Shift+F9` | Open **Writing Commands** (*Polish*, *Concise*, *Professional*, *Draft email*, *Improve prompt*, *Organize notes*) |
| `Ctrl+Shift+F8` | Rewrite the currently selected text (up to 1,200 characters) |
| `Hold Right Alt` | Push-to-Talk voice dictation (configurable to `Right Ctrl` or `F10` in Settings) |

---

## Structured Email Drafting in Action

Type rough notes into Gmail and trigger **Draft email**:

**Input**
```text
update engineering team: v0.2.0 build is live on staging, fixed Gmail draft and Antigravity detection, please test before 6 pm IST
```

**Output**
```text
Hi Team,

The v0.2.0 build is now live on staging. This update includes the following fixes:

- Gmail draft issue
- Antigravity detection

Please complete your testing by 6 pm IST.

Best,
Pradeep
```

---

## AI Providers & Privacy

Safetyper is **local-first and bring-your-own-key**. Switch providers anytime in **Settings** with one-click **Test Connection** and **Detect Local Models**:

| Provider | Support & Details |
| --- | --- |
| **Local LLM** | Auto-detects running OpenAI-compatible servers on `127.0.0.1`: **llama.cpp** (`:8081`), **Ollama** (`:11434`), **LM Studio** (`:1234`), and **vLLM** (`:3002`). Text never leaves your machine. |
| **Google Gemini** | Fast cloud rewriting and structured drafting via your own Gemini API key. |
| **Groq** | Ultra-low-latency cloud inference via your own Groq API key. |
| **Open-Source STT** | Connects to local `whisper.cpp` (`/inference`) or any OpenAI-compatible `/v1/audio/transcriptions` endpoint for 100% private voice dictation. |

- **Encrypted Local Storage:** Cloud API keys are encrypted per Windows user using **Windows DPAPI** (`%LOCALAPPDATA%\Safetyper\provider-settings.json`).
- **Per-Site Privacy Controls:** Pin sensitive domains in Chrome/Edge to **Local only**, **Shortcut only**, or **Off** under **Writing Modes**.
- **Literal Preservation:** URLs, email addresses, `@handles`, inline `` `code` ``, numbers, times, and **Personal Dictionary** entries are strictly preserved.
- **No Hidden System Tray:** Safetyper runs as a standard desktop window—starts **Listening** on launch, minimizes cleanly, and exits completely when closed (`X`).

---

## Download & Install

### Windows (10 / 11 x64)

1. Download **`Safetyper-Setup-0.2.0-win-x64.exe`** from [safetyper.vercel.app](https://safetyper.vercel.app) or the [Latest GitHub Release](https://github.com/PradeepSomannavar/safetyper/releases/latest) (SHA-256 checksum included).
2. Run the per-user installer—the `.NET 8` runtime is bundled, running instances close automatically on upgrade, and Desktop & Start Menu shortcuts are created for you.
3. Launch **Safetyper**, open **Settings**, and click **Detect Local Models** or enter your **Gemini / Groq** API key.
4. For instant local voice dictation, download **NVIDIA Parakeet TDT v3** or **Moonshine Tiny** directly in **Settings → Voice Intelligence** (powered by our bundled Rust `safetyper-voice.exe` sidecar).

### Android (8.0+ · Native Monochrome Keyboard IME)

1. Download **`Safetyper-Android-0.2.0.apk`** (`6.1 MB`) directly from [safetyper.vercel.app](https://safetyper.vercel.app/downloads/Safetyper-Android-0.2.0.apk) on your phone and tap to install.
2. Open **Safetyper** → tap **Enable Keyboard** → switch on **Safetyper Keyboard** → tap **Switch Keyboard** and select it.
3. Tap **Grant Mic Permission** and save your **Gemini**, **Groq**, or **Local LAN** (`llama-server`) settings (encrypted via Android Keystore).
4. Open **WhatsApp, Gmail, Instagram, Slack, or any app**—use the monochrome keyboard toolbar (**Rewrite**, **Undo**, **Email**, **Tone**, and **Mic** with live 9-bar waveform + chimes).

> All desktop settings, Voice Profile, Personal Dictionary, Writing Modes, and Rewrite History are stored locally in `%LOCALAPPDATA%\Safetyper\` and preserved across upgrades.

---

## Build from Source

```powershell
# Windows Desktop App (.NET 8 SDK)
dotnet run --project windows/Safetyper.Windows.csproj

# Local Rust Voice Engine (cargo)
cargo build --release --manifest-path voice-engine/Cargo.toml

# Android Keyboard & Companion APK (JDK 17 + Android SDK 35)
gradle -p android assembleDebug

# Windows x64 Installer (Inno Setup)
.\windows\installer\Build-Installer.ps1
```

---

## Repository Structure

```text
safetyper/
├── windows/        # Native WPF desktop app, UI Automation engine, Voice HUD, and Inno Setup installer
│   ├── assets/     # Application logo (.png, .ico)
│   └── installer/  # Safetyper.iss & Build-Installer.ps1
├── voice-engine/   # Open-source Rust + sherpa-onnx local STT engine (Parakeet TDT v3, Moonshine, Whisper)
├── android/        # Native Kotlin pure-View monochrome Android Keyboard IME & Companion App
├── docs/           # Monochrome landing & download site + hosted Android APK (safetyper.vercel.app)
├── src/            # Original Chrome & Firefox browser extension (Bun + Vite)
└── vercel.json     # Vercel static hosting configuration
```

<details>
<summary><strong>Browser Extension (Legacy / Optional)</strong></summary>

```bash
bun install
bun run dev          # Chrome dev server
bun run dev:firefox  # Firefox dev server
bun run build        # Production build
```

</details>

---

## Privacy

When Safetyper checks, rewrites, or drafts text, only the active draft (and optional neighboring lines if enabled) is sent to your configured provider (**Local**, **Gemini**, or **Groq**). Use **Local** mode or per-site **Local only** rules to keep all text strictly on your device. Read the full [Privacy Policy](PRIVACY_POLICY.md).
