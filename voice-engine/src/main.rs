mod audio;
mod catalog;
mod cleaner;
mod sherpa;

use std::net::SocketAddr;
use std::path::PathBuf;
use std::sync::{Arc, Mutex};
use std::time::Instant;

use anyhow::{Context, Result};
use axum::extract::{DefaultBodyLimit, Multipart, State};
use axum::http::StatusCode;
use axum::routing::{get, post};
use axum::{Json, Router};
use serde::{Deserialize, Serialize};

use crate::catalog::{
    default_models_root, download_and_extract, find_spec, is_installed, model_dir, DownloadProgress,
    DownloadTracker, CATALOG, DEFAULT_MODEL_ID,
};
use crate::sherpa::{RecognizerHandle, SherpaRuntime};

struct AppState {
    models_root: PathBuf,
    runtime: Arc<SherpaRuntime>,
    recognizer: Mutex<Option<RecognizerHandle>>,
    tracker: Arc<DownloadTracker>,
}

impl AppState {
    fn try_load_model(&self, model_id: &str) -> Result<String> {
        let spec = find_spec(model_id)
            .with_context(|| format!("Unknown model '{model_id}'"))?;
        if !is_installed(&self.models_root, spec) {
            anyhow::bail!("Model '{}' is not downloaded yet.", spec.id);
        }
        let dir = model_dir(&self.models_root, spec);
        let handle = RecognizerHandle::load(Arc::clone(&self.runtime), spec, &dir)?;
        let mut guard = self.recognizer.lock().unwrap();
        *guard = Some(handle);
        Ok(spec.id.to_string())
    }

    fn auto_load_best_installed(&self, preferred: Option<&str>) {
        if let Some(pref) = preferred {
            if self.try_load_model(pref).is_ok() {
                eprintln!("[safetyper-voice] Loaded preferred model: {pref}");
                return;
            }
        }
        for spec in CATALOG {
            if is_installed(&self.models_root, spec) {
                match self.try_load_model(spec.id) {
                    Ok(id) => {
                        eprintln!("[safetyper-voice] Auto-loaded installed model: {id}");
                        return;
                    }
                    Err(e) => eprintln!("[safetyper-voice] Failed to load {}: {e:#}", spec.id),
                }
            }
        }
        eprintln!("[safetyper-voice] No STT model downloaded yet. Use Settings or POST /v1/models/download.");
    }
}

#[derive(Serialize)]
struct HealthResponse {
    status: &'static str,
    engine: &'static str,
    version: &'static str,
    active_model: Option<String>,
    loaded: bool,
    models_dir: String,
}

#[derive(Serialize)]
struct ModelInfo {
    id: &'static str,
    name: &'static str,
    description: &'static str,
    size_mb: u32,
    installed: bool,
    active: bool,
    download: Option<DownloadProgress>,
}

#[derive(Serialize)]
struct ModelsListResponse {
    models_dir: String,
    active_model: Option<String>,
    data: Vec<ModelInfo>,
}

#[derive(Deserialize)]
struct ModelRequest {
    model: String,
}

#[derive(Serialize)]
struct TranscriptionResponse {
    text: String,
    raw_text: String,
    model: String,
    audio_ms: u64,
    inference_ms: u64,
}

#[tokio::main]
async fn main() -> Result<()> {
    let args: Vec<String> = std::env::args().collect();
    let models_root = default_models_root();

    match args.get(1).map(|s| s.as_str()) {
        Some("models") => {
            println!("Models directory: {}", models_root.display());
            for spec in CATALOG {
                let status = if is_installed(&models_root, spec) { "installed" } else { "not downloaded" };
                println!("  {:18} {:>4} MB  [{:14}]  {}", spec.id, spec.size_mb, status, spec.name);
            }
            return Ok(());
        }
        Some("download") => {
            let id = args.get(2).map(|s| s.as_str()).unwrap_or(DEFAULT_MODEL_ID);
            let spec = find_spec(id).with_context(|| format!("Unknown model '{id}'"))?;
            println!("Downloading {} ({} MB)...", spec.name, spec.size_mb);
            let tracker = Arc::new(DownloadTracker::default());
            let dir = download_and_extract(models_root, spec, tracker).await?;
            println!("Ready at {}", dir.display());
            return Ok(());
        }
        Some("transcribe") => {
            let wav_path = args.get(2).context("Usage: safetyper-voice transcribe <path.wav> [model_id]")?;
            let model_id = args.get(3).map(|s| s.as_str());
            let runtime = Arc::new(SherpaRuntime::load()?);
            let spec = model_id
                .and_then(find_spec)
                .or_else(|| CATALOG.iter().find(|s| is_installed(&models_root, s)))
                .context("No STT model installed. Run: safetyper-voice download moonshine-tiny")?;
            let dir = model_dir(&models_root, spec);
            let t0 = Instant::now();
            let rec = RecognizerHandle::load(runtime, spec, &dir)?;
            let load_ms = t0.elapsed().as_millis();
            let bytes = std::fs::read(wav_path)?;
            let decoded = audio::decode_wav(&bytes)?;
            let trimmed = audio::trim_silence(&decoded.samples, decoded.sample_rate);
            let t1 = Instant::now();
            let raw = rec.transcribe(decoded.sample_rate, &trimmed)?;
            let inf_ms = t1.elapsed().as_millis();
            let cleaned = cleaner::preclean_transcript(&raw);
            println!("Model: {} (load {}ms, infer {}ms)", spec.id, load_ms, inf_ms);
            println!("Raw:     {raw}");
            println!("Cleaned: {cleaned}");
            return Ok(());
        }
        _ => {}
    }

    let port: u16 = std::env::var("SAFETYPER_VOICE_PORT")
        .ok()
        .and_then(|v| v.parse().ok())
        .unwrap_or(8082);
    let preferred_model = std::env::var("SAFETYPER_VOICE_MODEL").ok();

    let runtime = Arc::new(SherpaRuntime::load()?);
    let state = Arc::new(AppState {
        models_root,
        runtime,
        recognizer: Mutex::new(None),
        tracker: Arc::new(DownloadTracker::default()),
    });

    state.auto_load_best_installed(preferred_model.as_deref());

    let app = Router::new()
        .route("/health", get(health))
        .route("/v1/models", get(list_models))
        .route("/v1/models/download", post(start_download))
        .route("/v1/models/select", post(select_model))
        .route("/inference", post(transcribe_endpoint))
        .route("/v1/audio/transcriptions", post(transcribe_endpoint))
        .layer(DefaultBodyLimit::max(32 * 1024 * 1024))
        .with_state(state);

    let addr = SocketAddr::from(([127, 0, 0, 1], port));
    eprintln!("[safetyper-voice] Listening on http://{addr}");
    let listener = tokio::net::TcpListener::bind(addr).await?;
    axum::serve(listener, app).await?;
    Ok(())
}

async fn health(State(state): State<Arc<AppState>>) -> Json<HealthResponse> {
    let active = state
        .recognizer
        .lock()
        .unwrap()
        .as_ref()
        .map(|r| r.model_id.clone());
    Json(HealthResponse {
        status: "ok",
        engine: "safetyper-voice",
        version: env!("CARGO_PKG_VERSION"),
        loaded: active.is_some(),
        active_model: active,
        models_dir: state.models_root.to_string_lossy().to_string(),
    })
}

async fn list_models(State(state): State<Arc<AppState>>) -> Json<ModelsListResponse> {
    let active = state
        .recognizer
        .lock()
        .unwrap()
        .as_ref()
        .map(|r| r.model_id.clone());
    let data = CATALOG
        .iter()
        .map(|spec| ModelInfo {
            id: spec.id,
            name: spec.name,
            description: spec.description,
            size_mb: spec.size_mb,
            installed: is_installed(&state.models_root, spec),
            active: active.as_deref() == Some(spec.id),
            download: state.tracker.get(spec.id),
        })
        .collect();
    Json(ModelsListResponse {
        models_dir: state.models_root.to_string_lossy().to_string(),
        active_model: active,
        data,
    })
}

async fn start_download(
    State(state): State<Arc<AppState>>,
    Json(req): Json<ModelRequest>,
) -> Result<Json<serde_json::Value>, (StatusCode, String)> {
    let Some(spec) = find_spec(&req.model) else {
        return Err((StatusCode::BAD_REQUEST, format!("Unknown model '{}'", req.model)));
    };

    if let Some(existing) = state.tracker.get(spec.id) {
        if existing.status == "downloading" || existing.status == "extracting" {
            return Ok(Json(serde_json::json!({ "status": existing.status, "model": spec.id })));
        }
    }

    let state_clone = Arc::clone(&state);
    tokio::spawn(async move {
        match download_and_extract(
            state_clone.models_root.clone(),
            spec,
            Arc::clone(&state_clone.tracker),
        )
        .await
        {
            Ok(_) => {
                // Auto-select the freshly downloaded model
                let st = Arc::clone(&state_clone);
                let _ = tokio::task::spawn_blocking(move || st.try_load_model(spec.id)).await;
            }
            Err(e) => {
                state_clone.tracker.set(
                    spec.id,
                    DownloadProgress {
                        status: "error".into(),
                        percent: 0,
                        downloaded_mb: 0.0,
                        total_mb: spec.size_mb as f32,
                        error: Some(format!("{e:#}")),
                    },
                );
            }
        }
    });

    Ok(Json(serde_json::json!({ "status": "downloading", "model": spec.id })))
}

async fn select_model(
    State(state): State<Arc<AppState>>,
    Json(req): Json<ModelRequest>,
) -> Result<Json<serde_json::Value>, (StatusCode, String)> {
    let id = req.model.clone();
    let st = Arc::clone(&state);
    let loaded = tokio::task::spawn_blocking(move || st.try_load_model(&id))
        .await
        .map_err(|e| (StatusCode::INTERNAL_SERVER_ERROR, e.to_string()))?
        .map_err(|e| (StatusCode::BAD_REQUEST, format!("{e:#}")))?;

    Ok(Json(serde_json::json!({ "status": "loaded", "model": loaded })))
}

async fn transcribe_endpoint(
    State(state): State<Arc<AppState>>,
    mut multipart: Multipart,
) -> Result<Json<TranscriptionResponse>, (StatusCode, String)> {
    let mut audio_bytes: Option<Vec<u8>> = None;
    let mut requested_model: Option<String> = None;

    while let Some(field) = multipart
        .next_field()
        .await
        .map_err(|e| (StatusCode::BAD_REQUEST, format!("Invalid multipart upload: {e}")))?
    {
        let name = field.name().unwrap_or_default().to_string();
        if name == "file" {
            let bytes = field
                .bytes()
                .await
                .map_err(|e| (StatusCode::BAD_REQUEST, format!("Failed reading audio: {e}")))?;
            audio_bytes = Some(bytes.to_vec());
        } else if name == "model" {
            if let Ok(text) = field.text().await {
                let trimmed = text.trim();
                if !trimmed.is_empty() && find_spec(trimmed).is_some() {
                    requested_model = Some(trimmed.to_string());
                }
            }
        }
    }

    let wav_bytes = audio_bytes.ok_or((StatusCode::BAD_REQUEST, "Missing 'file' field".into()))?;
    let st = Arc::clone(&state);

    let result = tokio::task::spawn_blocking(move || -> Result<TranscriptionResponse> {
        let decoded = audio::decode_wav(&wav_bytes)?;
        let audio_ms = ((decoded.samples.len() as u64) * 1000) / (decoded.sample_rate.max(1) as u64);
        let trimmed = audio::trim_silence(&decoded.samples, decoded.sample_rate);
        if trimmed.is_empty() {
            let model_name = st
                .recognizer
                .lock()
                .unwrap()
                .as_ref()
                .map(|r| r.model_id.clone())
                .unwrap_or_else(|| "none".into());
            return Ok(TranscriptionResponse {
                text: String::new(),
                raw_text: String::new(),
                model: model_name,
                audio_ms,
                inference_ms: 0,
            });
        }

        // Switch model on the fly if requested and installed
        if let Some(req_id) = requested_model {
            let needs_load = st
                .recognizer
                .lock()
                .unwrap()
                .as_ref()
                .map(|r| !r.model_id.eq_ignore_ascii_case(&req_id))
                .unwrap_or(true);
            if needs_load {
                let _ = st.try_load_model(&req_id);
            }
        }

        let guard = st.recognizer.lock().unwrap();
        let rec = guard.as_ref().context(
            "No local STT model loaded. Download Moonshine Tiny or Parakeet TDT v3 in Safetyper Settings.",
        )?;

        let t0 = Instant::now();
        let raw_text = rec.transcribe(decoded.sample_rate, &trimmed)?;
        let inference_ms = t0.elapsed().as_millis() as u64;
        let text = cleaner::preclean_transcript(&raw_text);

        Ok(TranscriptionResponse {
            text,
            raw_text,
            model: rec.model_id.clone(),
            audio_ms,
            inference_ms,
        })
    })
    .await
    .map_err(|e| (StatusCode::INTERNAL_SERVER_ERROR, e.to_string()))?
    .map_err(|e| (StatusCode::SERVICE_UNAVAILABLE, format!("{e:#}")))?;

    Ok(Json(result))
}
