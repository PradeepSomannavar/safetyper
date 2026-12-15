package com.safetyper.android

import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.RectF
import android.view.View
import kotlin.math.abs
import kotlin.math.sin

class VoiceWaveformView(context: Context) : View(context) {
    private val barCount = 9
    private val barHeights = FloatArray(barCount) { 0.2f }
    private var targetLevel = 0.2f
    private var smoothedLevel = 0.2f
    private var phase = 0.0
    private var active = false
    private var loadingMode = false

    private val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        style = Paint.Style.FILL
    }
    private val rect = RectF()

    private val ticker = object : Runnable {
        override fun run() {
            if (!active) return
            phase += if (loadingMode) 0.30 else 0.24
            smoothedLevel += (targetLevel - smoothedLevel) * 0.32f
            targetLevel *= 0.86f
            for (i in 0 until barCount) {
                val center = 1f - abs(i - (barCount - 1) / 2f) / ((barCount + 1) / 2f)
                val desired = if (!loadingMode) {
                    val wave = (0.5 + 0.5 * sin(phase + i * 0.78)).toFloat()
                    val idle = 0.16f + 0.14f * wave * center
                    val energy = smoothedLevel * (0.45f + 0.55f * wave) * (0.45f + 0.55f * center)
                    (idle + energy * 1.15f).coerceIn(0.14f, 1f)
                } else {
                    val sweep = (0.5 + 0.5 * sin(phase * 1.35 - i * 0.65)).toFloat()
                    0.18f + 0.52f * sweep * center
                }
                barHeights[i] += (desired - barHeights[i]) * 0.36f
            }
            invalidate()
            postDelayed(this, 28L)
        }
    }

    fun startListening() {
        active = true
        loadingMode = false
        removeCallbacks(ticker)
        post(ticker)
    }

    fun startLoading() {
        active = true
        loadingMode = true
        removeCallbacks(ticker)
        post(ticker)
    }

    fun updateLevel(level: Float) {
        targetLevel = level.coerceIn(0f, 1f)
    }

    fun stop() {
        active = false
        removeCallbacks(ticker)
    }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val dp = resources.displayMetrics.density
        val barW = 3f * dp
        val gap = 3.5f * dp
        val totalW = barCount * barW + (barCount - 1) * gap
        val startX = (width - totalW) / 2f
        val maxH = height * 0.72f
        val midY = height / 2f

        for (i in 0 until barCount) {
            val h = maxOf(4f * dp, barHeights[i] * maxH)
            val x = startX + i * (barW + gap)
            val alpha = (115 + barHeights[i] * 140).toInt().coerceIn(115, 255)
            paint.color = Color.argb(alpha, 255, 255, 255)
            rect.set(x, midY - h / 2f, x + barW, midY + h / 2f)
            canvas.drawRoundRect(rect, barW / 2f, barW / 2f, paint)
        }
    }
}
