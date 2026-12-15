package com.safetyper.android

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Color
import android.graphics.drawable.GradientDrawable
import android.inputmethodservice.InputMethodService
import android.os.Bundle
import android.speech.RecognitionListener
import android.speech.RecognizerIntent
import android.speech.SpeechRecognizer
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.view.inputmethod.ExtractedTextRequest
import android.view.inputmethod.InputMethodManager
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

    private var statusText: TextView? = null
    private var toneBtn: TextView? = null
    private var undoBtn: TextView? = null
    private var micBtn: TextView? = null
    private var waveformView: VoiceWaveformView? = null
    private var lastBeforeRewrite: String? = null
    private var speechRecognizer: SpeechRecognizer? = null
    private var listeningWithAndroidStt = false

    override fun onCreate() {
        super.onCreate()
        prefs = SecurePrefs(this)
        client = RewriteClient(prefs)
    }

    override fun onCreateInputView(): View {
        val dp = resources.displayMetrics.density
        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(Color.parseColor("#08090A"))
        }

        // Top monochrome AI toolbar
        val toolbar = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding((8 * dp).toInt(), (6 * dp).toInt(), (8 * dp).toInt(), (4 * dp).toInt())
            setBackgroundColor(Color.parseColor("#0D0F13"))
        }

        val rewriteBtn = makePillButton("Rewrite", primary = true) { runRewrite(emailMode = false) }
        val emailBtn = makePillButton("Email") { runRewrite(emailMode = true) }
        toneBtn = makePillButton(prefs.tone.label) {
            prefs.tone = prefs.tone.next()
            toneBtn?.text = prefs.tone.label
            showStatus("Tone: ${prefs.tone.label}")
        }
        undoBtn = makePillButton("Undo") { undoLastRewrite() }.apply {
            visibility = View.GONE
        }
        micBtn = makePillButton("Mic") { toggleVoiceDictation() }

        toolbar.addView(rewriteBtn)
        toolbar.addView(emailBtn)
        toolbar.addView(toneBtn)
        toolbar.addView(undoBtn)

        val spacer = View(this).apply {
            layoutParams = LinearLayout.LayoutParams(0, 1, 1f)
        }
        toolbar.addView(spacer)

        waveformView = VoiceWaveformView(this).apply {
            layoutParams = LinearLayout.LayoutParams((68 * dp).toInt(), (28 * dp).toInt()).apply {
                marginEnd = (6 * dp).toInt()
            }
            visibility = View.GONE
        }
        toolbar.addView(waveformView)
        toolbar.addView(micBtn)

        statusText = TextView(this).apply {
            setTextColor(Color.parseColor("#9EA3AE"))
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 11.5f)
            setPadding((10 * dp).toInt(), (2 * dp).toInt(), (10 * dp).toInt(), (4 * dp).toInt())
            visibility = View.GONE
        }

        val keyboard = MonochromeKeyboardView(
            context = this,
            onText = { currentInputConnection?.commitText(it, 1) },
            onBackspace = { currentInputConnection?.deleteSurroundingText(1, 0) },
            onEnter = {
                currentInputConnection?.commitText("\n", 1)
            },
            onSwitchIme = {
                val imm = getSystemService(INPUT_METHOD_SERVICE) as InputMethodManager
                imm.showInputMethodPicker()
            }
        )

        root.addView(toolbar)
        root.addView(statusText)
        root.addView(keyboard)
        return root
    }

    private fun makePillButton(label: String, primary: Boolean = false, onClick: () -> Unit): TextView {
        val dp = resources.displayMetrics.density
        return TextView(this).apply {
            text = label
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 12f)
            setTextColor(if (primary) Color.parseColor("#08090A") else Color.parseColor("#F7F8F8"))
            setPadding((11 * dp).toInt(), (6 * dp).toInt(), (11 * dp).toInt(), (6 * dp).toInt())
            background = GradientDrawable().apply {
                cornerRadius = 14f * dp
                setColor(if (primary) Color.WHITE else Color.parseColor("#181A20"))
                setStroke((1 * dp).toInt(), Color.parseColor("#2B2F3A"))
            }
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply {
                marginEnd = (6 * dp).toInt()
            }
            setOnClickListener { onClick() }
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
    }

    private fun runRewrite(emailMode: Boolean) {
        val original = readFullField().trim()
        if (original.isEmpty()) {
            showStatus("Type or dictate a draft first.")
            return
        }
        showStatus(if (emailMode) "Drafting structured email..." else "Polishing...")
        scope.launch {
            val res = if (emailMode) {
                client.draftEmail(original)
            } else {
                client.rewrite(original, prefs.tone)
            }
            res.onSuccess { updated ->
                lastBeforeRewrite = original
                undoBtn?.visibility = View.VISIBLE
                replaceFullField(updated)
                showStatus(if (emailMode) "Email drafted ✓" else "Rewritten ✓")
            }.onFailure { err ->
                showStatus(err.message ?: "Rewrite failed")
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

        // Stop if currently recording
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
                    currentInputConnection?.commitText(cleaned, 1)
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

        // Start recording: use direct PCM recorder if Groq Whisper is configured; otherwise use Android's fast on-device SpeechRecognizer + Safetyper LLM cleanup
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
                        currentInputConnection?.commitText(cleaned, 1)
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

    private fun showStatus(msg: String) {
        statusText?.text = msg
        statusText?.visibility = View.VISIBLE
    }

    override fun onDestroy() {
        super.onDestroy()
        speechRecognizer?.destroy()
        scope.cancel()
    }
}
