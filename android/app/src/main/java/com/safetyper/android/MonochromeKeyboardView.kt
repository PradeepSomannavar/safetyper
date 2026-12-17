package com.safetyper.android

import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.RectF
import android.graphics.Typeface
import android.view.HapticFeedbackConstants
import android.view.MotionEvent
import android.view.View
import kotlin.math.abs

class MonochromeKeyboardView(
    context: Context,
    private val prefs: SecurePrefs,
    private val onText: (String) -> Unit,
    private val onBackspace: () -> Unit,
    private val onDoubleSpacePeriod: () -> Unit,
    private val onCursorMove: (Int) -> Unit,
    private val onEnter: () -> Unit,
    private val onSwitchIme: () -> Unit
) : View(context) {

    private data class Key(
        val label: String,
        val code: String,
        val weight: Float = 1f,
        val special: Boolean = false,
        val hint: String? = null,
        val longPressText: String? = null
    )

    private var symbolsMode = false
    private var shifted = true
    private var capsLock = false
    private var lastShiftTap = 0L
    private var lastSpaceTap = 0L
    private var pressedKey: Pair<Int, Int>? = null
    private var repeatingBackspace = false
    private var longPressTriggered = false
    private var spaceScrubbing = false
    private var lastScrubX = 0f

    private val bgColor = Color.parseColor("#07080A")
    private val keyShadowFill = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#020203") }
    private val keyFill = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#171A21") }
    private val specialFill = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#101218") }
    private val activeFill = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#2B303D") }
    private val scrubFill = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#252A36") }
    private val enterFill = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#F7F8F8") }
    private val popupShadow = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.argb(170, 0, 0, 0) }
    private val popupFill = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#F7F8F8") }

    private val keyBorder = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.parseColor("#272B36")
        style = Paint.Style.STROKE
        strokeWidth = 0.9f * resources.displayMetrics.density
    }
    private val topSheen = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.argb(26, 255, 255, 255)
        strokeWidth = 1f * resources.displayMetrics.density
    }
    private val textPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.parseColor("#F7F8F8")
        textAlign = Paint.Align.CENTER
        typeface = Typeface.create("sans-serif-medium", Typeface.NORMAL)
    }
    private val darkTextPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.parseColor("#08090A")
        textAlign = Paint.Align.CENTER
        typeface = Typeface.create("sans-serif-medium", Typeface.BOLD)
    }
    private val subPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.parseColor("#8D93A2")
        textAlign = Paint.Align.CENTER
        typeface = Typeface.create("sans-serif", Typeface.NORMAL)
    }
    private val hintPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.parseColor("#5B6170")
        textAlign = Paint.Align.RIGHT
        typeface = Typeface.MONOSPACE
    }
    private val popupTextPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.parseColor("#08090A")
        textAlign = Paint.Align.CENTER
        typeface = Typeface.create("sans-serif-medium", Typeface.BOLD)
    }

    private val keyRect = RectF()
    private val shadowRect = RectF()
    private val popupRect = RectF()

    private val backspaceRepeater = object : Runnable {
        override fun run() {
            if (!repeatingBackspace) return
            onBackspace()
            postDelayed(this, 50L)
        }
    }

    private val longPressRunnable = Runnable {
        val hit = pressedKey ?: return@Runnable
        val rows = currentRows()
        if (hit.first < rows.size && hit.second < rows[hit.first].size) {
            val lp = rows[hit.first][hit.second].longPressText
            if (lp != null) {
                longPressTriggered = true
                if (prefs.hapticsEnabled) performHapticFeedback(HapticFeedbackConstants.LONG_PRESS)
                onText(lp)
                pressedKey = null
                invalidate()
            }
        }
    }

    fun setAutoShift(enable: Boolean) {
        if (!capsLock && shifted != enable) {
            shifted = enable
            invalidate()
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
                    Key("‹  Safetyper  ›", "SPACE", 4.4f, false),
                    Key(".", ".", 1f, true),
                    Key("↵", "ENTER", 1.8f, true)
                )
            )
        }
        val up = shifted || capsLock
        val topLetters = listOf("q", "w", "e", "r", "t", "y", "u", "i", "o", "p")
        val topDigits = listOf("1", "2", "3", "4", "5", "6", "7", "8", "9", "0")
        fun ch(s: String, hint: String? = null) = Key(
            label = if (up) s.uppercase() else s,
            code = if (up) s.uppercase() else s,
            hint = hint,
            longPressText = hint
        )
        return listOf(
            topLetters.mapIndexed { idx, s -> ch(s, topDigits[idx]) },
            listOf("a", "s", "d", "f", "g", "h", "j", "k", "l").map { ch(it) },
            listOf(Key(if (capsLock) "⇪" else "⇧", "SHIFT", 1.5f, true)) +
                listOf("z", "x", "c", "v", "b", "n", "m").map { ch(it) } +
                listOf(Key("⌫", "DEL", 1.5f, true)),
            listOf(
                Key("?123", "MODE", 1.4f, true),
                Key(",", ",", 1f, true, longPressText = "@"),
                Key(if (spaceScrubbing) "‹  Moving cursor  ›" else "‹  Safetyper  ›", "SPACE", 4.3f, false),
                Key(".", ".", 1f, true, longPressText = "?"),
                Key("↵", "ENTER", 1.8f, true)
            )
        )
    }

    override fun onMeasure(widthMeasureSpec: Int, heightMeasureSpec: Int) {
        val w = MeasureSpec.getSize(widthMeasureSpec)
        val h = (234 * resources.displayMetrics.density).toInt()
        setMeasuredDimension(w, h)
    }

    override fun onDraw(canvas: Canvas) {
        canvas.drawColor(bgColor)
        val dp = resources.displayMetrics.density
        val rows = currentRows()
        val padH = 5f * dp
        val padV = 7f * dp
        val gap = 5f * dp
        val rowH = (height - padV * 2 - gap * (rows.size - 1)) / rows.size
        val radius = 8.5f * dp

        textPaint.textSize = 18.5f * dp
        darkTextPaint.textSize = 18.5f * dp
        subPaint.textSize = 12f * dp
        hintPaint.textSize = 9f * dp
        popupTextPaint.textSize = 25f * dp

        var activePopupKey: Key? = null
        var activePopupRect: RectF? = null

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

                // Hardware keycap bottom depth shadow
                if (!isPressed) {
                    shadowRect.set(keyRect.left, keyRect.top + 1.8f * dp, keyRect.right, keyRect.bottom + 1.8f * dp)
                    canvas.drawRoundRect(shadowRect, radius, radius, keyShadowFill)
                }

                val fill = when {
                    key.code == "ENTER" && !isPressed -> enterFill
                    key.code == "SPACE" && spaceScrubbing -> scrubFill
                    isPressed || isActiveShift -> activeFill
                    key.special -> specialFill
                    else -> keyFill
                }
                canvas.drawRoundRect(keyRect, radius, radius, fill)

                if (key.code != "ENTER" || isPressed) {
                    canvas.drawRoundRect(keyRect, radius, radius, keyBorder)
                    if (!isPressed) {
                        canvas.drawLine(
                            keyRect.left + radius,
                            keyRect.top + 0.8f * dp,
                            keyRect.right - radius,
                            keyRect.top + 0.8f * dp,
                            topSheen
                        )
                    }
                }

                if (key.hint != null) {
                    canvas.drawText(key.hint, keyRect.right - 4.5f * dp, keyRect.top + 11f * dp, hintPaint)
                }

                val p = when {
                    key.code == "ENTER" && !isPressed -> darkTextPaint
                    key.code == "SPACE" || key.code == "MODE" -> subPaint
                    else -> textPaint
                }
                val textY = keyRect.centerY() - (p.descent() + p.ascent()) / 2f
                canvas.drawText(key.label, keyRect.centerX(), textY, p)

                if (isPressed && !key.special && key.code != "SPACE" && prefs.keyPopupEnabled) {
                    activePopupKey = key
                    activePopupRect = RectF(keyRect)
                }
                x += kw + gap
            }
        }

        // High-contrast white floating keycap preview bubble above thumb
        val popKey = activePopupKey
        val baseRect = activePopupRect
        if (popKey != null && baseRect != null) {
            val pw = baseRect.width() * 1.32f
            val ph = baseRect.height() * 1.18f
            val left = (baseRect.centerX() - pw / 2f).coerceIn(4f * dp, width - pw - 4f * dp)
            val top = (baseRect.top - ph - 8f * dp).coerceAtLeast(2f * dp)
            popupRect.set(left, top, left + pw, top + ph)

            shadowRect.set(popupRect.left, popupRect.top + 3f * dp, popupRect.right, popupRect.bottom + 4f * dp)
            canvas.drawRoundRect(shadowRect, 11f * dp, 11f * dp, popupShadow)
            canvas.drawRoundRect(popupRect, 11f * dp, 11f * dp, popupFill)
            val py = popupRect.centerY() - (popupTextPaint.descent() + popupTextPaint.ascent()) / 2f
            canvas.drawText(popKey.label, popupRect.centerX(), py, popupTextPaint)
        }
    }

    override fun onTouchEvent(event: MotionEvent): Boolean {
        val dp = resources.displayMetrics.density
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                val hit = hitTest(event.x, event.y)
                pressedKey = hit
                longPressTriggered = false
                spaceScrubbing = false
                lastScrubX = event.x
                invalidate()
                if (hit != null) {
                    if (prefs.hapticsEnabled) performHapticFeedback(HapticFeedbackConstants.KEYBOARD_TAP)
                    val key = currentRows()[hit.first][hit.second]
                    if (key.code == "DEL") {
                        onBackspace()
                        repeatingBackspace = true
                        postDelayed(backspaceRepeater, 340L)
                    } else if (key.longPressText != null) {
                        postDelayed(longPressRunnable, 380L)
                    }
                }
                return true
            }
            MotionEvent.ACTION_MOVE -> {
                val hit = pressedKey
                if (hit != null) {
                    val rows = currentRows()
                    if (hit.first < rows.size && hit.second < rows[hit.first].size &&
                        rows[hit.first][hit.second].code == "SPACE"
                    ) {
                        val dx = event.x - lastScrubX
                        val step = 14f * dp
                        if (abs(dx) >= step) {
                            spaceScrubbing = true
                            onCursorMove(if (dx > 0) 1 else -1)
                            lastScrubX = event.x
                            invalidate()
                            if (prefs.hapticsEnabled) performHapticFeedback(HapticFeedbackConstants.CLOCK_TICK)
                        }
                    }
                }
                return true
            }
            MotionEvent.ACTION_UP -> {
                val hit = pressedKey
                repeatingBackspace = false
                removeCallbacks(backspaceRepeater)
                removeCallbacks(longPressRunnable)
                pressedKey = null
                if (hit != null && !longPressTriggered && !spaceScrubbing) {
                    val rows = currentRows()
                    if (hit.first < rows.size && hit.second < rows[hit.first].size) {
                        handleKey(rows[hit.first][hit.second])
                    }
                }
                spaceScrubbing = false
                invalidate()
                return true
            }
            MotionEvent.ACTION_CANCEL -> {
                repeatingBackspace = false
                spaceScrubbing = false
                removeCallbacks(backspaceRepeater)
                removeCallbacks(longPressRunnable)
                pressedKey = null
                invalidate()
                return true
            }
        }
        return super.onTouchEvent(event)
    }

    private fun handleKey(key: Key) {
        when (key.code) {
            "DEL" -> { /* fired on ACTION_DOWN */ }
            "SPACE" -> {
                val now = System.currentTimeMillis()
                if (prefs.doubleSpacePeriod && now - lastSpaceTap < 320L) {
                    onDoubleSpacePeriod()
                    lastSpaceTap = 0L
                    if (!capsLock) shifted = true
                } else {
                    onText(" ")
                    lastSpaceTap = now
                }
            }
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
        val padH = 5f * dp
        val padV = 7f * dp
        val gap = 5f * dp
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
