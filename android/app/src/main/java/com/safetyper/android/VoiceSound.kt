package com.safetyper.android

import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioTrack
import java.util.Random
import kotlin.math.PI
import kotlin.math.exp
import kotlin.math.pow
import kotlin.math.sin
import kotlin.math.tanh

object VoiceSound {
    private const val SAMPLE_RATE = 44_100
    private val startPcm: ShortArray by lazy { buildStartSound() }
    private val stopPcm: ShortArray by lazy { buildStopSound() }

    fun playStart() = playAsync(startPcm)
    fun playStop() = playAsync(stopPcm)

    private fun playAsync(pcm: ShortArray) {
        Thread {
            try {
                val byteLen = pcm.size * 2
                val track = AudioTrack.Builder()
                    .setAudioAttributes(
                        AudioAttributes.Builder()
                            .setUsage(AudioAttributes.USAGE_ASSISTANCE_SONIFICATION)
                            .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION)
                            .build()
                    )
                    .setAudioFormat(
                        AudioFormat.Builder()
                            .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                            .setSampleRate(SAMPLE_RATE)
                            .setChannelMask(AudioFormat.CHANNEL_OUT_MONO)
                            .build()
                    )
                    .setBufferSizeInBytes(byteLen)
                    .setTransferMode(AudioTrack.MODE_STATIC)
                    .build()
                track.write(pcm, 0, pcm.size)
                track.play()
                Thread.sleep((pcm.size * 1000L / SAMPLE_RATE) + 40L)
                track.stop()
                track.release()
            } catch (_: Throwable) {
                // Ignore audio errors on muted/restricted devices
            }
        }.start()
    }

    private fun buildStartSound(): ShortArray {
        val mix = DoubleArray((SAMPLE_RATE * 0.25).toInt())
        addAirPuff(mix, 0.000, 0.022, 0.09, 42L)
        addPitchGlide(mix, 0.004, 0.046, 310.0, 980.0, 0.26)
        addFmCrystalPing(mix, 0.036, 0.195, 1174.66, 3.0, 1.55, 0.22)
        addFmCrystalPing(mix, 0.042, 0.165, 587.33, 2.0, 0.45, 0.16)
        addFmCrystalPing(mix, 0.062, 0.145, 1760.00, 2.0, 0.35, 0.08)
        return toPcm16(mix)
    }

    private fun buildStopSound(): ShortArray {
        val mix = DoubleArray((SAMPLE_RATE * 0.17).toInt())
        addPitchGlide(mix, 0.000, 0.050, 860.0, 270.0, 0.24)
        addFmCrystalPing(mix, 0.022, 0.115, 587.33, 2.0, 0.70, 0.17)
        addAirPuff(mix, 0.028, 0.015, 0.06, 99L)
        return toPcm16(mix)
    }

    private fun addPitchGlide(mix: DoubleArray, startSec: Double, durSec: Double, startHz: Double, endHz: Double, gain: Double) {
        val startIdx = (startSec * SAMPLE_RATE).toInt()
        val len = (durSec * SAMPLE_RATE).toInt()
        var phase = 0.0
        for (i in 0 until len) {
            if (startIdx + i >= mix.size) break
            val p = i.toDouble() / len
            val freq = startHz * (endHz / startHz).pow(p)
            phase += 2.0 * PI * freq / SAMPLE_RATE
            val env = sin(PI * p) * exp(-1.3 * p)
            val wave = sin(phase) * 0.82 + sin(phase * 2.0) * 0.18
            mix[startIdx + i] += wave * env * gain
        }
    }

    private fun addFmCrystalPing(mix: DoubleArray, startSec: Double, durSec: Double, carrierHz: Double, modRatio: Double, modIndex: Double, gain: Double) {
        val startIdx = (startSec * SAMPLE_RATE).toInt()
        val len = (durSec * SAMPLE_RATE).toInt()
        val attack = maxOf(1, (0.004 * SAMPLE_RATE).toInt())
        for (i in 0 until len) {
            if (startIdx + i >= mix.size) break
            val t = i.toDouble() / SAMPLE_RATE
            val env = if (i < attack) i.toDouble() / attack else exp(-7.0 * (t - 0.004) / durSec)
            val index = modIndex * exp(-24.0 * t)
            val mod = sin(2.0 * PI * (carrierHz * modRatio) * t) * index
            mix[startIdx + i] += sin(2.0 * PI * carrierHz * t + mod) * env * gain
        }
    }

    private fun addAirPuff(mix: DoubleArray, startSec: Double, durSec: Double, gain: Double, seed: Long) {
        val rng = Random(seed)
        val startIdx = (startSec * SAMPLE_RATE).toInt()
        val len = (durSec * SAMPLE_RATE).toInt()
        var lp = 0.0
        var prev = 0.0
        for (i in 0 until len) {
            if (startIdx + i >= mix.size) break
            val p = i.toDouble() / len
            val white = rng.nextDouble() * 2.0 - 1.0
            val hp = white - prev * 0.85
            prev = white
            lp += (hp - lp) * 0.22
            val env = sin(PI * p) * exp(-2.5 * p)
            mix[startIdx + i] += lp * env * gain
        }
    }

    private fun toPcm16(mix: DoubleArray): ShortArray {
        val out = ShortArray(mix.size)
        for (i in mix.indices) {
            val shaped = tanh(mix[i] * 1.25).coerceIn(-0.96, 0.96)
            out[i] = (shaped * Short.MAX_VALUE).toInt().toShort()
        }
        return out
    }
}
