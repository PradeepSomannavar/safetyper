package com.safetyper.android

import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.RectF
import android.view.HapticFeedbackConstants
import android.view.MotionEvent
import android.view.View

class MonochromeKeyboardView(
    context: Context,
    private val onText: (String) -> Unit,
    private val onBackspace: () -> Unit,
    private val onEnter: () -> Unit,
    private val onSwitchIme: () -> Unit
) : View(context) {

    private data class Key(val label: String, val code: String, val weight: Float = 1f, val special: Boolean = false)

    private var symbolsMode = false
    private var shifted = true
    private var capsLock = false
    private var lastShiftTap = 0L
    private var pressedKey: Pair<Int, Int>? = null
    private var repeatingBackspace = false

    private val bgColor = Color.parseColor("#08090A")
    private val keyFill = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#16181D") }
    private val specialFill = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#101217") }
    private val activeFill = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#2A2E38") }
    private val keyBorder = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.parseColor("#242730")
        style = Paint.Style.STROKE
        strokeWidth = 1f * resources.displayMetrics.density
    }
    private val textPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.parseColor("#F7F8F8")
        textAlign = Paint.Align.CENTER
    }
    private val subPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.parseColor("#B4B9C4")
        textAlign = Paint.Align.CENTER
    }
    private val keyRect = RectF()

    private val backspaceRepeater = object : Runnable {
        override fun run() {
            if (!repeatingBackspace) return
            onBackspace()
            postDelayed(this, 55L)
        }
    }

    private fun currentRows(): List<List<Key>> {
        if (symbolsMode) {
            return listOf(
                listOf("1", "2", "3", "4", "5", "6", "7", "8", "9", "0").map { Key(it, it) },
                listOf("@", "#", "$", "_", "&", "-", "+", "(", ")", "/").map { Key(it, it) },
                listOf(Key("ABC", "MODE", 1.5f, true)) +
                    listOf("*", "\"", "'", ":", ";", "!", "?").map { Key(it, it) } +
                    listOf(Key("⌫", "DEL", 1.5f, true)),
                listOf(
                    Key("🌐", "IME", 1.3f, true),
                    Key(",", ",", 1f, true),
                    Key("Safetyper", "SPACE", 4.4f, false),
                    Key(".", ".", 1f, true),
                    Key("↵", "ENTER", 1.8f, true)
                )
            )
        }
        val up = shifted || capsLock
        fun ch(s: String) = Key(if (up) s.uppercase() else s, if (up) s.uppercase() else s)
        return listOf(
            listOf("q", "w", "e", "r", "t", "y", "u", "i", "o", "p").map(::ch),
            listOf("a", "s", "d", "f", "g", "h", "j", "k", "l").map(::ch),
            listOf(Key(if (capsLock) "⇪" else if (shifted) "⇧" else "⇧", "SHIFT", 1.5f, true)) +
                listOf("z", "x", "c", "v", "b", "n", "m").map(::ch) +
                listOf(Key("⌫", "DEL", 1.5f, true)),
            listOf(
                Key("?123", "MODE", 1.4f, true),
                Key(",", ",", 1f, true),
                Key("Safetyper", "SPACE", 4.3f, false),
                Key(".", ".", 1f, true),
                Key("↵", "ENTER", 1.8f, true)
            )
        )
    }

    override fun onMeasure(widthMeasureSpec: Int, heightMeasureSpec: Int) {
        val w = MeasureSpec.getSize(widthMeasureSpec)
        val h = (218 * resources.displayMetrics.density).toInt()
        setMeasuredDimension(w, h)
    }

    override fun onDraw(canvas: Canvas) {
        canvas.drawColor(bgColor)
        val dp = resources.displayMetrics.density
        val rows = currentRows()
        val padH = 4f * dp
        val padV = 5f * dp
        val gap = 4.5f * dp
        val rowH = (height - padV * 2 - gap * (rows.size - 1)) / rows.size
        val radius = 7f * dp

        textPaint.textSize = 18f * dp
        subPaint.textSize = 13.5f * dp

        rows.forEachIndexed { rIdx, row ->
            val totalWeight = row.sumOf { it.weight.toDouble() }.toFloat()
            val rowPad = if (rIdx == 1 && !symbolsMode) width * 0.045f else padH
            val availW = width - rowPad * 2 - gap * (row.size - 1)
            var x = rowPad
            val top = padV + rIdx * (rowH + gap)

            row.forEachIndexed { cIdx, key ->
                val kw = availW * (key.weight / totalWeight)
                keyRect.set(x, top, x + kw, top + rowH)
                val isPressed = pressedKey == (rIdx to cIdx)
                val isActiveShift = key.code == "SHIFT" && (shifted || capsLock)
                val fill = when {
                    isPressed || isActiveShift -> activeFill
                    key.special -> specialFill
                    else -> keyFill
                }
                canvas.drawRoundRect(keyRect, radius, radius, fill)
                canvas.drawRoundRect(keyRect, radius, radius, keyBorder)

                val p = if (key.code == "SPACE" || key.code == "MODE") subPaint else textPaint
                val textY = keyRect.centerY() - (p.descent() + p.ascent()) / 2f
                canvas.drawText(key.label, keyRect.centerX(), textY, p)
                x += kw + gap
            }
        }
    }

    override fun onTouchEvent(event: MotionEvent): Boolean {
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                val hit = hitTest(event.x, event.y)
                pressedKey = hit
                invalidate()
                if (hit != null) {
                    performHapticFeedback(HapticFeedbackConstants.KEYBOARD_TAP)
                    val key = currentRows()[hit.first][hit.second]
                    if (key.code == "DEL") {
                        onBackspace()
                        repeatingBackspace = true
                        postDelayed(backspaceRepeater, 360L)
                    }
                }
                return true
            }
            MotionEvent.ACTION_UP -> {
                val hit = pressedKey
                repeatingBackspace = false
                removeCallbacks(backspaceRepeater)
                pressedKey = null
                if (hit != null) {
                    val rows = currentRows()
                    if (hit.first < rows.size && hit.second < rows[hit.first].size) {
                        handleKey(rows[hit.first][hit.second])
                    }
                }
                invalidate()
                return true
            }
            MotionEvent.ACTION_CANCEL -> {
                repeatingBackspace = false
                removeCallbacks(backspaceRepeater)
                pressedKey = null
                invalidate()
                return true
            }
        }
        return super.onTouchEvent(event)
    }

    private fun handleKey(key: Key) {
        when (key.code) {
            "DEL" -> { /* already fired on ACTION_DOWN */ }
            "SPACE" -> onText(" ")
            "ENTER" -> {
                onEnter()
                if (!capsLock) shifted = true
            }
            "MODE" -> symbolsMode = !symbolsMode
            "IME" -> onSwitchIme()
            "SHIFT" -> {
                val now = System.currentTimeMillis()
                if (now - lastShiftTap < 320L) {
                    capsLock = !capsLock
                    shifted = capsLock
                } else {
                    capsLock = false
                    shifted = !shifted
                }
                lastShiftTap = now
            }
            else -> {
                onText(key.code)
                if (shifted && !capsLock) shifted = false
            }
        }
    }

    private fun hitTest(tx: Float, ty: Float): Pair<Int, Int>? {
        val dp = resources.displayMetrics.density
        val rows = currentRows()
        val padH = 4f * dp
        val padV = 5f * dp
        val gap = 4.5f * dp
        val rowH = (height - padV * 2 - gap * (rows.size - 1)) / rows.size
        val rIdx = ((ty - padV) / (rowH + gap)).toInt().coerceIn(0, rows.size - 1)
        val row = rows[rIdx]
        val totalWeight = row.sumOf { it.weight.toDouble() }.toFloat()
        val rowPad = if (rIdx == 1 && !symbolsMode) width * 0.045f else padH
        val availW = width - rowPad * 2 - gap * (row.size - 1)
        var x = rowPad
        row.forEachIndexed { cIdx, key ->
            val kw = availW * (key.weight / totalWeight)
            if (tx >= x - gap / 2f && tx <= x + kw + gap / 2f) {
                return rIdx to cIdx
            }
            x += kw + gap
        }
        return null
    }
}
