package com.safetyper.android

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.inputmethodservice.InputMethodService
import android.os.Bundle
import android.speech.RecognitionListener
import android.speech.RecognizerIntent
import android.speech.SpeechRecognizer
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.view.inputmethod.EditorInfo
import android.view.inputmethod.ExtractedTextRequest
import android.view.inputmethod.InputMethodManager
import android.widget.HorizontalScrollView
import android.widget.LinearLayout
import android.widget.TextView
import androidx.core.content.ContextCompat
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch

class SafetyperInputMethodService : InputMethodService() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
    private lateinit var prefs: SecurePrefs
    private lateinit var client: RewriteClient
    private val recorder = VoiceRecorder()

    private var keyboardView: MonochromeKeyboardView? = null
    private var statusText: TextView? = null
    private var toneBtn: TextView? = null
    private var undoBtn: TextView? = null
    private var micBtn: TextView? = null
    private var waveformView: VoiceWaveformView? = null

    // Inline Quick-Draft bar (typed right on the Safetyper keyboard!)
    private var quickDraftBar: LinearLayout? = null
    private var quickDraftDisplay: TextView? = null
    private var quickDraftBuffer = StringBuilder()
    private var quickDraftActive = false

    private var lastBeforeRewrite: String? = null
    private var speechRecognizer: SpeechRecognizer? = null
    private var listeningWithAndroidStt = false

    override fun onCreate() {
        super.onCreate()
        prefs = SecurePrefs(this)
        client = RewriteClient(prefs)
    }

    override fun onStartInputView(info: EditorInfo?, restarting: Boolean) {
        super.onStartInputView(info, restarting)
        syncAutoShift()
    }

    override fun onCreateInputView(): View {
        val dp = resources.displayMetrics.density
        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(Color.parseColor("#08090A"))
        }

        // Top bar: Horizontally scrollable AI actions + pinned right Mic & Waveform
        val topBar = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding((8 * dp).toInt(), (7 * dp).toInt(), (8 * dp).toInt(), (5 * dp).toInt())
            setBackgroundColor(Color.parseColor("#0D0F13"))
        }

        val actionScroll = HorizontalScrollView(this).apply {
            isHorizontalScrollBarEnabled = false
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        val actionStrip = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
        }

        val rewriteBtn = makePillButton("Rewrite", primary = true) { runAction("rewrite") }
        undoBtn = makePillButton("Undo") { undoLastRewrite() }.apply { visibility = View.GONE }
        val emailBtn = makePillButton("Email") { runAction("email") }
        val promptBtn = makePillButton("Prompt") { runAction("prompt") }
        val draftBtn = makePillButton("Quick Draft") { toggleQuickDraftBar() }
        toneBtn = makePillButton("Tone: ${prefs.tone.label}") {
            prefs.tone = prefs.tone.next()
            toneBtn?.text = "Tone: ${prefs.tone.label}"
            showStatus("Tone switched to ${prefs.tone.label}")
        }

        actionStrip.addView(rewriteBtn)
        actionStrip.addView(undoBtn)
        actionStrip.addView(emailBtn)
        actionStrip.addView(promptBtn)
        actionStrip.addView(draftBtn)
        actionStrip.addView(toneBtn)
        actionScroll.addView(actionStrip)
        topBar.addView(actionScroll)

        waveformView = VoiceWaveformView(this).apply {
            layoutParams = LinearLayout.LayoutParams((62 * dp).toInt(), (28 * dp).toInt()).apply {
                marginStart = (6 * dp).toInt()
                marginEnd = (4 * dp).toInt()
            }
            visibility = View.GONE
        }
        micBtn = makePillButton("Mic") { toggleVoiceDictation() }.apply {
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { marginStart = (6 * dp).toInt() }
        }
        topBar.addView(waveformView)
        topBar.addView(micBtn)

        // Inline Quick-Draft Bar (hidden until "Quick Draft" is tapped)
        quickDraftBar = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding((10 * dp).toInt(), (6 * dp).toInt(), (10 * dp).toInt(), (6 * dp).toInt())
            setBackgroundColor(Color.parseColor("#12151C"))
            visibility = View.GONE

            quickDraftDisplay = TextView(this@SafetyperInputMethodService).apply {
                text = "Type what to write (e.g. reply politely to Rahul)..."
                setTextColor(Color.parseColor("#B6BCC8"))
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 12.5f)
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            }
            addView(quickDraftDisplay)
            addView(makePillButton("Generate", primary = true) { submitQuickDraft() })
            addView(makePillButton("✕") { closeQuickDraftBar() })
        }

        statusText = TextView(this).apply {
            setTextColor(Color.parseColor("#9EA3AE"))
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 11.5f)
            setPadding((12 * dp).toInt(), (2 * dp).toInt(), (12 * dp).toInt(), (4 * dp).toInt())
            visibility = View.GONE
        }

        keyboardView = MonochromeKeyboardView(
            context = this,
            prefs = prefs,
            onText = { txt ->
                if (quickDraftActive) {
                    quickDraftBuffer.append(txt)
                    updateQuickDraftDisplay()
                } else {
                    currentInputConnection?.commitText(txt, 1)
                    syncAutoShift()
                }
            },
            onBackspace = {
                if (quickDraftActive) {
                    if (quickDraftBuffer.isNotEmpty()) {
                        quickDraftBuffer.deleteCharAt(quickDraftBuffer.length - 1)
                        updateQuickDraftDisplay()
                    }
                } else {
                    currentInputConnection?.deleteSurroundingText(1, 0)
                    syncAutoShift()
                }
            },
            onDoubleSpacePeriod = {
                if (quickDraftActive) {
                    if (quickDraftBuffer.endsWith(" ")) {
                        quickDraftBuffer.setCharAt(quickDraftBuffer.length - 1, '.')
                        quickDraftBuffer.append(' ')
                        updateQuickDraftDisplay()
                    }
                } else {
                    val ic = currentInputConnection ?: return@MonochromeKeyboardView
                    val before = ic.getTextBeforeCursor(2, 0)?.toString().orEmpty()
                    if (before.endsWith(" ") && !before.endsWith(". ") && before.trim().isNotEmpty()) {
                        ic.deleteSurroundingText(1, 0)
                        ic.commitText(". ", 1)
                    } else {
                        ic.commitText(" ", 1)
                    }
                    syncAutoShift()
                }
            },
            onCursorMove = { delta ->
                if (!quickDraftActive) {
                    val ic = currentInputConnection ?: return@MonochromeKeyboardView
                    val ext = ic.getExtractedText(ExtractedTextRequest(), 0)
                    if (ext != null) {
                        val pos = (ext.selectionStart + delta).coerceIn(0, ext.text.length)
                        ic.setSelection(pos, pos)
                    }
                }
            },
            onEnter = {
                if (quickDraftActive) {
                    submitQuickDraft()
                } else {
                    currentInputConnection?.commitText("\n", 1)
                    syncAutoShift()
                }
            },
            onSwitchIme = {
                val imm = getSystemService(INPUT_METHOD_SERVICE) as InputMethodManager
                imm.showInputMethodPicker()
            }
        )

        root.addView(topBar)
        root.addView(quickDraftBar)
        root.addView(statusText)
        root.addView(keyboardView)
        return root
    }

    private fun syncAutoShift() {
        val before = currentInputConnection?.getTextBeforeCursor(3, 0)?.toString().orEmpty()
        val shouldShift = before.isEmpty() ||
            before.endsWith("\n") ||
            before.endsWith(". ") ||
            before.endsWith("? ") ||
            before.endsWith("! ")
        keyboardView?.setAutoShift(shouldShift)
    }

    private fun toggleQuickDraftBar() {
        if (quickDraftActive) {
            closeQuickDraftBar()
        } else {
            quickDraftActive = true
            quickDraftBuffer.clear()
            updateQuickDraftDisplay()
            quickDraftBar?.visibility = View.VISIBLE
            showStatus("Quick Draft: type your instruction and tap Generate")
        }
    }

    private fun closeQuickDraftBar() {
        quickDraftActive = false
        quickDraftBuffer.clear()
        quickDraftBar?.visibility = View.GONE
    }

    private fun updateQuickDraftDisplay() {
        val text = quickDraftBuffer.toString()
        quickDraftDisplay?.text = if (text.isEmpty()) {
            "Type what to write (e.g. reply politely to Rahul)..."
        } else {
            text
        }
        quickDraftDisplay?.setTextColor(if (text.isEmpty()) Color.parseColor("#7D8391") else Color.WHITE)
    }

    private fun submitQuickDraft() {
        val instruction = quickDraftBuffer.toString().trim()
        if (instruction.isEmpty()) {
            closeQuickDraftBar()
            return
        }
        closeQuickDraftBar()
        val existing = readFullField().trim()
        showStatus("Drafting via ${prefs.provider.name}...")
        val t0 = System.currentTimeMillis()
        scope.launch {
            client.quickDraft(instruction, existing, prefs.tone)
                .onSuccess { generated ->
                    lastBeforeRewrite = existing
                    undoBtn?.visibility = View.VISIBLE
                    replaceFullField(generated)
                    showStatus("Draft inserted (${System.currentTimeMillis() - t0} ms) ✓")
                }
                .onFailure { err -> showStatus(err.message ?: "Quick Draft failed") }
        }
    }

    private fun makePillButton(label: String, primary: Boolean = false, onClick: () -> Unit): TextView {
        val dp = resources.displayMetrics.density
        return TextView(this).apply {
            text = label
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 12f)
            setTypeface(null, if (primary) Typeface.BOLD else Typeface.NORMAL)
            setTextColor(if (primary) Color.parseColor("#08090A") else Color.parseColor("#F7F8F8"))
            setPadding((12 * dp).toInt(), (6 * dp).toInt(), (12 * dp).toInt(), (6 * dp).toInt())
            background = GradientDrawable().apply {
                cornerRadius = 15f * dp
                setColor(if (primary) Color.WHITE else Color.parseColor("#181B22"))
                setStroke((1 * dp).toInt(), if (primary) Color.WHITE else Color.parseColor("#2B2F3B"))
            }
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply {
                marginEnd = (6 * dp).toInt()
            }
            setOnClickListener {
                animate().alpha(0.65f).setDuration(55L).withEndAction {
                    animate().alpha(1f).setDuration(90L).start()
                }.start()
                onClick()
            }
        }
    }

    private fun readFullField(): String {
        val ic = currentInputConnection ?: return ""
        val extracted = ic.getExtractedText(ExtractedTextRequest(), 0)
        if (extracted?.text != null) return extracted.text.toString()
        val before = ic.getTextBeforeCursor(4000, 0)?.toString().orEmpty()
        val after = ic.getTextAfterCursor(4000, 0)?.toString().orEmpty()
        return before + after
    }

    private fun replaceFullField(newText: String) {
        val ic = currentInputConnection ?: return
        ic.beginBatchEdit()
        val extracted = ic.getExtractedText(ExtractedTextRequest(), 0)
        if (extracted?.text != null) {
            ic.setSelection(0, extracted.text.length)
            ic.commitText(newText, 1)
        } else {
            val before = ic.getTextBeforeCursor(4000, 0)?.length ?: 0
            val after = ic.getTextAfterCursor(4000, 0)?.length ?: 0
            ic.deleteSurroundingText(before, after)
            ic.commitText(newText, 1)
        }
        ic.endBatchEdit()
        syncAutoShift()
    }

    private fun runAction(mode: String) {
        val original = readFullField().trim()
        if (original.isEmpty()) {
            showStatus("Type a rough draft first, or tap Quick Draft.")
            return
        }
        val label = when (mode) {
            "email" -> "Drafting structured email..."
            "prompt" -> "Improving AI prompt..."
            else -> "Polishing (${prefs.tone.label})..."
        }
        showStatus(label)
        val t0 = System.currentTimeMillis()
        scope.launch {
            val res = when (mode) {
                "email" -> client.draftEmail(original)
                "prompt" -> client.improvePrompt(original)
                else -> client.rewrite(original, prefs.tone)
            }
            res.onSuccess { updated ->
                lastBeforeRewrite = original
                undoBtn?.visibility = View.VISIBLE
                replaceFullField(updated)
                val ms = System.currentTimeMillis() - t0
                showStatus("Done (${ms} ms) ✓")
            }.onFailure { err ->
                showStatus(err.message ?: "Action failed")
            }
        }
    }

    private fun undoLastRewrite() {
        val prev = lastBeforeRewrite ?: return
        replaceFullField(prev)
        lastBeforeRewrite = null
        undoBtn?.visibility = View.GONE
        showStatus("Undone")
    }

    private fun toggleVoiceDictation() {
        if (ContextCompat.checkSelfPermission(this, Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
            showStatus("Grant Microphone permission in Safetyper app first.")
            return
        }

        if (recorder.isRecording) {
            VoiceSound.playStop()
            micBtn?.text = "Mic"
            waveformView?.startLoading()
            showStatus("Transcribing...")
            val samples = recorder.stopAndGetFloatSamples()
            if (samples.isEmpty()) {
                waveformView?.stop()
                waveformView?.visibility = View.GONE
                showStatus("No speech detected")
                return
            }
            scope.launch {
                val wav = recorder.floatSamplesToWav(samples)
                val sttRes = client.transcribeViaGroqWhisper(wav)
                sttRes.onSuccess { raw ->
                    showStatus("Polishing dictation...")
                    val cleaned = client.cleanDictation(raw, prefs.tone).getOrDefault(VoiceCleaner.preclean(raw))
                    if (quickDraftActive) {
                        quickDraftBuffer.append(cleaned)
                        updateQuickDraftDisplay()
                    } else {
                        currentInputConnection?.commitText(cleaned, 1)
                    }
                    showStatus("Inserted ✓")
                }.onFailure { err ->
                    showStatus(err.message ?: "Voice transcription failed")
                }
                waveformView?.stop()
                waveformView?.visibility = View.GONE
            }
            return
        }

        if (listeningWithAndroidStt) {
            VoiceSound.playStop()
            speechRecognizer?.stopListening()
            listeningWithAndroidStt = false
            micBtn?.text = "Mic"
            waveformView?.startLoading()
            return
        }

        if (prefs.groqKey.isNotBlank()) {
            VoiceSound.playStart()
            micBtn?.text = "Stop"
            waveformView?.visibility = View.VISIBLE
            waveformView?.startListening()
            showStatus("Listening… tap Stop when done")
            recorder.start { lvl -> waveformView?.post { waveformView?.updateLevel(lvl) } }
        } else {
            startAndroidSpeechRecognizer()
        }
    }

    private fun startAndroidSpeechRecognizer() {
        if (!SpeechRecognizer.isRecognitionAvailable(this)) {
            showStatus("Add Groq key or download an ONNX voice model in Settings.")
            return
        }
        VoiceSound.playStart()
        listeningWithAndroidStt = true
        micBtn?.text = "Stop"
        waveformView?.visibility = View.VISIBLE
        waveformView?.startListening()
        showStatus("Listening…")

        speechRecognizer?.destroy()
        speechRecognizer = SpeechRecognizer.createSpeechRecognizer(this).apply {
            setRecognitionListener(object : RecognitionListener {
                override fun onReadyForSpeech(params: Bundle?) {}
                override fun onBeginningOfSpeech() {}
                override fun onRmsChanged(rmsdB: Float) {
                    val norm = ((rmsdB + 2f) / 12f).coerceIn(0f, 1f)
                    waveformView?.updateLevel(norm)
                }
                override fun onBufferReceived(buffer: ByteArray?) {}
                override fun onEndOfSpeech() {
                    listeningWithAndroidStt = false
                    micBtn?.text = "Mic"
                    waveformView?.startLoading()
                    showStatus("Polishing dictation...")
                }
                override fun onError(error: Int) {
                    listeningWithAndroidStt = false
                    micBtn?.text = "Mic"
                    waveformView?.stop()
                    waveformView?.visibility = View.GONE
                    showStatus("Voice input cancelled")
                }
                override fun onResults(results: Bundle?) {
                    val raw = results?.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION)?.firstOrNull().orEmpty()
                    if (raw.isBlank()) {
                        waveformView?.stop()
                        waveformView?.visibility = View.GONE
                        return
                    }
                    scope.launch {
                        val cleaned = client.cleanDictation(raw, prefs.tone).getOrDefault(VoiceCleaner.preclean(raw))
                        if (quickDraftActive) {
                            quickDraftBuffer.append(cleaned)
                            updateQuickDraftDisplay()
                        } else {
                            currentInputConnection?.commitText(cleaned, 1)
                        }
                        waveformView?.stop()
                        waveformView?.visibility = View.GONE
                        showStatus("Inserted ✓")
                    }
                }
                override fun onPartialResults(partialResults: Bundle?) {}
                override fun onEvent(eventType: Int, params: Bundle?) {}
            })
        }

        val intent = Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH).apply {
            putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM)
            putExtra(RecognizerIntent.EXTRA_PARTIAL_RESULTS, true)
        }
        speechRecognizer?.startListening(intent)
    }

    private val autoHideStatus = Runnable {
        statusText?.visibility = View.GONE
    }

    private fun showStatus(msg: String, persist: Boolean = false) {
        statusText?.removeCallbacks(autoHideStatus)
        statusText?.text = msg
        statusText?.visibility = View.VISIBLE
        if (!persist) {
            statusText?.postDelayed(autoHideStatus, 2600L)
        }
    }

    override fun onDestroy() {
        super.onDestroy()
        speechRecognizer?.destroy()
        scope.cancel()
    }
}
