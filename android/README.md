# Safetyper for Android

Native, ultra-lightweight **Black & White monochrome Android Keyboard (IME) + 4-Tab Companion App** built with pure Android Views + Kotlin (`6.14 MB` APK, <25 ms keyboard open, ~25 MB idle RAM).

## Keyboard Features (`SafetyperInputMethodService`)

- **Pure-View Monochrome QWERTY & Symbols Keyboard:**
  - **Floating Key Pop-Up Preview Bubble** above your thumb on press.
  - **Long-Press Top Row for Numbers (`1–0`)** + long-press `,` (`@`) and `.` (`?`).
  - **Spacebar Cursor Scrubbing** — slide left/right on the spacebar to move the cursor smoothly.
  - **Double-Space Period** & **Smart Auto-Capitalization** after `. `, `? `, `! `.
  - **Hold-to-Delete Backspace** and configurable haptic feedback.
- **Scrollable Smart AI Toolbar + Pinned Mic:**
  - **Rewrite** — Polishes typos, grammar, shorthand, and mid-sentence self-corrections in place (with one-tap **Undo** and live latency readout).
  - **Email** — Turns rough notes into structured multi-paragraph emails (`Greeting → Body / Bullets → Sign-off`).
  - **Prompt** — Sharpens AI prompts without answering them.
  - **Quick Draft** — Inline prompt bar right inside the keyboard to generate a ready-to-send reply from scratch.
  - **Tone** — Cycles `Auto` / `Casual` / `Balanced` / `Professional` / `Concise`.
  - **Mic** — Live 9-bar monochrome waveform + Liquid-Glass start/stop chimes + Voice Dictation with filler removal & self-correction.

## Companion App (`MainActivity` — 4 Monochrome Tabs)

- **Workbench:** Live Keyboard & Mic setup status + Rewrite/Email/Prompt/Concise Studio with Copy & Use as Input.
- **History:** Persistent last 50 rewrites, emails, quick drafts, and voice dictations with one-tap Copy & Clear.
- **Voice:** Chime tester, On-Demand ONNX Voice Models (`Moonshine Tiny 102 MB`, `NVIDIA Parakeet TDT v3 465 MB` with live progress bar), and Personal Voice & Email Profile.
- **Settings:** Android Keystore–encrypted BYOK Providers (**Gemini**, **Groq**, **Local LAN** `llama-server`) with live **Test Connection**, Keyboard Preferences (`Haptics`, `Key Pop-Up`, `Double-Space Period`), and **Personal Dictionary**.

## Build APK

```powershell
$env:JAVA_HOME = "D:\Android\jdk-17"
$env:ANDROID_HOME = "D:\Android\Sdk"
$env:GRADLE_USER_HOME = "D:\Android\.gradle"
D:\Android\gradle-8.11.1\bin\gradle.bat -p D:\safetyper\android assembleDebug
```
