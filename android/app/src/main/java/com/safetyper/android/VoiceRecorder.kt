package com.safetyper.android

import android.annotation.SuppressLint
import android.media.AudioFormat
import android.media.AudioRecord
import android.media.MediaRecorder
import java.io.ByteArrayOutputStream
import java.nio.ByteBuffer
import java.nio.ByteOrder
import kotlin.math.min
import kotlin.math.sqrt

class VoiceRecorder {
    companion object {
        const val SAMPLE_RATE = 16_000
    }

    @Volatile
    private var recording = false
    private var recordThread: Thread? = null
    private var pcmSamples = ArrayList<Short>(SAMPLE_RATE * 10)
    private val lock = Any()

    val isRecording: Boolean get() = recording

    @SuppressLint("MissingPermission")
    fun start(onLevel: (Float) -> Unit): Boolean {
        if (recording) return true
        val minBuf = AudioRecord.getMinBufferSize(
            SAMPLE_RATE,
            AudioFormat.CHANNEL_IN_MONO,
            AudioFormat.ENCODING_PCM_16BIT
        )
        if (minBuf <= 0) return false

        val recorder = AudioRecord(
            MediaRecorder.AudioSource.VOICE_RECOGNITION,
            SAMPLE_RATE,
            AudioFormat.CHANNEL_IN_MONO,
            AudioFormat.ENCODING_PCM_16BIT,
            maxOf(minBuf * 2, SAMPLE_RATE / 2)
        )
        if (recorder.state != AudioRecord.STATE_INITIALIZED) {
            recorder.release()
            return false
        }

        synchronized(lock) { pcmSamples = ArrayList(SAMPLE_RATE * 10) }
        recording = true
        recorder.startRecording()

        recordThread = Thread {
            val buf = ShortArray(1600) // 100ms chunks
            try {
                while (recording) {
                    val read = recorder.read(buf, 0, buf.size)
                    if (read > 0) {
                        var sumSq = 0.0
                        synchronized(lock) {
                            for (i in 0 until read) {
                                val s = buf[i]
                                pcmSamples.add(s)
                                val n = s / 32768.0
                                sumSq += n * n
                            }
                        }
                        val rms = min(1.0, sqrt(sumSq / read) * 4.5).toFloat()
                        onLevel(rms)
                    }
                }
            } finally {
                try { recorder.stop() } catch (_: Throwable) {}
                recorder.release()
            }
        }.apply { start() }
        return true
    }

    fun stopAndGetFloatSamples(): FloatArray {
        recording = false
        try { recordThread?.join(500) } catch (_: InterruptedException) {}
        recordThread = null

        val raw = synchronized(lock) {
            val copy = FloatArray(pcmSamples.size) { idx -> pcmSamples[idx] / 32768f }
            pcmSamples.clear()
            copy
        }
        return trimSilence(raw)
    }

    private fun trimSilence(samples: FloatArray): FloatArray {
        if (samples.isEmpty()) return FloatArray(0)
        val frameLen = SAMPLE_RATE / 50 // 20ms
        val threshold = 0.008f
        var first = -1
        var last = 0
        var i = 0
        while (i < samples.size) {
            val end = min(i + frameLen, samples.size)
            var sumSq = 0f
            for (j in i until end) sumSq += samples[j] * samples[j]
            val rms = sqrt(sumSq / (end - i))
            if (rms >= threshold) {
                if (first < 0) first = i
                last = end
            }
            i += frameLen
        }
        if (first < 0) return FloatArray(0)
        val pad = SAMPLE_RATE * 160 / 1000
        val start = maxOf(0, first - pad)
        val end = min(samples.size, last + pad)
        return samples.copyOfRange(start, end)
    }

    fun floatSamplesToWav(samples: FloatArray): ByteArray {
        val pcmBytes = samples.size * 2
        val out = ByteArrayOutputStream(44 + pcmBytes)
        val header = ByteBuffer.allocate(44).order(ByteOrder.LITTLE_ENDIAN).apply {
            put("RIFF".toByteArray())
            putInt(36 + pcmBytes)
            put("WAVE".toByteArray())
            put("fmt ".toByteArray())
            putInt(16)
            putShort(1)
            putShort(1)
            putInt(SAMPLE_RATE)
            putInt(SAMPLE_RATE * 2)
            putShort(2)
            putShort(16)
            put("data".toByteArray())
            putInt(pcmBytes)
        }
        out.write(header.array())
        val data = ByteBuffer.allocate(pcmBytes).order(ByteOrder.LITTLE_ENDIAN)
        for (s in samples) {
            data.putShort((s.coerceIn(-1f, 1f) * Short.MAX_VALUE).toInt().toShort())
        }
        out.write(data.array())
        return out.toByteArray()
    }
}
