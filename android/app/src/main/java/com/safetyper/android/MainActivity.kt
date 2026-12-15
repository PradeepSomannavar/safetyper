package com.safetyper.android

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.os.Bundle
import android.provider.Settings
import android.text.InputType
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.view.inputmethod.InputMethodManager
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import androidx.appcompat.app.AppCompatActivity
import androidx.core.app.ActivityCompat
import androidx.core.content.ContextCompat
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch

class MainActivity : AppCompatActivity() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
    private lateinit var prefs: SecurePrefs
    private lateinit var client: RewriteClient
    private lateinit var modelManager: VoiceModelManager

    private lateinit var scratchInput: EditText
    private lateinit var scratchOutput: TextView
    private lateinit var statusLabel: TextView
    private lateinit var modelsContainer: LinearLayout

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        prefs = SecurePrefs(this)
        client = RewriteClient(prefs)
        modelManager = VoiceModelManager(this)

        val dp = resources.displayMetrics.density
        val scroll = ScrollView(this).apply {
            setBackgroundColor(Color.parseColor("#08090A"))
        }
        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding((18 * dp).toInt(), (24 * dp).toInt(), (18 * dp).toInt(), (32 * dp).toInt())
        }

        // Brand header
        root.addView(TextView(this).apply {
            text = "Safetyper"
            setTextColor(Color.WHITE)
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 24f)
            setTypeface(null, Typeface.BOLD)
        })
        root.addView(TextView(this).apply {
            text = "Type rough. Send sharp. — Monochrome AI Keyboard & Voice Engine"
            setTextColor(Color.parseColor("#9EA3AE"))
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 13f)
            setPadding(0, (4 * dp).toInt(), 0, (18 * dp).toInt())
        })

        // 1. Keyboard Setup Card
        root.addView(makeCard("1. Enable Safetyper Keyboard") { card ->
            val row = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
            row.addView(makeButton("Enable Keyboard", primary = true) {
                startActivity(Intent(Settings.ACTION_INPUT_METHOD_SETTINGS))
            })
            row.addView(makeButton("Switch Keyboard") {
                val imm = getSystemService(INPUT_METHOD_SERVICE) as InputMethodManager
                imm.showInputMethodPicker()
            })
            card.addView(row)

            val micRow = LinearLayout(this).apply {
                orientation = LinearLayout.HORIZONTAL
                setPadding(0, (8 * dp).toInt(), 0, 0)
            }
            micRow.addView(makeButton("Grant Mic Permission") {
                if (ContextCompat.checkSelfPermission(this, Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
                    ActivityCompat.requestPermissions(this, arrayOf(Manifest.permission.RECORD_AUDIO), 101)
                } else {
                    statusLabel.text = "Microphone permission already granted ✓"
                }
            })
            micRow.addView(makeButton("Test Voice Chime") {
                VoiceSound.playStart()
            })
            card.addView(micRow)
        })

        // 2. Rewrite Scratchpad Card
        root.addView(makeCard("2. Rewrite & Email Scratchpad") { card ->
            scratchInput = makeInput("hey i am gonna be late tommorow bcz of trafic, lets meet at 4pm no actually 3:30pm", multiline = true)
            card.addView(scratchInput)

            val btnRow = LinearLayout(this).apply {
                orientation = LinearLayout.HORIZONTAL
                setPadding(0, (10 * dp).toInt(), 0, (8 * dp).toInt())
            }
            btnRow.addView(makeButton("Rewrite", primary = true) { runScratchpad(email = false) })
            btnRow.addView(makeButton("Draft Email") { runScratchpad(email = true) })
            card.addView(btnRow)

            statusLabel = TextView(this).apply {
                setTextColor(Color.parseColor("#9EA3AE"))
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 12f)
            }
            card.addView(statusLabel)

            scratchOutput = TextView(this).apply {
                setTextColor(Color.WHITE)
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 14f)
                setPadding((12 * dp).toInt(), (10 * dp).toInt(), (12 * dp).toInt(), (10 * dp).toInt())
                background = roundedBg("#111318", "#2B2F3A")
                visibility = View.GONE
            }
            card.addView(scratchOutput)
        })

        // 3. AI Provider (BYOK) Card
        root.addView(makeCard("3. AI Provider (Encrypted on Device)") { card ->
            val providerRow = LinearLayout(this).apply {
                orientation = LinearLayout.HORIZONTAL
                setPadding(0, 0, 0, (10 * dp).toInt())
            }
            lateinit var pGemini: TextView
            lateinit var pGroq: TextView
            lateinit var pLocal: TextView

            fun refreshProviderPills() {
                styleButton(pGemini, prefs.provider == AiProvider.GEMINI)
                styleButton(pGroq, prefs.provider == AiProvider.GROQ)
                styleButton(pLocal, prefs.provider == AiProvider.LOCAL)
            }

            pGemini = makeButton("Gemini") { prefs.provider = AiProvider.GEMINI; refreshProviderPills() }
            pGroq = makeButton("Groq") { prefs.provider = AiProvider.GROQ; refreshProviderPills() }
            pLocal = makeButton("Local LAN") { prefs.provider = AiProvider.LOCAL; refreshProviderPills() }
            refreshProviderPills()
            providerRow.addView(pGemini)
            providerRow.addView(pGroq)
            providerRow.addView(pLocal)
            card.addView(providerRow)

            val geminiInput = makeInput(prefs.geminiKey, hint = "Gemini API Key", password = true)
            val groqInput = makeInput(prefs.groqKey, hint = "Groq API Key (also enables Groq Whisper)", password = true)
            val localUrlInput = makeInput(prefs.localUrl, hint = "Local OpenAI URL (e.g. http://192.168.1.10:8081/v1/chat/completions)")

            card.addView(geminiInput)
            card.addView(groqInput)
            card.addView(localUrlInput)

            card.addView(makeButton("Save Provider Keys", primary = true) {
                prefs.geminiKey = geminiInput.text.toString()
                prefs.groqKey = groqInput.text.toString()
                prefs.localUrl = localUrlInput.text.toString()
                statusLabel.text = "Saved encrypted provider settings ✓"
            })
        })

        // 4. On-Device Open-Source Voice Models Card
        root.addView(makeCard("4. On-Device Voice Models (sherpa-onnx)") { card ->
            modelsContainer = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
            card.addView(modelsContainer)
            renderModelsList()
        })

        // 5. Personal Voice Profile Card
        root.addView(makeCard("5. Personal Voice Profile") { card ->
            val vp = prefs.voiceProfile
            val nameIn = makeInput(vp.name, hint = "Your Name (e.g. Pradeep)")
            val signOffIn = makeInput(vp.signOff, hint = "Email Sign-Off (e.g. Best, Pradeep)")
            val rulesIn = makeInput(vp.styleRules, hint = "Style Rules (e.g. Keep replies short, use IST)")
            card.addView(nameIn)
            card.addView(signOffIn)
            card.addView(rulesIn)
            card.addView(makeButton("Save Profile", primary = true) {
                prefs.voiceProfile = VoiceProfile(
                    name = nameIn.text.toString(),
                    signOff = signOffIn.text.toString(),
                    styleRules = rulesIn.text.toString()
                )
                statusLabel.text = "Voice profile saved ✓"
            })
        })

        scroll.addView(root)
        setContentView(scroll)
    }

    private fun renderModelsList() {
        val dp = resources.displayMetrics.density
        modelsContainer.removeAllViews()
        for (spec in VoiceModelManager.CATALOG) {
            val installed = modelManager.isInstalled(spec)
            val active = prefs.activeVoiceModel == spec.id && installed

            val row = LinearLayout(this).apply {
                orientation = LinearLayout.HORIZONTAL
                gravity = Gravity.CENTER_VERTICAL
                setPadding((10 * dp).toInt(), (10 * dp).toInt(), (10 * dp).toInt(), (10 * dp).toInt())
                background = roundedBg("#111318", if (active) "#FFFFFF" else "#232630")
                layoutParams = LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.MATCH_PARENT,
                    LinearLayout.LayoutParams.WRAP_CONTENT
                ).apply { bottomMargin = (8 * dp).toInt() }
            }

            val info = LinearLayout(this).apply {
                orientation = LinearLayout.VERTICAL
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            }
            info.addView(TextView(this).apply {
                text = "${spec.name} · ${spec.sizeMb} MB"
                setTextColor(Color.WHITE)
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 13f)
                setTypeface(null, Typeface.BOLD)
            })
            info.addView(TextView(this).apply {
                text = spec.description
                setTextColor(Color.parseColor("#9EA3AE"))
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 11.5f)
            })
            row.addView(info)

            val btnLabel = when {
                active -> "Active ✓"
                installed -> "Use"
                else -> "Download"
            }
            lateinit var actionBtn: TextView
            actionBtn = makeButton(btnLabel, primary = installed && !active) {
                if (installed) {
                    prefs.activeVoiceModel = spec.id
                    renderModelsList()
                } else {
                    actionBtn.isEnabled = false
                    actionBtn.text = "0%"
                    scope.launch {
                        val res = modelManager.downloadAndExtract(spec) { pct, stage ->
                            runOnUiThread { actionBtn.text = if (stage == "Extracting") "Unpack" else "$pct%" }
                        }
                        res.onSuccess {
                            prefs.activeVoiceModel = spec.id
                            renderModelsList()
                        }.onFailure { err ->
                            actionBtn.isEnabled = true
                            actionBtn.text = "Retry"
                            statusLabel.text = "Model download failed: ${err.message}"
                        }
                    }
                }
            }
            row.addView(actionBtn)
            modelsContainer.addView(row)
        }
    }

    private fun runScratchpad(email: Boolean) {
        val text = scratchInput.text.toString().trim()
        if (text.isEmpty()) return
        statusLabel.text = if (email) "Drafting email..." else "Rewriting..."
        scope.launch {
            val res = if (email) client.draftEmail(text) else client.rewrite(text, prefs.tone)
            res.onSuccess { out ->
                scratchOutput.text = out
                scratchOutput.visibility = View.VISIBLE
                statusLabel.text = "Done ✓"
            }.onFailure { err ->
                statusLabel.text = err.message ?: "Failed"
            }
        }
    }

    private fun makeCard(title: String, populate: (LinearLayout) -> Unit): LinearLayout {
        val dp = resources.displayMetrics.density
        return LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            background = roundedBg("#0F1115", "#22252E")
            setPadding((14 * dp).toInt(), (14 * dp).toInt(), (14 * dp).toInt(), (14 * dp).toInt())
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = (14 * dp).toInt() }
            addView(TextView(this@MainActivity).apply {
                text = title
                setTextColor(Color.WHITE)
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 15f)
                setTypeface(null, Typeface.BOLD)
                setPadding(0, 0, 0, (10 * dp).toInt())
            })
            populate(this)
        }
    }

    private fun makeInput(initial: String, hint: String = "", multiline: Boolean = false, password: Boolean = false): EditText {
        val dp = resources.displayMetrics.density
        return EditText(this).apply {
            setText(initial)
            this.hint = hint
            setHintTextColor(Color.parseColor("#636876"))
            setTextColor(Color.WHITE)
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 13.5f)
            setPadding((12 * dp).toInt(), (10 * dp).toInt(), (12 * dp).toInt(), (10 * dp).toInt())
            background = roundedBg("#090A0D", "#252832")
            if (password) {
                inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_PASSWORD
            } else if (multiline) {
                inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE
                minLines = 3
            }
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = (8 * dp).toInt() }
        }
    }

    private fun makeButton(label: String, primary: Boolean = false, onClick: () -> Unit): TextView {
        val dp = resources.displayMetrics.density
        return TextView(this).apply {
            text = label
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 12.5f)
            setTypeface(null, Typeface.BOLD)
            setPadding((14 * dp).toInt(), (9 * dp).toInt(), (14 * dp).toInt(), (9 * dp).toInt())
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { marginEnd = (8 * dp).toInt() }
            styleButton(this, primary)
            setOnClickListener { onClick() }
        }
    }

    private fun styleButton(btn: TextView, primary: Boolean) {
        btn.setTextColor(if (primary) Color.parseColor("#08090A") else Color.WHITE)
        btn.background = roundedBg(if (primary) "#FFFFFF" else "#181A20", if (primary) "#FFFFFF" else "#2E323E")
    }

    private fun roundedBg(fillHex: String, strokeHex: String): GradientDrawable {
        val dp = resources.displayMetrics.density
        return GradientDrawable().apply {
            cornerRadius = 10f * dp
            setColor(Color.parseColor(fillHex))
            setStroke((1 * dp).toInt(), Color.parseColor(strokeHex))
        }
    }

    override fun onDestroy() {
        super.onDestroy()
        scope.cancel()
    }
}
