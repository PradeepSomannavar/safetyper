use std::collections::HashMap;
use std::fs::{self, File};
use std::io::{BufReader, Write};
use std::path::{Path, PathBuf};
use std::sync::{Arc, RwLock};

use anyhow::{bail, Context, Result};
use futures_util::StreamExt;
use serde::Serialize;

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize)]
#[serde(rename_all = "snake_case")]
pub enum ModelFamily {
    ParakeetTdt,
    Moonshine,
    Whisper,
}

#[derive(Debug, Clone, Copy)]
pub enum DownloadSource {
    TarBz2(&'static str),
    DirectFiles(&'static [(&'static str, &'static str)]),
}

#[derive(Debug, Clone, Serialize)]
pub struct ModelSpec {
    pub id: &'static str,
    pub name: &'static str,
    pub family: ModelFamily,
    pub description: &'static str,
    pub size_mb: u32,
    pub archive_dir: &'static str,
    #[serde(skip)]
    pub source: DownloadSource,
}

pub const DEFAULT_MODEL_ID: &str = "transcribepsy2-0.6b";

const TRANSCRIBEPSY2_FILES: &[(&str, &str)] = &[
    (
        "encoder.int8.onnx",
        "https://huggingface.co/mujoosmanovic/sherpa-onnx-transcribepsy2-0.6b-int8/resolve/main/encoder.int8.onnx",
    ),
    (
        "decoder.int8.onnx",
        "https://huggingface.co/mujoosmanovic/sherpa-onnx-transcribepsy2-0.6b-int8/resolve/main/decoder.int8.onnx",
    ),
    (
        "joiner.int8.onnx",
        "https://huggingface.co/mujoosmanovic/sherpa-onnx-transcribepsy2-0.6b-int8/resolve/main/joiner.int8.onnx",
    ),
    (
        "tokens.txt",
        "https://huggingface.co/mujoosmanovic/sherpa-onnx-transcribepsy2-0.6b-int8/resolve/main/tokens.txt",
    ),
];

pub const CATALOG: &[ModelSpec] = &[
    ModelSpec {
        id: "transcribepsy2-0.6b",
        name: "TranscribePsy2 0.6B (INT8)",
        family: ModelFamily::ParakeetTdt,
        description: "New · 19% fewer errors than Parakeet v3 · 25 languages at the same blazing speed",
        size_mb: 640,
        archive_dir: "sherpa-onnx-transcribepsy2-0.6b-int8",
        source: DownloadSource::DirectFiles(TRANSCRIBEPSY2_FILES),
    },
    ModelSpec {
        id: "parakeet-tdt-v3",
        name: "NVIDIA Parakeet TDT v3 (INT8)",
        family: ModelFamily::ParakeetTdt,
        description: "Blazing-fast English + 25 European languages with native punctuation",
        size_mb: 465,
        archive_dir: "sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8",
        source: DownloadSource::TarBz2("https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2"),
    },
    ModelSpec {
        id: "moonshine-tiny",
        name: "Moonshine Tiny EN (INT8)",
        family: ModelFamily::Moonshine,
        description: "Ultra-lightweight (~102 MB) · Instant on any low-power CPU",
        size_mb: 102,
        archive_dir: "sherpa-onnx-moonshine-tiny-en-int8",
        source: DownloadSource::TarBz2("https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-moonshine-tiny-en-int8.tar.bz2"),
    },
    ModelSpec {
        id: "whisper-turbo",
        name: "Whisper Large-v3 Turbo",
        family: ModelFamily::Whisper,
        description: "Multilingual · 99+ languages including Hinglish & Indian languages",
        size_mb: 537,
        archive_dir: "sherpa-onnx-whisper-turbo",
        source: DownloadSource::TarBz2("https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-whisper-turbo.tar.bz2"),
    },
];

pub fn find_spec(id: &str) -> Option<&'static ModelSpec> {
    CATALOG.iter().find(|m| m.id.eq_ignore_ascii_case(id))
}

pub fn default_models_root() -> PathBuf {
    if let Ok(custom) = std::env::var("SAFETYPER_MODELS_DIR") {
        if !custom.trim().is_empty() {
            return PathBuf::from(custom);
        }
    }
    // Prefer a local `models/` directory next to safetyper-voice.exe when writable (avoids filling C:\).
    if let Ok(exe) = std::env::current_exe() {
        if let Some(dir) = exe.parent() {
            let candidate = dir.join("models");
            if fs::create_dir_all(&candidate).is_ok() {
                return candidate;
            }
        }
    }
    if let Ok(local_app_data) = std::env::var("LOCALAPPDATA") {
        return PathBuf::from(local_app_data).join("Safetyper").join("models");
    }
    PathBuf::from("models")
}

pub fn model_dir(models_root: &Path, spec: &ModelSpec) -> PathBuf {
    models_root.join(spec.archive_dir)
}

pub fn is_installed(models_root: &Path, spec: &ModelSpec) -> bool {
    let dir = model_dir(models_root, spec);
    if !dir.is_dir() {
        return false;
    }
    let Ok(entries) = fs::read_dir(&dir) else {
        return false;
    };
    let mut has_onnx = false;
    let mut has_tokens = false;
    for entry in entries.flatten() {
        let name = entry.file_name().to_string_lossy().to_ascii_lowercase();
        if name.ends_with(".onnx") {
            has_onnx = true;
        }
        if name.contains("tokens") && name.ends_with(".txt") {
            has_tokens = true;
        }
    }
    has_onnx && has_tokens
}

#[derive(Debug, Clone, Serialize)]
pub struct DownloadProgress {
    pub status: String, // "downloading" | "extracting" | "ready" | "error"
    pub percent: u8,
    pub downloaded_mb: f32,
    pub total_mb: f32,
    pub error: Option<String>,
}

#[derive(Default)]
pub struct DownloadTracker {
    pub map: RwLock<HashMap<String, DownloadProgress>>,
}

impl DownloadTracker {
    pub fn get(&self, id: &str) -> Option<DownloadProgress> {
        self.map.read().ok()?.get(id).cloned()
    }

    pub fn set(&self, id: &str, progress: DownloadProgress) {
        if let Ok(mut guard) = self.map.write() {
            guard.insert(id.to_string(), progress);
        }
    }
}

pub async fn download_and_extract(
    models_root: PathBuf,
    spec: &'static ModelSpec,
    tracker: Arc<DownloadTracker>,
) -> Result<PathBuf> {
    fs::create_dir_all(&models_root).context("Failed to create models directory")?;

    let client = reqwest::Client::builder()
        .user_agent("safetyper-voice/0.2.0")
        .build()?;

    match spec.source {
        DownloadSource::DirectFiles(files) => {
            let target_dir = model_dir(&models_root, spec);
            fs::create_dir_all(&target_dir).context("Failed to create model directory")?;

            let expected_total = (spec.size_mb as u64).max(1) * 1_048_576;
            let mut downloaded_total: u64 = 0;

            tracker.set(
                spec.id,
                DownloadProgress {
                    status: "downloading".into(),
                    percent: 0,
                    downloaded_mb: 0.0,
                    total_mb: spec.size_mb as f32,
                    error: None,
                },
            );

            for &(filename, url) in files {
                let final_path = target_dir.join(filename);
                let tmp_path = target_dir.join(format!("{filename}.part"));

                let response = client
                    .get(url)
                    .send()
                    .await
                    .with_context(|| format!("Failed to reach {url}"))?
                    .error_for_status()
                    .with_context(|| format!("Download failed for {filename}"))?;

                let mut file = File::create(&tmp_path).context("Failed to create temp file")?;
                let mut stream = response.bytes_stream();
                while let Some(chunk) = stream.next().await {
                    let chunk = chunk.context("Network stream interrupted")?;
                    file.write_all(&chunk)?;
                    downloaded_total += chunk.len() as u64;
                    let pct = ((downloaded_total as f64 / expected_total as f64) * 99.0).min(99.0) as u8;
                    tracker.set(
                        spec.id,
                        DownloadProgress {
                            status: "downloading".into(),
                            percent: pct,
                            downloaded_mb: downloaded_total as f32 / 1_048_576.0,
                            total_mb: spec.size_mb as f32,
                            error: None,
                        },
                    );
                }
                file.flush()?;
                drop(file);
                fs::rename(&tmp_path, &final_path).context("Failed to finalize model file")?;
            }

            if !is_installed(&models_root, spec) {
                bail!("Downloaded files did not contain expected ONNX model and tokens.txt");
            }

            tracker.set(
                spec.id,
                DownloadProgress {
                    status: "ready".into(),
                    percent: 100,
                    downloaded_mb: downloaded_total as f32 / 1_048_576.0,
                    total_mb: downloaded_total as f32 / 1_048_576.0,
                    error: None,
                },
            );
            Ok(target_dir)
        }
        DownloadSource::TarBz2(url) => {
            let tmp_archive = models_root.join(format!("{}.tar.bz2.part", spec.id));
            tracker.set(
                spec.id,
                DownloadProgress {
                    status: "downloading".into(),
                    percent: 0,
                    downloaded_mb: 0.0,
                    total_mb: spec.size_mb as f32,
                    error: None,
                },
            );

            let response = client
                .get(url)
                .send()
                .await
                .with_context(|| format!("Failed to reach {url}"))?
                .error_for_status()
                .with_context(|| format!("Download failed for {}", spec.id))?;

            let total_bytes = response.content_length().unwrap_or(spec.size_mb as u64 * 1_048_576);
            let mut file = File::create(&tmp_archive).context("Failed to create temp archive")?;
            let mut stream = response.bytes_stream();
            let mut downloaded: u64 = 0;

            while let Some(chunk) = stream.next().await {
                let chunk = chunk.context("Network stream interrupted")?;
                file.write_all(&chunk)?;
                downloaded += chunk.len() as u64;
                let pct = ((downloaded as f64 / total_bytes.max(1) as f64) * 90.0).min(90.0) as u8;
                tracker.set(
                    spec.id,
                    DownloadProgress {
                        status: "downloading".into(),
                        percent: pct,
                        downloaded_mb: downloaded as f32 / 1_048_576.0,
                        total_mb: total_bytes as f32 / 1_048_576.0,
                        error: None,
                    },
                );
            }
            file.flush()?;
            drop(file);

            tracker.set(
                spec.id,
                DownloadProgress {
                    status: "extracting".into(),
                    percent: 92,
                    downloaded_mb: total_bytes as f32 / 1_048_576.0,
                    total_mb: total_bytes as f32 / 1_048_576.0,
                    error: None,
                },
            );

            let root_clone = models_root.clone();
            let tmp_clone = tmp_archive.clone();
            tokio::task::spawn_blocking(move || -> Result<()> {
                let f = File::open(&tmp_clone).context("Failed to reopen downloaded archive")?;
                let reader = BufReader::new(f);
                let decoder = bzip2_rs::DecoderReader::new(reader);
                let mut archive = tar::Archive::new(decoder);
                archive
                    .unpack(&root_clone)
                    .context("Failed to extract .tar.bz2 model archive")?;
                let _ = fs::remove_file(&tmp_clone);
                Ok(())
            })
            .await
            .context("Extraction task panicked")??;

            if !is_installed(&models_root, spec) {
                bail!("Extracted archive did not contain expected ONNX files");
            }

            tracker.set(
                spec.id,
                DownloadProgress {
                    status: "ready".into(),
                    percent: 100,
                    downloaded_mb: total_bytes as f32 / 1_048_576.0,
                    total_mb: total_bytes as f32 / 1_048_576.0,
                    error: None,
                },
            );

            Ok(model_dir(&models_root, spec))
        }
    }
}
