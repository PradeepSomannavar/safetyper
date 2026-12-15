use anyhow::{bail, Context, Result};

pub struct DecodedAudio {
    pub sample_rate: i32,
    pub samples: Vec<f32>,
}

/// Decodes a standard RIFF WAV buffer (16-bit PCM or 32-bit IEEE float, mono or stereo)
/// into normalized mono f32 samples in [-1.0, 1.0].
pub fn decode_wav(bytes: &[u8]) -> Result<DecodedAudio> {
    if bytes.len() < 44 || &bytes[0..4] != b"RIFF" || &bytes[8..12] != b"WAVE" {
        bail!("Unsupported audio format: expected RIFF/WAVE");
    }

    let mut pos = 12usize;
    let mut audio_format: u16 = 0;
    let mut channels: u16 = 0;
    let mut sample_rate: u32 = 0;
    let mut bits_per_sample: u16 = 0;
    let mut data_slice: Option<&[u8]> = None;

    while pos + 8 <= bytes.len() {
        let chunk_id = &bytes[pos..pos + 4];
        let chunk_size = u32::from_le_bytes(bytes[pos + 4..pos + 8].try_into()?) as usize;
        let data_start = pos + 8;
        let data_end = data_start.saturating_add(chunk_size).min(bytes.len());

        if chunk_id == b"fmt " && data_end - data_start >= 16 {
            audio_format = u16::from_le_bytes(bytes[data_start..data_start + 2].try_into()?);
            channels = u16::from_le_bytes(bytes[data_start + 2..data_start + 4].try_into()?);
            sample_rate = u32::from_le_bytes(bytes[data_start + 4..data_start + 8].try_into()?);
            bits_per_sample =
                u16::from_le_bytes(bytes[data_start + 14..data_start + 16].try_into()?);
        } else if chunk_id == b"data" {
            data_slice = Some(&bytes[data_start..data_end]);
            break;
        }

        // WAV chunks are word-aligned
        pos = data_start + chunk_size + (chunk_size % 2);
    }

    let raw = data_slice.context("WAV file missing data chunk")?;
    if channels == 0 || sample_rate == 0 {
        bail!("Invalid WAV header (channels={channels}, sample_rate={sample_rate})");
    }

    let ch = channels as usize;
    let mut mono = Vec::new();

    match (audio_format, bits_per_sample) {
        (1, 16) => {
            let frame_bytes = 2 * ch;
            mono.reserve(raw.len() / frame_bytes);
            for frame in raw.chunks_exact(frame_bytes) {
                let mut acc = 0.0f32;
                for c in 0..ch {
                    let s = i16::from_le_bytes([frame[c * 2], frame[c * 2 + 1]]);
                    acc += (s as f32) / 32768.0;
                }
                mono.push(acc / ch as f32);
            }
        }
        (3, 32) => {
            let frame_bytes = 4 * ch;
            mono.reserve(raw.len() / frame_bytes);
            for frame in raw.chunks_exact(frame_bytes) {
                let mut acc = 0.0f32;
                for c in 0..ch {
                    let s = f32::from_le_bytes([
                        frame[c * 4],
                        frame[c * 4 + 1],
                        frame[c * 4 + 2],
                        frame[c * 4 + 3],
                    ]);
                    acc += s;
                }
                mono.push(acc / ch as f32);
            }
        }
        _ => bail!("Unsupported WAV encoding (format={audio_format}, bits={bits_per_sample})"),
    }

    Ok(DecodedAudio {
        sample_rate: sample_rate as i32,
        samples: mono,
    })
}

/// Fast energy-based VAD silence trimmer: trims leading and trailing silence while preserving
/// 160ms of speech padding so the first/last phonemes are never clipped.
pub fn trim_silence(samples: &[f32], sample_rate: i32) -> Vec<f32> {
    if samples.is_empty() || sample_rate <= 0 {
        return Vec::new();
    }

    let frame_len = ((sample_rate as usize) / 50).max(160); // 20ms frames
    let threshold = 0.008f32; // conservative RMS floor for laptop mics

    let mut first_active: Option<usize> = None;
    let mut last_active: usize = 0;

    for (idx, chunk) in samples.chunks(frame_len).enumerate() {
        let mut sum_sq = 0.0f32;
        for &s in chunk {
            sum_sq += s * s;
        }
        let rms = (sum_sq / chunk.len() as f32).sqrt();
        if rms >= threshold {
            if first_active.is_none() {
                first_active = Some(idx * frame_len);
            }
            last_active = ((idx + 1) * frame_len).min(samples.len());
        }
    }

    let Some(start) = first_active else {
        // Entire clip is near-silent
        return Vec::new();
    };

    let pad = ((sample_rate as usize) * 160) / 1000;
    let trimmed_start = start.saturating_sub(pad);
    let trimmed_end = (last_active + pad).min(samples.len());
    samples[trimmed_start..trimmed_end].to_vec()
}
