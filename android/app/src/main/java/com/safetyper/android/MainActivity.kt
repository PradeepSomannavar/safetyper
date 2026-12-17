package com.safetyper.android

import android.Manifest
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Color
import android.graphics.Paint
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
import android.widget.FrameLayout
import android.widget.HorizontalScrollView
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import androidx.appcompat.app.AppCompatActivity
import androidx.core.app.ActivityCompat
import androidx.core.content.ContextCompat
import androidx.core.view.ViewCompat
import androidx.core.view.WindowInsetsCompat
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

    private lateinit var headerBadge: TextView
    private lateinit var pageWorkbench: ScrollView
    private lateinit var pageHistory: ScrollView
    private lateinit var pageVoice: ScrollView
    private lateinit var pageSettings: ScrollView
    private lateinit var navButtons: List<TextView>

    private lateinit var setupPillsRow: LinearLayout
    private lateinit var setupButtonsRow: LinearLayout
    private lateinit var scratchInput: EditText
    private lateinit var scratchOutputCard: LinearLayout
    private lateinit var scratchOutput: TextView
    private lateinit var scratchStatus: TextView
    private lateinit var historyContainer: LinearLayout
    private lateinit var modelsContainer: LinearLayout
    private lateinit var testConnStatus: TextView

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        prefs = SecurePrefs(this)
        client = RewriteClient(prefs)
        modelManager = VoiceModelManager(this)

        val dp = resources.displayMetrics.density
        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(Color.parseColor("#07080A"))
        }

        // Handle Android 15 edge-to-edge status/navigation bar insets cleanly
        ViewCompat.setOnApplyWindowInsetsListener(root) { v, insets ->
            val bars = insets.getInsets(WindowInsetsCompat.Type.systemBars())
            v.setPadding(bars.left, bars.top, bars.right, bars.bottom)
            insets
        }

        // ==================== TOP APP BAR ====================
        val topBar = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setBackgroundColor(Color.parseColor("#0A0B0F"))
            setPadding((18 * dp).toInt(), (14 * dp).toInt(), (18 * dp).toInt(), (14 * dp).toInt())
        }

        val logoWrap = FrameLayout(this).apply {
            background = roundedBg("#14171F", "#2A2F3D", 10f)
            setPadding((4 * dp).toInt(), (4 * dp).toInt(), (4 * dp).toInt(), (4 * dp).toInt())
            layoutParams = LinearLayout.LayoutParams((36 * dp).toInt(), (36 * dp).toInt()).apply {
                marginEnd = (12 * dp).toInt()
            }
            addView(ImageView(this@MainActivity).apply {
                setImageResource(R.mipmap.ic_launcher)
                layoutParams = FrameLayout.LayoutParams(
                    FrameLayout.LayoutParams.MATCH_PARENT,
                    FrameLayout.LayoutParams.MATCH_PARENT
                )
            })
        }
        topBar.addView(logoWrap)

        val titleCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        titleCol.addView(TextView(this).apply {
            text = "Safetyper"
            setTextColor(Color.WHITE)
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 17.5f)
            setTypeface(null, Typeface.BOLD)
            letterSpacing = -0.02f
        })
        titleCol.addView(TextView(this).apply {
            text = "v0.2.0 · Monochrome Instrument"
            setTextColor(Color.parseColor("#757B8A"))
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 10.5f)
            typeface = Typeface.MONOSPACE
        })
        topBar.addView(titleCol)

        headerBadge = TextView(this).apply {
            text = "● ${prefs.provider.name}"
            setTextColor(Color.WHITE)
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 10.5f)
            typeface = Typeface.MONOSPACE
            setPadding((11 * dp).toInt(), (6 * dp).toInt(), (11 * dp).toInt(), (6 * dp).toInt())
            background = roundedBg("#151821", "#2F3545", 16f)
            setOnClickListener { selectTab(3) }
        }
        topBar.addView(headerBadge)

        root.addView(topBar)
        root.addView(dividerLine())

        // ==================== CONTENT HOST ====================
        val contentHost = FrameLayout(this).apply {
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                0,
                1f
            )
        }
        pageWorkbench = buildWorkbenchPage()
        pageHistory = buildHistoryPage()
        pageVoice = buildVoicePage()
        pageSettings = buildSettingsPage()

        contentHost.addView(pageWorkbench)
        contentHost.addView(pageHistory)
        contentHost.addView(pageVoice)
        contentHost.addView(pageSettings)
        root.addView(contentHost)

        // ==================== FLOATING BOTTOM NAVIGATION ====================
        root.addView(dividerLine())
        val bottomNav = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            setBackgroundColor(Color.parseColor("#0A0B0F"))
            setPadding((10 * dp).toInt(), (9 * dp).toInt(), (10 * dp).toInt(), (11 * dp).toInt())
        }

        val tabs = listOf("Studio", "History", "Voice", "Settings")
        navButtons = tabs.mapIndexed { idx, label ->
            TextView(this).apply {
                text = label
                gravity = Gravity.CENTER
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 12.5f)
                setPadding(0, (10 * dp).toInt(), 0, (10 * dp).toInt())
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply {
                    marginStart = (4 * dp).toInt()
                    marginEnd = (4 * dp).toInt()
                }
                setOnClickListener {
                    animateTap(this)
                    selectTab(idx)
                }
            }
        }
        navButtons.forEach { bottomNav.addView(it) }
        root.addView(bottomNav)

        setContentView(root)
        selectTab(0)
    }

    override fun onResume() {
        super.onResume()
        refreshSetupBanner()
        headerBadge.text = "● ${prefs.provider.name}"
    }

    private fun selectTab(index: Int) {
        val pages = listOf(pageWorkbench, pageHistory, pageVoice, pageSettings)
        pages.forEachIndexed { i, p -> p.visibility = if (i == index) View.VISIBLE else View.GONE }
        navButtons.forEachIndexed { i, btn ->
            val active = i == index
            btn.setTextColor(if (active) Color.parseColor("#08090A") else Color.parseColor("#888E9C"))
            btn.setTypeface(null, if (active) Typeface.BOLD else Typeface.NORMAL)
            btn.background = if (active) {
                roundedBg("#FFFFFF", "#FFFFFF", 11f)
            } else {
                roundedBg("#0A0B0F", "#0A0B0F", 11f)
            }
        }
        if (index == 1) renderHistoryList()
        if (index == 2) renderModelsList()
    }

    // ==================== TAB 1: STUDIO ====================
    private fun buildWorkbenchPage(): ScrollView {
        val dp = resources.displayMetrics.density
        return makeScrollPage { col ->
            col.addView(makeCard("System Readiness", "Enable the keyboard once, then rewrite & dictate in any app.") { card ->
                setupPillsRow = LinearLayout(this).apply {
                    orientation = LinearLayout.HORIZONTAL
                    setPadding(0, 0, 0, (12 * dp).toInt())
                }
                card.addView(setupPillsRow)

                setupButtonsRow = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
                setupButtonsRow.addView(makeButton("Enable Keyboard", primary = true) {
                    startActivity(Intent(Settings.ACTION_INPUT_METHOD_SETTINGS))
                })
                setupButtonsRow.addView(makeButton("Switch IME") {
                    val imm = getSystemService(INPUT_METHOD_SERVICE) as InputMethodManager
                    imm.showInputMethodPicker()
                })
                card.addView(setupButtonsRow)
            })

            col.addView(makeCard("Rewrite & Email Studio", "Type rough notes below to preview rewrites, structured emails, or prompts.") { card ->
                card.addView(makeFieldLabel("DRAFT INPUT"))
                scratchInput = makeInput(
                    "hey i am gonna be late tommorow bcz of trafic, lets meet at 4pm no actually 3:30pm",
                    hint = "Type rough notes or a message...",
                    multiline = true
                )
                card.addView(scratchInput)

                val scrollBtns = HorizontalScrollView(this).apply {
                    isHorizontalScrollBarEnabled = false
                    setPadding(0, (4 * dp).toInt(), 0, (10 * dp).toInt())
                }
                val btnRow = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
                btnRow.addView(makeButton("Rewrite", primary = true) { runStudio("rewrite") })
                btnRow.addView(makeButton("Draft Email") { runStudio("email") })
                btnRow.addView(makeButton("Improve Prompt") { runStudio("prompt") })
                btnRow.addView(makeButton("Concise") { runStudio("concise") })
                scrollBtns.addView(btnRow)
                card.addView(scrollBtns)

                scratchStatus = TextView(this).apply {
                    setTextColor(Color.parseColor("#8C92A0"))
                    setTextSize(TypedValue.COMPLEX_UNIT_SP, 11f)
                    typeface = Typeface.MONOSPACE
                }
                card.addView(scratchStatus)

                scratchOutputCard = LinearLayout(this).apply {
                    orientation = LinearLayout.VERTICAL
                    background = cardGradient("#141822", "#10131B", "#343A4A", 12f)
                    setPadding((14 * dp).toInt(), (12 * dp).toInt(), (14 * dp).toInt(), (12 * dp).toInt())
                    visibility = View.GONE
                    layoutParams = LinearLayout.LayoutParams(
                        LinearLayout.LayoutParams.MATCH_PARENT,
                        LinearLayout.LayoutParams.WRAP_CONTENT
                    ).apply { topMargin = (10 * dp).toInt() }
                }
                scratchOutputCard.addView(makeFieldLabel("SUGGESTED OUTPUT"))
                scratchOutput = TextView(this).apply {
                    setTextColor(Color.WHITE)
                    setTextSize(TypedValue.COMPLEX_UNIT_SP, 14.5f)
                    setLineSpacing(4f * dp, 1f)
                    setPadding(0, 0, 0, (12 * dp).toInt())
                }
                val outActions = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
                outActions.addView(makeButton("Copy", primary = true) {
                    copyToClipboard(scratchOutput.text.toString())
                    scratchStatus.text = "Copied to clipboard ✓"
                })
                outActions.addView(makeButton("Use as Input") {
                    scratchInput.setText(scratchOutput.text.toString())
                    scratchOutputCard.visibility = View.GONE
                })
                scratchOutputCard.addView(scratchOutput)
                scratchOutputCard.addView(outActions)
                card.addView(scratchOutputCard)
            })
        }
    }

    private fun refreshSetupBanner() {
        val imm = getSystemService(INPUT_METHOD_SERVICE) as InputMethodManager
        val kbEnabled = imm.enabledInputMethodList.any { it.packageName == packageName }
        val micReady = ContextCompat.checkSelfPermission(this, Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED
        val keyReady = prefs.provider == AiProvider.LOCAL ||
            (prefs.provider == AiProvider.GEMINI && prefs.geminiKey.isNotBlank()) ||
            (prefs.provider == AiProvider.GROQ && prefs.groqKey.isNotBlank())

        setupPillsRow.removeAllViews()
        setupPillsRow.addView(makeStatusChip(if (kbEnabled) "✓ Keyboard" else "○ Keyboard", kbEnabled))
        setupPillsRow.addView(makeStatusChip(if (micReady) "✓ Mic" else "○ Mic", micReady))
        setupPillsRow.addView(makeStatusChip(if (keyReady) "✓ ${prefs.provider.name}" else "○ API Key", keyReady))
    }

    private fun makeStatusChip(label: String, ready: Boolean): TextView {
        val dp = resources.displayMetrics.density
        return TextView(this).apply {
            text = label
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 11f)
            typeface = Typeface.MONOSPACE
            setTextColor(if (ready) Color.WHITE else Color.parseColor("#888E9C"))
            setPadding((10 * dp).toInt(), (5 * dp).toInt(), (10 * dp).toInt(), (5 * dp).toInt())
            background = roundedBg(
                if (ready) "#1A1E28" else "#0C0E13",
                if (ready) "#4B5266" else "#232732",
                14f
            )
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { marginEnd = (6 * dp).toInt() }
        }
    }

    private fun runStudio(mode: String) {
        val text = scratchInput.text.toString().trim()
        if (text.isEmpty()) return
        scratchStatus.text = "Running via ${prefs.provider.name}..."
        val t0 = System.currentTimeMillis()
        scope.launch {
            val res = when (mode) {
                "email" -> client.draftEmail(text)
                "prompt" -> client.improvePrompt(text)
                "concise" -> client.rewrite(text, ToneMode.CONCISE)
                else -> client.rewrite(text, prefs.tone)
            }
            res.onSuccess { out ->
                scratchOutput.text = out
                scratchOutputCard.visibility = View.VISIBLE
                scratchStatus.text = "Done via ${prefs.provider.name} · ${System.currentTimeMillis() - t0} ms ✓"
            }.onFailure { err ->
                scratchStatus.text = err.message ?: "Failed"
            }
        }
    }

    // ==================== TAB 2: HISTORY ====================
    private fun buildHistoryPage(): ScrollView {
        val dp = resources.displayMetrics.density
        return makeScrollPage { col ->
            val topRow = LinearLayout(this).apply {
                orientation = LinearLayout.HORIZONTAL
                gravity = Gravity.CENTER_VERTICAL
                setPadding(0, 0, 0, (14 * dp).toInt())
            }
            topRow.addView(TextView(this).apply {
                text = "Recent Rewrites & Drafts"
                setTextColor(Color.WHITE)
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 16f)
                setTypeface(null, Typeface.BOLD)
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            })
            topRow.addView(makeButton("Clear") {
                prefs.clearHistory()
                renderHistoryList()
            })
            col.addView(topRow)

            historyContainer = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
            col.addView(historyContainer)
        }
    }

    private fun renderHistoryList() {
        val dp = resources.displayMetrics.density
        historyContainer.removeAllViews()
        val items = prefs.getHistory()
        if (items.isEmpty()) {
            historyContainer.addView(makeCard("No history yet", "Rewrites, structured emails, quick drafts, and voice dictations will be saved here locally.") {})
            return
        }
        for (item in items) {
            val card = LinearLayout(this).apply {
                orientation = LinearLayout.VERTICAL
                background = cardGradient("#12141B", "#0D0F14", "#242834", 12f)
                setPadding((14 * dp).toInt(), (12 * dp).toInt(), (14 * dp).toInt(), (12 * dp).toInt())
                layoutParams = LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.MATCH_PARENT,
                    LinearLayout.LayoutParams.WRAP_CONTENT
                ).apply { bottomMargin = (10 * dp).toInt() }
            }
            val ago = formatRelativeTime(item.timestamp)
            card.addView(TextView(this).apply {
                text = "${item.action}  ·  ${item.provider}  ·  ${item.elapsedMs} ms  ·  $ago"
                setTextColor(Color.parseColor("#7E8494"))
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 10f)
                typeface = Typeface.MONOSPACE
            })
            if (item.original.isNotBlank() && item.original != item.result) {
                card.addView(TextView(this).apply {
                    text = item.original
                    setTextColor(Color.parseColor("#6B7180"))
                    setTextSize(TypedValue.COMPLEX_UNIT_SP, 12f)
                    paintFlags = paintFlags or Paint.STRIKE_THRU_TEXT_FLAG
                    maxLines = 2
                    setPadding(0, (6 * dp).toInt(), 0, (2 * dp).toInt())
                })
            }
            card.addView(TextView(this).apply {
                text = item.result
                setTextColor(Color.WHITE)
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 13.5f)
                setLineSpacing(3f * dp, 1f)
                setPadding(0, (4 * dp).toInt(), 0, (10 * dp).toInt())
            })
            lateinit var copyBtn: TextView
            copyBtn = makeButton("Copy") {
                copyToClipboard(item.result)
                copyBtn.text = "Copied ✓"
                copyBtn.postDelayed({ copyBtn.text = "Copy" }, 1400L)
            }
            card.addView(copyBtn)
            historyContainer.addView(card)
        }
    }

    private fun formatRelativeTime(ts: Long): String {
        val diffSec = ((System.currentTimeMillis() - ts) / 1000L).coerceAtLeast(0L)
        return when {
            diffSec < 60 -> "Just now"
            diffSec < 3600 -> "${diffSec / 60}m ago"
            diffSec < 86400 -> "${diffSec / 3600}h ago"
            else -> "${diffSec / 86400}d ago"
        }
    }

    // ==================== TAB 3: VOICE & MODELS ====================
    private fun buildVoicePage(): ScrollView {
        val dp = resources.displayMetrics.density
        return makeScrollPage { col ->
            col.addView(makeCard("Voice Controls & Tactile Audio", "Preview the synthesized liquid-glass chimes or grant mic access.") { card ->
                val row = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
                row.addView(makeButton("Grant Mic", primary = true) {
                    ActivityCompat.requestPermissions(this, arrayOf(Manifest.permission.RECORD_AUDIO), 101)
                })
                row.addView(makeButton("Start Chime") { VoiceSound.playStart() })
                row.addView(makeButton("Stop Chime") { VoiceSound.playStop() })
                card.addView(row)
            })

            col.addView(makeCard("On-Device ONNX Voice Models", "Download open-source speech models directly onto your phone.") { card ->
                modelsContainer = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
                card.addView(modelsContainer)
            })

            col.addView(makeCard("Personal Voice & Email Profile", "Used so drafted emails and rewrites naturally match your voice.") { card ->
                val vp = prefs.voiceProfile
                card.addView(makeFieldLabel("YOUR NAME"))
                val nameIn = makeInput(vp.name, hint = "e.g. Pradeep")
                card.addView(nameIn)
                card.addView(makeFieldLabel("ROLE / COMPANY"))
                val roleIn = makeInput(vp.role, hint = "e.g. Founder, Safetyper")
                card.addView(roleIn)
                card.addView(makeFieldLabel("EMAIL SIGN-OFF"))
                val signOffIn = makeInput(vp.signOff, hint = "e.g. Best, Pradeep")
                card.addView(signOffIn)
                card.addView(makeFieldLabel("STYLE RULES"))
                val rulesIn = makeInput(vp.styleRules, hint = "e.g. Keep replies short and direct. Use IST.", multiline = true)
                card.addView(rulesIn)

                val vpStatus = TextView(this).apply {
                    setTextColor(Color.parseColor("#9EA3AE"))
                    setTextSize(TypedValue.COMPLEX_UNIT_SP, 11.5f)
                    typeface = Typeface.MONOSPACE
                    setPadding((10 * dp).toInt(), 0, 0, 0)
                }
                val saveRow = LinearLayout(this).apply {
                    orientation = LinearLayout.HORIZONTAL
                    gravity = Gravity.CENTER_VERTICAL
                }
                saveRow.addView(makeButton("Save Profile", primary = true) {
                    prefs.voiceProfile = VoiceProfile(
                        name = nameIn.text.toString(),
                        role = roleIn.text.toString(),
                        signOff = signOffIn.text.toString(),
                        styleRules = rulesIn.text.toString()
                    )
                    vpStatus.text = "Saved ✓"
                })
                saveRow.addView(vpStatus)
                card.addView(saveRow)
            })
        }
    }

    private fun renderModelsList() {
        val dp = resources.displayMetrics.density
        modelsContainer.removeAllViews()
        for (spec in VoiceModelManager.CATALOG) {
            val installed = modelManager.isInstalled(spec)
            val active = prefs.activeVoiceModel == spec.id && installed

            val box = LinearLayout(this).apply {
                orientation = LinearLayout.VERTICAL
                setPadding((12 * dp).toInt(), (11 * dp).toInt(), (12 * dp).toInt(), (11 * dp).toInt())
                background = roundedBg("#0C0E13", if (active) "#FFFFFF" else "#232733", 10f)
                layoutParams = LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.MATCH_PARENT,
                    LinearLayout.LayoutParams.WRAP_CONTENT
                ).apply { bottomMargin = (8 * dp).toInt() }
            }

            val row = LinearLayout(this).apply {
                orientation = LinearLayout.HORIZONTAL
                gravity = Gravity.CENTER_VERTICAL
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
                setTextColor(Color.parseColor("#8D93A2"))
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 11.5f)
                setPadding(0, (2 * dp).toInt(), (8 * dp).toInt(), 0)
            })
            row.addView(info)

            val progressTrack = LinearLayout(this).apply {
                orientation = LinearLayout.HORIZONTAL
                background = roundedBg("#1F232D", "#1F232D", 4f)
                layoutParams = LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.MATCH_PARENT,
                    (5 * dp).toInt()
                ).apply { topMargin = (8 * dp).toInt() }
                visibility = View.GONE
            }
            val progressFill = View(this).apply {
                background = roundedBg("#FFFFFF", "#FFFFFF", 4f)
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 0.02f)
            }
            val progressRest = View(this).apply {
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 0.98f)
            }
            progressTrack.addView(progressFill)
            progressTrack.addView(progressRest)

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
                    progressTrack.visibility = View.VISIBLE
                    scope.launch {
                        val res = modelManager.downloadAndExtract(spec) { pct, stage ->
                            runOnUiThread {
                                actionBtn.text = if (stage == "Extracting") "Unpack" else "$pct%"
                                val frac = (pct.coerceIn(2, 100) / 100f)
                                (progressFill.layoutParams as LinearLayout.LayoutParams).weight = frac
                                (progressRest.layoutParams as LinearLayout.LayoutParams).weight = 1f - frac
                                progressTrack.requestLayout()
                            }
                        }
                        res.onSuccess {
                            prefs.activeVoiceModel = spec.id
                            renderModelsList()
                        }.onFailure {
                            actionBtn.isEnabled = true
                            actionBtn.text = "Retry"
                            progressTrack.visibility = View.GONE
                        }
                    }
                }
            }
            row.addView(actionBtn)
            box.addView(row)
            box.addView(progressTrack)
            modelsContainer.addView(box)
        }
    }

    // ==================== TAB 4: SETTINGS ====================
    private fun buildSettingsPage(): ScrollView {
        val dp = resources.displayMetrics.density
        return makeScrollPage { col ->
            col.addView(makeCard("AI Provider (Android Keystore Encrypted)", "Bring your own Gemini / Groq key or point to your PC's llama-server over Wi-Fi.") { card ->
                val providerRow = LinearLayout(this).apply {
                    orientation = LinearLayout.HORIZONTAL
                    setPadding(0, 0, 0, (12 * dp).toInt())
                }
                lateinit var pGemini: TextView
                lateinit var pGroq: TextView
                lateinit var pLocal: TextView

                fun refreshPills() {
                    styleButton(pGemini, prefs.provider == AiProvider.GEMINI)
                    styleButton(pGroq, prefs.provider == AiProvider.GROQ)
                    styleButton(pLocal, prefs.provider == AiProvider.LOCAL)
                    headerBadge.text = "● ${prefs.provider.name}"
                }

                pGemini = makeButton("Gemini") { prefs.provider = AiProvider.GEMINI; refreshPills() }
                pGroq = makeButton("Groq") { prefs.provider = AiProvider.GROQ; refreshPills() }
                pLocal = makeButton("Local LAN") { prefs.provider = AiProvider.LOCAL; refreshPills() }
                refreshPills()
                providerRow.addView(pGemini)
                providerRow.addView(pGroq)
                providerRow.addView(pLocal)
                card.addView(providerRow)

                card.addView(makeFieldLabel("GOOGLE GEMINI API KEY"))
                val geminiIn = makeInput(prefs.geminiKey, hint = "Paste Gemini key...", password = true)
                card.addView(geminiIn)

                card.addView(makeFieldLabel("GROQ API KEY (LLM + WHISPER)"))
                val groqIn = makeInput(prefs.groqKey, hint = "Paste Groq key...", password = true)
                card.addView(groqIn)

                card.addView(makeFieldLabel("LOCAL LAN ENDPOINT URL"))
                val localUrlIn = makeInput(prefs.localUrl, hint = "http://192.168.1.10:8081/v1/chat/completions")
                card.addView(localUrlIn)

                card.addView(makeFieldLabel("LOCAL MODEL ID"))
                val localModelIn = makeInput(prefs.localModel, hint = "local-model")
                card.addView(localModelIn)

                val btnRow = LinearLayout(this).apply {
                    orientation = LinearLayout.HORIZONTAL
                    setPadding(0, (4 * dp).toInt(), 0, 0)
                }
                btnRow.addView(makeButton("Save Keys", primary = true) {
                    prefs.geminiKey = geminiIn.text.toString()
                    prefs.groqKey = groqIn.text.toString()
                    prefs.localUrl = localUrlIn.text.toString()
                    prefs.localModel = localModelIn.text.toString()
                    testConnStatus.text = "Encrypted keys saved ✓"
                    refreshSetupBanner()
                })
                btnRow.addView(makeButton("Test Connection") {
                    testConnStatus.text = "Testing ${prefs.provider.name}..."
                    scope.launch {
                        val (_, detail) = client.testConnection()
                        testConnStatus.text = detail
                    }
                })
                card.addView(btnRow)

                testConnStatus = TextView(this).apply {
                    setTextColor(Color.parseColor("#9EA3AE"))
                    setTextSize(TypedValue.COMPLEX_UNIT_SP, 11.5f)
                    typeface = Typeface.MONOSPACE
                    setPadding(0, (10 * dp).toInt(), 0, 0)
                }
                card.addView(testConnStatus)
            })

            col.addView(makeCard("Keyboard Preferences", "Fine-tune feel and typing shortcuts.") { card ->
                card.addView(makeToggleRow("Haptic key feedback", prefs.hapticsEnabled) { prefs.hapticsEnabled = it })
                card.addView(makeToggleRow("Floating key preview bubble", prefs.keyPopupEnabled) { prefs.keyPopupEnabled = it })
                card.addView(makeToggleRow("Double-space inserts period", prefs.doubleSpacePeriod) { prefs.doubleSpacePeriod = it })
            })

            col.addView(makeCard("Personal Dictionary", "One protected name, brand, or term per line—preserved verbatim.") { card ->
                val dictIn = makeInput(prefs.dictionaryTerms.joinToString("\n"), hint = "Safetyper\nBengaluru\nIST", multiline = true)
                card.addView(dictIn)
                val dictStatus = TextView(this).apply {
                    setTextColor(Color.parseColor("#9EA3AE"))
                    setTextSize(TypedValue.COMPLEX_UNIT_SP, 11.5f)
                    typeface = Typeface.MONOSPACE
                    setPadding((10 * dp).toInt(), 0, 0, 0)
                }
                val row = LinearLayout(this).apply {
                    orientation = LinearLayout.HORIZONTAL
                    gravity = Gravity.CENTER_VERTICAL
                }
                row.addView(makeButton("Save Dictionary", primary = true) {
                    prefs.dictionaryTerms = dictIn.text.toString().split('\n').map { it.trim() }.filter { it.isNotEmpty() }
                    dictStatus.text = "Saved (${prefs.dictionaryTerms.size} terms) ✓"
                })
                row.addView(dictStatus)
                card.addView(row)
            })
        }
    }

    // ==================== UI HELPERS ====================
    private fun makeScrollPage(populate: (LinearLayout) -> Unit): ScrollView {
        val dp = resources.displayMetrics.density
        val col = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding((16 * dp).toInt(), (16 * dp).toInt(), (16 * dp).toInt(), (26 * dp).toInt())
        }
        populate(col)
        return ScrollView(this).apply { addView(col) }
    }

    private fun makeFieldLabel(text: String): TextView {
        val dp = resources.displayMetrics.density
        return TextView(this).apply {
            this.text = text
            setTextColor(Color.parseColor("#737988"))
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 10f)
            typeface = Typeface.MONOSPACE
            letterSpacing = 0.08f
            setPadding((2 * dp).toInt(), (4 * dp).toInt(), 0, (5 * dp).toInt())
        }
    }

    private fun makeToggleRow(label: String, initial: Boolean, onChange: (Boolean) -> Unit): LinearLayout {
        val dp = resources.displayMetrics.density
        var state = initial
        return LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(0, (5 * dp).toInt(), 0, (8 * dp).toInt())
            addView(TextView(this@MainActivity).apply {
                text = label
                setTextColor(Color.parseColor("#E4E7EE"))
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 13.5f)
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            })
            lateinit var pill: TextView
            pill = makeButton(if (state) "ON" else "OFF", primary = state) {
                state = !state
                pill.text = if (state) "ON" else "OFF"
                styleButton(pill, state)
                onChange(state)
            }
            addView(pill)
        }
    }

    private fun makeCard(title: String, subtitle: String? = null, populate: (LinearLayout) -> Unit): LinearLayout {
        val dp = resources.displayMetrics.density
        return LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            background = cardGradient("#12141B", "#0C0E13", "#232734", 14f)
            setPadding((16 * dp).toInt(), (15 * dp).toInt(), (16 * dp).toInt(), (15 * dp).toInt())
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = (14 * dp).toInt() }
            addView(TextView(this@MainActivity).apply {
                text = title
                setTextColor(Color.WHITE)
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 15f)
                setTypeface(null, Typeface.BOLD)
                setPadding(0, 0, 0, if (subtitle != null) (3 * dp).toInt() else (11 * dp).toInt())
            })
            if (subtitle != null) {
                addView(TextView(this@MainActivity).apply {
                    text = subtitle
                    setTextColor(Color.parseColor("#8D93A2"))
                    setTextSize(TypedValue.COMPLEX_UNIT_SP, 12f)
                    setPadding(0, 0, 0, (12 * dp).toInt())
                })
            }
            populate(this)
        }
    }

    private fun makeInput(initial: String, hint: String = "", multiline: Boolean = false, password: Boolean = false): EditText {
        val dp = resources.displayMetrics.density
        return EditText(this).apply {
            setText(initial)
            this.hint = hint
            setHintTextColor(Color.parseColor("#5C6270"))
            setTextColor(Color.WHITE)
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 13.5f)
            setPadding((13 * dp).toInt(), (11 * dp).toInt(), (13 * dp).toInt(), (11 * dp).toInt())
            background = roundedBg("#08090C", "#252935", 10f)
            if (password) {
                inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_PASSWORD
            } else if (multiline) {
                inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE
                minLines = 3
            }
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = (10 * dp).toInt() }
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
            setOnClickListener {
                animateTap(this)
                onClick()
            }
        }
    }

    private fun animateTap(v: View) {
        v.animate().scaleX(0.96f).scaleY(0.96f).setDuration(55L).withEndAction {
            v.animate().scaleX(1f).scaleY(1f).setDuration(85L).start()
        }.start()
    }

    private fun styleButton(btn: TextView, primary: Boolean) {
        btn.setTextColor(if (primary) Color.parseColor("#08090A") else Color.WHITE)
        btn.background = roundedBg(if (primary) "#FFFFFF" else "#181B23", if (primary) "#FFFFFF" else "#2F3442", 10f)
    }

    private fun dividerLine(): View = View(this).apply {
        setBackgroundColor(Color.parseColor("#1C1F29"))
        layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, (1 * resources.displayMetrics.density).toInt())
    }

    private fun roundedBg(fillHex: String, strokeHex: String, radiusDp: Float): GradientDrawable {
        val dp = resources.displayMetrics.density
        return GradientDrawable().apply {
            cornerRadius = radiusDp * dp
            setColor(Color.parseColor(fillHex))
            setStroke((1 * dp).toInt(), Color.parseColor(strokeHex))
        }
    }

    private fun cardGradient(topHex: String, bottomHex: String, strokeHex: String, radiusDp: Float): GradientDrawable {
        val dp = resources.displayMetrics.density
        return GradientDrawable(
            GradientDrawable.Orientation.TOP_BOTTOM,
            intArrayOf(Color.parseColor(topHex), Color.parseColor(bottomHex))
        ).apply {
            cornerRadius = radiusDp * dp
            setStroke((1 * dp).toInt(), Color.parseColor(strokeHex))
        }
    }

    private fun copyToClipboard(text: String) {
        val cm = getSystemService(CLIPBOARD_SERVICE) as ClipboardManager
        cm.setPrimaryClip(ClipData.newPlainText("Safetyper", text))
    }

    override fun onDestroy() {
        super.onDestroy()
        scope.cancel()
    }
}
