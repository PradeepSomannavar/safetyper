# `safetyper-voice` — Open-Source Rust Speech-to-Text Engine

Fast, local, zero-Python Rust speech-to-text & voice pre-cleaning daemon for **Safetyper** (and usable standalone with any OpenAI-compatible STT client).

## Features

- **Native Rust + ONNX Runtime (`sherpa-onnx`)** — Low memory, zero GC pauses, runs smoothly on CPU or GPU.
- **Multi-Profile Open-Source Models** (downloaded on demand into `%LOCALAPPDATA%\Safetyper\models\`):
  - `parakeet-tdt-v3` *(Default, 465 MB)* — NVIDIA Parakeet TDT v3 INT8: ultra-fast English & European languages with native punctuation.
  - `moonshine-tiny` *(102 MB)* — Ultra-lightweight English model for low-power CPUs.
  - `whisper-turbo` *(537 MB)* — Whisper Large-v3 Turbo for 99+ languages (including Hinglish & Indian languages).
- **Instant Silence Trimming & Tier-1 Rust Pre-Cleaner** — Trims dead air, strips vocal fillers (`um`, `uh`, `erm`), and collapses immediate word stutters before passing to Safetyper's LLM for mid-sentence self-correction.
- **OpenAI-Compatible HTTP API (`127.0.0.1:8082`)** — Supports `POST /v1/audio/transcriptions`, `POST /inference`, `GET /health`, `GET /v1/models`, `POST /v1/models/download`, and `POST /v1/models/select`.

## Usage

```powershell
# Start the local HTTP server on http://127.0.0.1:8082
.\safetyper-voice.exe

# List available & downloaded models
.\safetyper-voice.exe models

# Download a model from the CLI
.\safetyper-voice.exe download moonshine-tiny

# Transcribe a local WAV file directly
.\safetyper-voice.exe transcribe sample.wav moonshine-tiny
```
