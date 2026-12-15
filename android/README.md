# Safetyper for Android

Native, ultra-lightweight **Black & White monochrome Android Keyboard (IME) + Companion App** built with pure Android Views + Kotlin for Gboard-speed typing (<25 ms startup, ~25 MB idle RAM).

## Features

- **Native System Keyboard (`SafetyperInputMethodService`)** — Works inside WhatsApp, Gmail, Instagram, Slack, Chrome, and every Android app.
- **Smart AI Toolbar** right above the keys:
  - **Rewrite** — Polishes typos, grammar, shorthand, and mid-sentence self-corrections in place (with one-tap **Undo**).
  - **Email** — Turns rough notes into structured multi-paragraph emails (`Greeting → Body / Bullets → Sign-off`).
  - **Tone** — Cycles `Auto` / `Casual` / `Balanced` / `Professional` / `Concise`.
  - **Mic** — Live 9-bar monochrome waveform + Liquid-Glass start/stop chimes + Voice Dictation with filler removal & self-correction.
- **BYOK AI Providers (Encrypted via Android Keystore):** Google Gemini, Groq (also enables Groq Whisper STT), or Local LAN (`llama-server` over Wi-Fi).
- **On-Device Voice Models (`sherpa-onnx`):** Download `Moonshine Tiny EN (102 MB)` or `NVIDIA Parakeet TDT v3 (465 MB)` on demand.

## Build APK

Requires JDK 17 and Android SDK Platform 35 (stored on `D:\Android\`).

```powershell
$env:JAVA_HOME = "D:\Android\jdk-17"
$env:ANDROID_HOME = "D:\Android\Sdk"
$env:GRADLE_USER_HOME = "D:\Android\.gradle"
D:\Android\gradle-8.11.1\bin\gradle.bat -p D:\safetyper\android assembleDebug
```

Output APK: `D:\safetyper\android\app\build\outputs\apk\debug\app-debug.apk`
