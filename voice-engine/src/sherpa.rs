use std::ffi::{CStr, CString};
use std::fs;
use std::os::raw::{c_char, c_float, c_int};
use std::path::{Path, PathBuf};
use std::ptr;

use anyhow::{bail, Context, Result};
use libloading::{Library, Symbol};

use crate::catalog::{ModelFamily, ModelSpec};

// =========================================================================
// Exact C-API v1.13.8 struct layouts from sherpa-onnx/c-api/c-api.h
// =========================================================================

#[repr(C)]
#[derive(Default)]
struct SherpaOnnxFeatureConfig {
    sample_rate: i32,
    feature_dim: i32,
}

#[repr(C)]
struct SherpaOnnxOfflineTransducerModelConfig {
    encoder: *const c_char,
    decoder: *const c_char,
    joiner: *const c_char,
}

#[repr(C)]
struct SherpaOnnxOfflineParaformerModelConfig {
    model: *const c_char,
}

#[repr(C)]
struct SherpaOnnxOfflineNemoEncDecCtcModelConfig {
    model: *const c_char,
}

#[repr(C)]
struct SherpaOnnxOfflineWhisperModelConfig {
    encoder: *const c_char,
    decoder: *const c_char,
    language: *const c_char,
    task: *const c_char,
    tail_paddings: i32,
    enable_token_timestamps: i32,
    enable_segment_timestamps: i32,
}

#[repr(C)]
struct SherpaOnnxOfflineCanaryModelConfig {
    encoder: *const c_char,
    decoder: *const c_char,
    src_lang: *const c_char,
    tgt_lang: *const c_char,
    use_pnc: i32,
}

#[repr(C)]
struct SherpaOnnxOfflineCohereTranscribeModelConfig {
    encoder: *const c_char,
    decoder: *const c_char,
    language: *const c_char,
    use_punct: i32,
    use_itn: i32,
}

#[repr(C)]
struct SherpaOnnxOfflineFireRedAsrModelConfig {
    encoder: *const c_char,
    decoder: *const c_char,
}

#[repr(C)]
struct SherpaOnnxOfflineFireRedAsrCtcModelConfig {
    model: *const c_char,
}

#[repr(C)]
struct SherpaOnnxOfflineMoonshineModelConfig {
    preprocessor: *const c_char,
    encoder: *const c_char,
    uncached_decoder: *const c_char,
    cached_decoder: *const c_char,
    merged_decoder: *const c_char,
}

#[repr(C)]
struct SherpaOnnxOfflineTdnnModelConfig {
    model: *const c_char,
}

#[repr(C)]
struct SherpaOnnxOfflineLMConfig {
    model: *const c_char,
    scale: c_float,
}

#[repr(C)]
struct SherpaOnnxOfflineSenseVoiceModelConfig {
    model: *const c_char,
    language: *const c_char,
    use_itn: i32,
}

#[repr(C)]
struct SherpaOnnxOfflineDolphinModelConfig {
    model: *const c_char,
}

#[repr(C)]
struct SherpaOnnxOfflineZipformerCtcModelConfig {
    model: *const c_char,
}

#[repr(C)]
struct SherpaOnnxOfflineWenetCtcModelConfig {
    model: *const c_char,
}

#[repr(C)]
struct SherpaOnnxOfflineOmnilingualAsrCtcModelConfig {
    model: *const c_char,
}

#[repr(C)]
struct SherpaOnnxOfflineFunASRNanoModelConfig {
    encoder_adaptor: *const c_char,
    llm: *const c_char,
    embedding: *const c_char,
    tokenizer: *const c_char,
    system_prompt: *const c_char,
    user_prompt: *const c_char,
    max_new_tokens: i32,
    temperature: c_float,
    top_p: c_float,
    seed: i32,
    language: *const c_char,
    itn: i32,
    hotwords: *const c_char,
}

#[repr(C)]
struct SherpaOnnxOfflineQwen3ASRModelConfig {
    conv_frontend: *const c_char,
    encoder: *const c_char,
    decoder: *const c_char,
    tokenizer: *const c_char,
    max_total_len: i32,
    max_new_tokens: i32,
    temperature: c_float,
    top_p: c_float,
    seed: i32,
    hotwords: *const c_char,
}

#[repr(C)]
struct SherpaOnnxOfflineMedAsrCtcModelConfig {
    model: *const c_char,
}

#[repr(C)]
struct SherpaOnnxHomophoneReplacerConfig {
    dict_dir: *const c_char,
    lexicon: *const c_char,
    rule_fsts: *const c_char,
}

#[repr(C)]
struct SherpaOnnxOfflineModelConfig {
    transducer: SherpaOnnxOfflineTransducerModelConfig,
    paraformer: SherpaOnnxOfflineParaformerModelConfig,
    nemo_ctc: SherpaOnnxOfflineNemoEncDecCtcModelConfig,
    whisper: SherpaOnnxOfflineWhisperModelConfig,
    tdnn: SherpaOnnxOfflineTdnnModelConfig,
    tokens: *const c_char,
    num_threads: i32,
    debug: i32,
    provider: *const c_char,
    model_type: *const c_char,
    modeling_unit: *const c_char,
    bpe_vocab: *const c_char,
    telespeech_ctc: *const c_char,
    sense_voice: SherpaOnnxOfflineSenseVoiceModelConfig,
    moonshine: SherpaOnnxOfflineMoonshineModelConfig,
    fire_red_asr: SherpaOnnxOfflineFireRedAsrModelConfig,
    dolphin: SherpaOnnxOfflineDolphinModelConfig,
    zipformer_ctc: SherpaOnnxOfflineZipformerCtcModelConfig,
    canary: SherpaOnnxOfflineCanaryModelConfig,
    wenet_ctc: SherpaOnnxOfflineWenetCtcModelConfig,
    omnilingual: SherpaOnnxOfflineOmnilingualAsrCtcModelConfig,
    medasr: SherpaOnnxOfflineMedAsrCtcModelConfig,
    funasr_nano: SherpaOnnxOfflineFunASRNanoModelConfig,
    fire_red_asr_ctc: SherpaOnnxOfflineFireRedAsrCtcModelConfig,
    qwen3_asr: SherpaOnnxOfflineQwen3ASRModelConfig,
    cohere_transcribe: SherpaOnnxOfflineCohereTranscribeModelConfig,
}

#[repr(C)]
struct SherpaOnnxOfflineRecognizerConfig {
    feat_config: SherpaOnnxFeatureConfig,
    model_config: SherpaOnnxOfflineModelConfig,
    lm_config: SherpaOnnxOfflineLMConfig,
    decoding_method: *const c_char,
    max_active_paths: i32,
    hotwords_file: *const c_char,
    hotwords_score: c_float,
    rule_fsts: *const c_char,
    rule_fars: *const c_char,
    blank_penalty: c_float,
    hr: SherpaOnnxHomophoneReplacerConfig,
}

#[repr(C)]
struct SherpaOnnxOfflineRecognizerResult {
    text: *const c_char,
    timestamps: *mut c_float,
    count: i32,
    tokens: *const c_char,
    tokens_arr: *const *const c_char,
    json: *const c_char,
    lang: *const c_char,
    emotion: *const c_char,
    event: *const c_char,
    durations: *mut c_float,
}

#[repr(C)]
struct SherpaOnnxOfflineRecognizer {
    _private: [u8; 0],
}

#[repr(C)]
struct SherpaOnnxOfflineStream {
    _private: [u8; 0],
}

type FnCreateRecognizer =
    unsafe extern "C" fn(*const SherpaOnnxOfflineRecognizerConfig) -> *const SherpaOnnxOfflineRecognizer;
type FnDestroyRecognizer = unsafe extern "C" fn(*const SherpaOnnxOfflineRecognizer);
type FnCreateStream =
    unsafe extern "C" fn(*const SherpaOnnxOfflineRecognizer) -> *const SherpaOnnxOfflineStream;
type FnDestroyStream = unsafe extern "C" fn(*const SherpaOnnxOfflineStream);
type FnAcceptWaveform =
    unsafe extern "C" fn(*const SherpaOnnxOfflineStream, i32, *const c_float, c_int);
type FnDecodeStream =
    unsafe extern "C" fn(*const SherpaOnnxOfflineRecognizer, *const SherpaOnnxOfflineStream);
type FnGetResult =
    unsafe extern "C" fn(*const SherpaOnnxOfflineStream) -> *const SherpaOnnxOfflineRecognizerResult;
type FnDestroyResult = unsafe extern "C" fn(*const SherpaOnnxOfflineRecognizerResult);

pub struct SherpaRuntime {
    _lib: Library,
    create_recognizer: FnCreateRecognizer,
    destroy_recognizer: FnDestroyRecognizer,
    create_stream: FnCreateStream,
    destroy_stream: FnDestroyStream,
    accept_waveform: FnAcceptWaveform,
    decode_stream: FnDecodeStream,
    get_result: FnGetResult,
    destroy_result: FnDestroyResult,
}

// Safety: sherpa-onnx C-API functions are thread-safe to resolve once and call under a recognizer mutex.
unsafe impl Send for SherpaRuntime {}
unsafe impl Sync for SherpaRuntime {}

impl SherpaRuntime {
    pub fn load() -> Result<Self> {
        let dll_path = resolve_dll_path()?;
        unsafe {
            let lib = Library::new(&dll_path)
                .with_context(|| format!("Failed to load {}", dll_path.display()))?;
            let create_recognizer: Symbol<FnCreateRecognizer> =
                lib.get(b"SherpaOnnxCreateOfflineRecognizer\0")?;
            let destroy_recognizer: Symbol<FnDestroyRecognizer> =
                lib.get(b"SherpaOnnxDestroyOfflineRecognizer\0")?;
            let create_stream: Symbol<FnCreateStream> =
                lib.get(b"SherpaOnnxCreateOfflineStream\0")?;
            let destroy_stream: Symbol<FnDestroyStream> =
                lib.get(b"SherpaOnnxDestroyOfflineStream\0")?;
            let accept_waveform: Symbol<FnAcceptWaveform> =
                lib.get(b"SherpaOnnxAcceptWaveformOffline\0")?;
            let decode_stream: Symbol<FnDecodeStream> =
                lib.get(b"SherpaOnnxDecodeOfflineStream\0")?;
            let get_result: Symbol<FnGetResult> =
                lib.get(b"SherpaOnnxGetOfflineStreamResult\0")?;
            let destroy_result: Symbol<FnDestroyResult> =
                lib.get(b"SherpaOnnxDestroyOfflineRecognizerResult\0")?;

            Ok(Self {
                create_recognizer: *create_recognizer,
                destroy_recognizer: *destroy_recognizer,
                create_stream: *create_stream,
                destroy_stream: *destroy_stream,
                accept_waveform: *accept_waveform,
                decode_stream: *decode_stream,
                get_result: *get_result,
                destroy_result: *destroy_result,
                _lib: lib,
            })
        }
    }
}

pub struct RecognizerHandle {
    runtime: std::sync::Arc<SherpaRuntime>,
    ptr: *const SherpaOnnxOfflineRecognizer,
    pub model_id: String,
}

unsafe impl Send for RecognizerHandle {}

impl Drop for RecognizerHandle {
    fn drop(&mut self) {
        if !self.ptr.is_null() {
            unsafe { (self.runtime.destroy_recognizer)(self.ptr) };
            self.ptr = ptr::null();
        }
    }
}

impl RecognizerHandle {
    pub fn load(runtime: std::sync::Arc<SherpaRuntime>, spec: &ModelSpec, dir: &Path) -> Result<Self> {
        let mut owned_strings: Vec<CString> = Vec::new();
        let mut cstr = |s: &str| -> Result<*const c_char> {
            let cs = CString::new(s)?;
            let p = cs.as_ptr();
            owned_strings.push(cs);
            Ok(p)
        };

        let mut cfg: SherpaOnnxOfflineRecognizerConfig = unsafe { std::mem::zeroed() };
        cfg.feat_config.sample_rate = 16000;
        cfg.feat_config.feature_dim = 80;

        let threads = std::thread::available_parallelism()
            .map(|n| (n.get() / 2).clamp(2, 6) as i32)
            .unwrap_or(4);
        cfg.model_config.num_threads = threads;
        cfg.model_config.debug = 0;
        cfg.model_config.provider = cstr("cpu")?;
        cfg.decoding_method = cstr("greedy_search")?;
        cfg.max_active_paths = 4;

        let tokens_path = find_file(dir, "tokens", ".txt")
            .with_context(|| format!("Missing tokens.txt in {}", dir.display()))?;
        cfg.model_config.tokens = cstr(&tokens_path)?;

        match spec.family {
            ModelFamily::ParakeetTdt => {
                let enc = find_file(dir, "encoder", ".onnx")?;
                let dec = find_file(dir, "decoder", ".onnx")?;
                let join = find_file(dir, "joiner", ".onnx")?;
                cfg.model_config.transducer.encoder = cstr(&enc)?;
                cfg.model_config.transducer.decoder = cstr(&dec)?;
                cfg.model_config.transducer.joiner = cstr(&join)?;
                cfg.model_config.model_type = cstr("nemo_transducer")?;
            }
            ModelFamily::Moonshine => {
                let pre = find_file(dir, "preprocess", ".onnx")?;
                let enc = find_file(dir, "encode", ".onnx")?;
                let uncached = find_file(dir, "uncached_decode", ".onnx")?;
                let cached = find_file(dir, "cached_decode", ".onnx")?;
                cfg.model_config.moonshine.preprocessor = cstr(&pre)?;
                cfg.model_config.moonshine.encoder = cstr(&enc)?;
                cfg.model_config.moonshine.uncached_decoder = cstr(&uncached)?;
                cfg.model_config.moonshine.cached_decoder = cstr(&cached)?;
            }
            ModelFamily::Whisper => {
                let enc = find_file(dir, "encoder", ".onnx")?;
                let dec = find_file(dir, "decoder", ".onnx")?;
                cfg.model_config.whisper.encoder = cstr(&enc)?;
                cfg.model_config.whisper.decoder = cstr(&dec)?;
                cfg.model_config.whisper.language = cstr("")?; // auto-detect language
                cfg.model_config.whisper.task = cstr("transcribe")?;
            }
        }

        let ptr = unsafe { (runtime.create_recognizer)(&cfg) };
        if ptr.is_null() {
            bail!("sherpa-onnx failed to initialize model '{}' from {}", spec.id, dir.display());
        }

        Ok(Self {
            runtime,
            ptr,
            model_id: spec.id.to_string(),
        })
    }

    pub fn transcribe(&self, sample_rate: i32, samples: &[f32]) -> Result<String> {
        if samples.is_empty() {
            return Ok(String::new());
        }
        unsafe {
            let stream = (self.runtime.create_stream)(self.ptr);
            if stream.is_null() {
                bail!("Failed to create sherpa-onnx offline stream");
            }
            (self.runtime.accept_waveform)(stream, sample_rate, samples.as_ptr(), samples.len() as c_int);
            (self.runtime.decode_stream)(self.ptr, stream);
            let res = (self.runtime.get_result)(stream);
            let text = if !res.is_null() && !(*res).text.is_null() {
                CStr::from_ptr((*res).text).to_string_lossy().trim().to_string()
            } else {
                String::new()
            };
            if !res.is_null() {
                (self.runtime.destroy_result)(res);
            }
            (self.runtime.destroy_stream)(stream);
            Ok(text)
        }
    }
}

fn find_file(dir: &Path, needle: &str, suffix: &str) -> Result<String> {
    let mut matches: Vec<PathBuf> = fs::read_dir(dir)
        .with_context(|| format!("Cannot read model directory {}", dir.display()))?
        .flatten()
        .map(|e| e.path())
        .filter(|p| {
            let name = p
                .file_name()
                .map(|n| n.to_string_lossy().to_ascii_lowercase())
                .unwrap_or_default();
            name.contains(needle) && name.ends_with(suffix)
        })
        .collect();

    // Prefer quantized .int8.onnx if both fp32 and int8 exist
    matches.sort_by_key(|p| {
        let name = p.file_name().unwrap_or_default().to_string_lossy().to_ascii_lowercase();
        if name.contains(".int8.") { 0 } else { 1 }
    });

    let found = matches
        .into_iter()
        .next()
        .with_context(|| format!("No file matching '*{needle}*{suffix}' in {}", dir.display()))?;
    Ok(found.to_string_lossy().to_string())
}

fn resolve_dll_path() -> Result<PathBuf> {
    let exe_dir = std::env::current_exe()
        .ok()
        .and_then(|p| p.parent().map(|d| d.to_path_buf()))
        .unwrap_or_else(|| PathBuf::from("."));

    let candidates = [
        exe_dir.join("sherpa-onnx-c-api.dll"),
        exe_dir.join("runtime").join("lib").join("sherpa-onnx-c-api.dll"),
        PathBuf::from("runtime").join("lib").join("sherpa-onnx-c-api.dll"),
        PathBuf::from("sherpa-onnx-c-api.dll"),
    ];

    for c in candidates {
        if c.is_file() {
            return Ok(c);
        }
    }
    bail!(
        "Could not locate sherpa-onnx-c-api.dll next to safetyper-voice.exe or in runtime/lib/"
    )
}
