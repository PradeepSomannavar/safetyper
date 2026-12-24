<div align="center">

<br/>

<img src="windows/assets/Safetyper.png" alt="Safetyper" width="92" height="92" />

<h1>Safetyper</h1>

<p>
  <strong>Type rough. Send sharp.</strong><br/>
  A silent, monochrome AI writing &amp; voice instrument for <strong>Windows</strong> and <strong>Android</strong>—real-time inline rewrites, structured Gmail drafts, inline quick-drafting, and a local <strong>Rust + ONNX</strong> speech engine that runs at 14.7&times; real-time on CPU.
</p>

<p>
  <a href="https://safetyper.vercel.app">
    <img src="https://img.shields.io/badge/Website-safetyper.vercel.app-FFFFFF?style=for-the-badge&labelColor=08090A" alt="Website" />
  </a>
  <a href="https://github.com/PradeepSomannavar/safetyper/releases/latest">
    <img src="https://img.shields.io/badge/Release-v0.2.0-14161B?style=for-the-badge&labelColor=08090A" alt="Release v0.2.0" />
  </a>
  <a href="https://safetyper.vercel.app/downloads/Safetyper-Android-0.2.0.apk">
    <img src="https://img.shields.io/badge/Android-APK%206.1%20MB-14161B?style=for-the-badge&labelColor=08090A" alt="Android APK" />
  </a>
</p>

<p>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-111215?style=flat-square&labelColor=08090A" alt="Windows" />
  <img src="https://img.shields.io/badge/Android-8.0%2B%20IME-111215?style=flat-square&labelColor=08090A" alt="Android" />
  <img src="https://img.shields.io/badge/Voice%20Engine-Rust%20%2B%20ONNX-111215?style=flat-square&labelColor=08090A" alt="Rust + ONNX" />
  <img src="https://img.shields.io/badge/Providers-Local%20LLM%20%7C%20Gemini%20%7C%20Groq-111215?style=flat-square&labelColor=08090A" alt="Providers" />
  <img src="https://img.shields.io/badge/Privacy-Local--First%20%26%20BYOK-111215?style=flat-square&labelColor=08090A" alt="Local-First" />
</p>

<p>
  <a href="https://safetyper.vercel.app"><strong>Download Page</strong></a> &nbsp;&middot;&nbsp;
  <a href="#windows-desktop"><strong>Windows</strong></a> &nbsp;&middot;&nbsp;
  <a href="#android-keyboard-ime"><strong>Android</strong></a> &nbsp;&middot;&nbsp;
  <a href="#rust-voice-engine-safetyper-voice"><strong>Rust Voice Engine</strong></a> &nbsp;&middot;&nbsp;
  <a href="#benchmarks"><strong>Benchmarks</strong></a> &nbsp;&middot;&nbsp;
  <a href="#build-from-source"><strong>Build</strong></a>
</p>

</div>

---

## What Safetyper Does

Writing assistants shouldn't trap you in a browser tab or force copy-paste gymnastics. **Safetyper** lives natively inside your OS—as a **Windows desktop workspace + UI Automation engine** and an **ultra-lightweight Android system keyboard**—polishing rough drafts, drafting structured emails, and turning spoken thoughts into clean text across **WhatsApp, Gmail, Slack, X, LinkedIn, Chrome, Edge, Notepad, and Electron IDEs** (Antigravity IDE, VS Code, Cursor).

<table>
  <tr>
    <td width="50%" valign="top">
      <h3>Live Inline Rewrites</h3>
      Polishes typos, grammar, shorthand, and awkward phrasing right where you type. Press <code>Tab</code> to apply in place, <code>Esc</code> to dismiss, or <code>Ctrl+Z</code> to undo in one step.
    </td>
    <td width="50%" valign="top">
      <h3>Structured Gmail Drafting</h3>
      Turns rough notes into ready-to-send multi-paragraph emails—greeting, crisp body or <code>- </code> bullets, and your personal sign-off—or finishes half-written emails in place.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <h3>Local Rust + ONNX Voice Engine</h3>
      Hold <code>Right Alt</code> (or double-tap for hands-free) to dictate with a live 9-bar monochrome waveform HUD and synthesized liquid-glass chimes. Transcribes locally on CPU in <strong>~360 ms</strong>.
    </td>
    <td width="50%" valign="top">
      <h3>Mid-Sentence Self-Correction</h3>
      Speak or type naturally—corrections like <em>"meet at 4pm no actually 3:30pm"</em> resolve cleanly to <em>"Let's meet at 3:30 pm."</em> with vocal fillers and stutters stripped.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <h3>Quick-Draft Bar &amp; Command Palette</h3>
      Press <code>Ctrl+Shift+Space</code> in any empty box to generate a reply from a brief instruction, or <code>Ctrl+Shift+F9</code> for <strong>Polish</strong>, <strong>Concise</strong>, <strong>Professional</strong>, <strong>Draft email</strong>, <strong>Improve prompt</strong>, and <strong>Organize notes</strong>.
    </td>
    <td width="50%" valign="top">
      <h3>Native Android Keyboard (6.1 MB)</h3>
      Pure Android View monochrome QWERTY keyboard (Gboard-class startup, ~25 MB idle RAM) with one-tap <strong>Rewrite</strong>, <strong>Undo</strong>, <strong>Email</strong>, <strong>Tone</strong>, and <strong>Mic</strong> in every mobile app.
    </td>
  </tr>
</table>

---

## Architecture

```mermaid
flowchart LR
    subgraph Clients["Native Monochrome Clients"]
        WIN["Windows WPF App<br/>UI Automation + Live HUD"]
        AND["Android Keyboard IME<br/>Pure Views · 6.1 MB APK"]
    end

    subgraph Voice["Rust Voice Sidecar (safetyper-voice)"]
        VAD["Silence Trimmer<br/>+ Tier-1 Pre-Cleaner"]
        ONNX["sherpa-onnx Runtime<br/>Parakeet TDT v3 · Moonshine · Whisper"]
        VAD --> ONNX
    end

    subgraph LLMs["AI Providers (Local-First & BYOK)"]
        LOC["Local LLM<br/>llama.cpp · Ollama · LM Studio · vLLM"]
        CLD["Cloud BYOK (Encrypted)<br/>Google Gemini · Groq"]
    end

    WIN --> Voice
    WIN --> LLMs
    AND --> LLMs
    Voice -->|"Clean transcript (~360ms)"| WIN
```

---

## Structured Email & Self-Correction in Action

<table>
  <tr>
    <th align="left" width="46%">Rough Input</th>
    <th align="left" width="54%">Safetyper Output</th>
  </tr>
  <tr>
    <td valign="top">
      <strong>Gmail Notes</strong><br/>
      <code>update engineering team: v0.2.0 build is live on staging, fixed Gmail draft and Antigravity detection, please test before 6 pm IST</code>
    </td>
    <td valign="top">
<pre>Hi Team,

The v0.2.0 build is now live on staging. This update includes the following fixes:

- Gmail draft issue
- Antigravity detection

Please complete your testing by 6 pm IST.

Best,
Pradeep</pre>
    </td>
  </tr>
  <tr>
    <td valign="top">
      <strong>Spoken / Typed Self-Correction</strong><br/>
      <code>um lets meet at 4pm no actually 3:30pm near the metro station</code>
    </td>
    <td valign="top">
      <code>Let's meet at 3:30 pm near the metro station.</code>
    </td>
  </tr>
  <tr>
    <td valign="top">
      <strong>Literal Preservation</strong><br/>
      <code>plz check why https://api.acme.io returns 502 after updating `auth.ts`</code>
    </td>
    <td valign="top">
      <code>Please check why https://api.acme.io returns 502 after updating `auth.ts`.</code>
    </td>
  </tr>
</table>

---

## Benchmarks

Measured on a standard laptop CPU + RTX 3050 (4 GB VRAM) running **100% locally** with zero cloud calls:

| Component | Model | Footprint | Speed | Accuracy |
| --- | --- | --- | --- | --- |
| **Rust Voice Engine** (`safetyper-voice`) | NVIDIA Parakeet TDT v3 (INT8, CPU) | 742 MB RAM · **0 VRAM** | **`361 ms` p50** (`14.7×` real-time) | 8 / 8 clips (2s – 15s) |
| **Rust Voice Engine** (Lightweight) | Moonshine Tiny EN (INT8, CPU) | 102 MB on disk · **0 VRAM** | **`258 ms` avg** | Ultra-fast on low-end CPUs |
| **Local LLM** (`llama-server`) | Terminus-1 Q4_K_M (GPU) | 1.43 GB VRAM | **`491 ms` avg** inline rewrite | Zero rate limits, 100% offline |
| **Android Keyboard** (`Safetyper IME`) | Native Kotlin + Pure Views | **6.1 MB APK** · ~25 MB RAM | **< 25 ms** keyboard open | Works in every Android app |

---

## Windows Desktop

### Download & Install
1. Download **`Safetyper-Setup-0.2.0-win-x64.exe`** from [safetyper.vercel.app](https://safetyper.vercel.app) or the [Latest GitHub Release](https://github.com/PradeepSomannavar/safetyper/releases/latest).
2. Run the per-user installer—`.NET 8` is bundled, running instances close cleanly on upgrade, and Desktop & Start Menu shortcuts are created automatically.
3. Open **Settings** → click **Detect Local Models** (`llama.cpp :8081`, `Ollama :11434`, `LM Studio :1234`, `vLLM :3002`) or save your DPAPI-encrypted **Gemini / Groq** key.
4. Under **Voice Intelligence**, download **NVIDIA Parakeet TDT v3** or **Moonshine Tiny** with one click.

### Keyboard Shortcuts

| Shortcut | Action |
| --- | --- |
| `Tab` | Apply the suggested rewrite or drafted email in place |
| `Esc` | Dismiss suggestion card, close command palette, or cancel dictation |
| `Ctrl+Z` | Undo an applied rewrite in one step |
| `Ctrl+Shift+Space` | Open **Quick-Draft Bar** to generate a message from an instruction |
| `Ctrl+Shift+F9` | Open **Writing Commands** (*Polish*, *Concise*, *Professional*, *Draft email*, *Improve prompt*, *Organize notes*) |
| `Ctrl+Shift+F8` | Rewrite selected text (up to 1,200 characters) |
| `Hold Right Alt` | Push-to-Talk voice dictation (**double-tap** to lock hands-free; configurable to `Right Ctrl` / `F10`) |

> See [windows/README.md](windows/README.md) for full Windows documentation.

---

## Android Keyboard (IME)

1. Download **`Safetyper-Android-0.2.0.apk`** (`6.1 MB`) directly on your phone from [safetyper.vercel.app/downloads/Safetyper-Android-0.2.0.apk](https://safetyper.vercel.app/downloads/Safetyper-Android-0.2.0.apk).
2. Open **Safetyper** → tap **Enable Keyboard** → turn on **Safetyper Keyboard** → tap **Switch Keyboard**.
3. Tap **Grant Mic Permission** and enter your **Gemini**, **Groq** (also unlocks Groq Whisper), or **Local LAN** (`llama-server` over Wi-Fi) config—encrypted with **Android Keystore**.
4. Open **WhatsApp, Gmail, Instagram, Slack, or Chrome**—use the monochrome keyboard toolbar (**Rewrite**, **Undo**, **Email**, **Tone**, and **Mic**).

> See [android/README.md](android/README.md) for full Android documentation.

---

## Rust Voice Engine (`safetyper-voice`)

Safetyper ships a standalone, open-source Rust HTTP daemon (`127.0.0.1:8082`) powered by `sherpa-onnx`—managed automatically by Safetyper and usable by any OpenAI-compatible STT client:

- **Multi-profile ONNX models** (downloaded on demand): `transcribepsy2-0.6b` (640 MB, 19% fewer errors than Parakeet v3), `parakeet-tdt-v3` (465 MB), `moonshine-tiny` (102 MB), `whisper-turbo` (537 MB, 99+ languages / Hinglish).
- **Endpoints:** `GET /health`, `GET /v1/models`, `POST /v1/models/download`, `POST /v1/models/select`, `POST /inference`, `POST /v1/audio/transcriptions`.
- **CLI:** `safetyper-voice models`, `safetyper-voice download <id>`, `safetyper-voice transcribe <file.wav>`.

> See [voice-engine/README.md](voice-engine/README.md) for standalone usage.

---

## Privacy & Security

- **Local-First by Design:** Run both **Rust ONNX STT** and **Local LLM** completely offline—zero bytes leave your machine.
- **Encrypted Credentials:** Cloud API keys are encrypted locally via **Windows DPAPI** (`%LOCALAPPDATA%\Safetyper\`) and **Android Keystore**.
- **Per-Site Controls:** Pin sensitive browser domains to **Local only**, **Shortcut only**, or **Off** under **Writing Modes**.
- **Literal Preservation:** URLs, email addresses, `@handles`, inline `` `code` ``, numbers, times, and **Personal Dictionary** terms are preserved verbatim.
- Read the full [Privacy Policy](PRIVACY_POLICY.md).

---

## Build from Source

```powershell
# Windows Desktop App (.NET 8 SDK)
dotnet run --project windows/Safetyper.Windows.csproj

# Local Rust Voice Engine (Cargo)
cargo build --release --manifest-path voice-engine/Cargo.toml

# Android Monochrome Keyboard APK (JDK 17 + Android SDK 35)
gradle -p android assembleDebug

# Windows x64 Installer (Inno Setup)
.\windows\installer\Build-Installer.ps1
```

<details>
<summary><strong>Repository Structure &amp; Legacy Browser Extension</strong></summary>

```text
safetyper/
├── windows/        # Native WPF desktop app, UI Automation engine, Voice HUD & Inno Setup installer
│   ├── assets/     # Application logo (.png, .ico)
│   └── installer/  # Safetyper.iss & Build-Installer.ps1
├── voice-engine/   # Open-source Rust + sherpa-onnx local STT engine (Parakeet, Moonshine, Whisper)
├── android/        # Native Kotlin pure-View monochrome Android Keyboard IME & Companion App
├── docs/           # Monochrome download site + hosted Android APK (safetyper.vercel.app)
├── src/            # Original Chrome & Firefox browser extension (Bun + Vite)
└── vercel.json     # Vercel static hosting configuration
```

```bash
# Legacy browser extension (optional)
bun install && bun run dev
```

</details>
