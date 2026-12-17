package com.safetyper.android

import android.Manifest
import android.content.ClipData
import android.content.ClipboardManager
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
import android.widget.FrameLayout
import android.widget.HorizontalScrollView
import android.widget.ImageView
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

    private lateinit var headerBadge: TextView
    private lateinit var pageWorkbench: ScrollView
    private lateinit var pageHistory: ScrollView
    private lateinit var pageVoice: ScrollView
    private lateinit var pageSettings: ScrollView
    private lateinit var navButtons: List<TextView>

    private lateinit var setupStatusText: TextView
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
            setBackgroundColor(Color.parseColor("#08090A"))
        }

        // ==================== TOP APP BAR ====================
        val topBar = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setBackgroundColor(Color.parseColor("#0B0C10"))
            setPadding((16 * dp).toInt(), (14 * dp).toInt(), (16 * dp).toInt(), (14 * dp).toInt())
        }

        val logo = ImageView(this).apply {
            setImageResource(R.mipmap.ic_launcher)
            layoutParams = LinearLayout.LayoutParams((30 * dp).toInt(), (30 * dp).toInt()).apply {
                marginEnd = (10 * dp).toInt()
            }
        }
        topBar.addView(logo)

        val titleCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        titleCol.addView(TextView(this).apply {
            text = "Safetyper"
            setTextColor(Color.WHITE)
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 17f)
            setTypeface(null, Typeface.BOLD)
        })
        titleCol.addView(TextView(this).apply {
            text = "v0.2.0 · Monochrome AI Keyboard"
            setTextColor(Color.parseColor("#7D8391"))
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 11f)
            typeface = Typeface.MONOSPACE
        })
        topBar.addView(titleCol)

        headerBadge = TextView(this).apply {
            text = prefs.provider.name
            setTextColor(Color.WHITE)
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 11f)
            typeface = Typeface.MONOSPACE
            setPadding((10 * dp).toInt(), (5 * dp).toInt(), (10 * dp).toInt(), (5 * dp).toInt())
            background = roundedBg("#151820", "#2C303D", 14f)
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

        // ==================== BOTTOM NAVIGATION ====================
        root.addView(dividerLine())
        val bottomNav = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            setBackgroundColor(Color.parseColor("#0B0C10"))
            setPadding((8 * dp).toInt(), (8 * dp).toInt(), (8 * dp).toInt(), (10 * dp).toInt())
        }

        val tabs = listOf("Workbench", "History", "Voice", "Settings")
        navButtons = tabs.mapIndexed { idx, label ->
            TextView(this).apply {
                text = label
                gravity = Gravity.CENTER
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 12.5f)
                setPadding(0, (10 * dp).toInt(), 0, (10 * dp).toInt())
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply {
                    marginStart = (3 * dp).toInt()
                    marginEnd = (3 * dp).toInt()
                }
                setOnClickListener { selectTab(idx) }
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
        headerBadge.text = prefs.provider.name
    }

    private fun selectTab(index: Int) {
        val pages = listOf(pageWorkbench, pageHistory, pageVoice, pageSettings)
        pages.forEachIndexed { i, p -> p.visibility = if (i == index) View.VISIBLE else View.GONE }
        navButtons.forEachIndexed { i, btn ->
            val active = i == index
            btn.setTextColor(if (active) Color.parseColor("#08090A") else Color.parseColor("#9EA3AE"))
            btn.setTypeface(null, if (active) Typeface.BOLD else Typeface.NORMAL)
            btn.background = if (active) {
                roundedBg("#FFFFFF", "#FFFFFF", 10f)
            } else {
                roundedBg("#0B0C10", "#0B0C10", 10f)
            }
        }
        if (index == 1) renderHistoryList()
        if (index == 2) renderModelsList()
    }

    // ==================== TAB 1: WORKBENCH ====================
    private fun buildWorkbenchPage(): ScrollView {
        val dp = resources.displayMetrics.density
        return makeScrollPage { col ->
            // Setup status card
            col.addView(makeCard("Keyboard Setup") { card ->
                setupStatusText = TextView(this).apply {
                    setTextColor(Color.parseColor("#B6BCC8"))
                    setTextSize(TypedValue.COMPLEX_UNIT_SP, 12.5f)
                    setPadding(0, 0, 0, (10 * dp).toInt())
                }
                card.addView(setupStatusText)

                val row = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
                row.addView(makeButton("Enable Keyboard", primary = true) {
                    startActivity(Intent(Settings.ACTION_INPUT_METHOD_SETTINGS))
                })
                row.addView(makeButton("Switch Keyboard") {
                    val imm = getSystemService(INPUT_METHOD_SERVICE) as InputMethodManager
                    imm.showInputMethodPicker()
                })
                card.addView(row)
            })

            // Rewrite Studio Card
            col.addView(makeCard("Rewrite & Email Studio") { card ->
                card.addView(TextView(this).apply {
                    text = "Test rewrites, structured Gmail drafts, or AI prompt improvements right here."
                    setTextColor(Color.parseColor("#9EA3AE"))
                    setTextSize(TypedValue.COMPLEX_UNIT_SP, 12f)
                    setPadding(0, 0, 0, (10 * dp).toInt())
                })

                scratchInput = makeInput(
                    "hey i am gonna be late tommorow bcz of trafic, lets meet at 4pm no actually 3:30pm",
                    hint = "Type rough notes or a message...",
                    multiline = true
                )
                card.addView(scratchInput)

                val scrollBtns = HorizontalScrollView(this).apply {
                    isHorizontalScrollBarEnabled = false
                    setPadding(0, (4 * dp).toInt(), 0, (8 * dp).toInt())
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
                    setTextSize(TypedValue.COMPLEX_UNIT_SP, 11.5f)
                    typeface = Typeface.MONOSPACE
                }
                card.addView(scratchStatus)

                scratchOutputCard = LinearLayout(this).apply {
                    orientation = LinearLayout.VERTICAL
                    background = roundedBg("#12151C", "#2E3342", 10f)
                    setPadding((12 * dp).toInt(), (10 * dp).toInt(), (12 * dp).toInt(), (10 * dp).toInt())
                    visibility = View.GONE
                    layoutParams = LinearLayout.LayoutParams(
                        LinearLayout.LayoutParams.MATCH_PARENT,
                        LinearLayout.LayoutParams.WRAP_CONTENT
                    ).apply { topMargin = (8 * dp).toInt() }
                }
                scratchOutput = TextView(this).apply {
                    setTextColor(Color.WHITE)
                    setTextSize(TypedValue.COMPLEX_UNIT_SP, 14f)
                    setPadding(0, 0, 0, (10 * dp).toInt())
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
        val enabled = imm.enabledInputMethodList.any { it.packageName == packageName }
        val hasMic = ContextCompat.checkSelfPermission(this, Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED
        val kbLabel = if (enabled) "Keyboard enabled ✓" else "Keyboard not enabled yet"
        val micLabel = if (hasMic) "Mic ready ✓" else "Mic permission needed"
        setupStatusText.text = "$kbLabel  ·  $micLabel"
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
                scratchStatus.text = "Done via ${prefs.provider.name} (${System.currentTimeMillis() - t0} ms) ✓"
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
                setPadding(0, 0, 0, (12 * dp).toInt())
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
            historyContainer.addView(TextView(this).apply {
                text = "No history yet. Rewrite a message or dictate with the Safetyper keyboard and it will appear here."
                setTextColor(Color.parseColor("#7D8391"))
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 13f)
                setPadding((4 * dp).toInt(), (12 * dp).toInt(), (4 * dp).toInt(), 0)
            })
            return
        }
        for (item in items) {
            val card = LinearLayout(this).apply {
                orientation = LinearLayout.VERTICAL
                background = roundedBg("#0F1116", "#222630", 10f)
                setPadding((12 * dp).toInt(), (10 * dp).toInt(), (12 * dp).toInt(), (10 * dp).toInt())
                layoutParams = LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.MATCH_PARENT,
                    LinearLayout.LayoutParams.WRAP_CONTENT
                ).apply { bottomMargin = (10 * dp).toInt() }
            }
            card.addView(TextView(this).apply {
                text = "${item.action}  ·  ${item.provider}  ·  ${item.elapsedMs} ms"
                setTextColor(Color.parseColor("#8C92A0"))
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 10.5f)
                typeface = Typeface.MONOSPACE
            })
            card.addView(TextView(this).apply {
                text = item.result
                setTextColor(Color.WHITE)
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 13.5f)
                setPadding(0, (6 * dp).toInt(), 0, (8 * dp).toInt())
            })
            card.addView(makeButton("Copy") { copyToClipboard(item.result) })
            historyContainer.addView(card)
        }
    }

    // ==================== TAB 3: VOICE & MODELS ====================
    private fun buildVoicePage(): ScrollView {
        val dp = resources.displayMetrics.density
        return makeScrollPage { col ->
            col.addView(makeCard("Voice Controls & Sound") { card ->
                val row = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
                row.addView(makeButton("Grant Mic", primary = true) {
                    ActivityCompat.requestPermissions(this, arrayOf(Manifest.permission.RECORD_AUDIO), 101)
                })
                row.addView(makeButton("Start Chime") { VoiceSound.playStart() })
                row.addView(makeButton("Stop Chime") { VoiceSound.playStop() })
                card.addView(row)
            })

            col.addView(makeCard("On-Device ONNX Voice Models") { card ->
                card.addView(TextView(this).apply {
                    text = "Download open-source speech models directly onto your phone for private, low-latency dictation."
                    setTextColor(Color.parseColor("#9EA3AE"))
                    setTextSize(TypedValue.COMPLEX_UNIT_SP, 12f)
                    setPadding(0, 0, 0, (10 * dp).toInt())
                })
                modelsContainer = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
                card.addView(modelsContainer)
            })

            col.addView(makeCard("Personal Voice & Email Profile") { card ->
                val vp = prefs.voiceProfile
                val nameIn = makeInput(vp.name, hint = "Your Name (e.g. Pradeep)")
                val roleIn = makeInput(vp.role, hint = "Role / Company (optional)")
                val signOffIn = makeInput(vp.signOff, hint = "Preferred Email Sign-Off (e.g. Best, Pradeep)")
                val rulesIn = makeInput(vp.styleRules, hint = "Style Rules (e.g. Keep replies short, use IST)", multiline = true)
                val vpStatus = TextView(this).apply {
                    setTextColor(Color.parseColor("#9EA3AE"))
                    setTextSize(TypedValue.COMPLEX_UNIT_SP, 11.5f)
                    setPadding((10 * dp).toInt(), 0, 0, 0)
                }
                card.addView(nameIn)
                card.addView(roleIn)
                card.addView(signOffIn)
                card.addView(rulesIn)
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
                setPadding((11 * dp).toInt(), (10 * dp).toInt(), (11 * dp).toInt(), (10 * dp).toInt())
                background = roundedBg("#111319", if (active) "#FFFFFF" else "#232733", 10f)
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
                setTextColor(Color.parseColor("#9EA3AE"))
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 11.5f)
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
            col.addView(makeCard("AI Provider (Encrypted on Device)") { card ->
                val providerRow = LinearLayout(this).apply {
                    orientation = LinearLayout.HORIZONTAL
                    setPadding(0, 0, 0, (10 * dp).toInt())
                }
                lateinit var pGemini: TextView
                lateinit var pGroq: TextView
                lateinit var pLocal: TextView

                fun refreshPills() {
                    styleButton(pGemini, prefs.provider == AiProvider.GEMINI)
                    styleButton(pGroq, prefs.provider == AiProvider.GROQ)
                    styleButton(pLocal, prefs.provider == AiProvider.LOCAL)
                    headerBadge.text = prefs.provider.name
                }

                pGemini = makeButton("Gemini") { prefs.provider = AiProvider.GEMINI; refreshPills() }
                pGroq = makeButton("Groq") { prefs.provider = AiProvider.GROQ; refreshPills() }
                pLocal = makeButton("Local LAN") { prefs.provider = AiProvider.LOCAL; refreshPills() }
                refreshPills()
                providerRow.addView(pGemini)
                providerRow.addView(pGroq)
                providerRow.addView(pLocal)
                card.addView(providerRow)

                val geminiIn = makeInput(prefs.geminiKey, hint = "Google Gemini API Key", password = true)
                val groqIn = makeInput(prefs.groqKey, hint = "Groq API Key (enables Groq LLM + Whisper)", password = true)
                val localUrlIn = makeInput(prefs.localUrl, hint = "Local LAN URL (e.g. http://192.168.1.10:8081/v1/chat/completions)")
                val localModelIn = makeInput(prefs.localModel, hint = "Local Model ID")
                card.addView(geminiIn)
                card.addView(groqIn)
                card.addView(localUrlIn)
                card.addView(localModelIn)

                val btnRow = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
                btnRow.addView(makeButton("Save Keys", primary = true) {
                    prefs.geminiKey = geminiIn.text.toString()
                    prefs.groqKey = groqIn.text.toString()
                    prefs.localUrl = localUrlIn.text.toString()
                    prefs.localModel = localModelIn.text.toString()
                    testConnStatus.text = "Encrypted keys saved ✓"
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
                    setPadding(0, (8 * dp).toInt(), 0, 0)
                }
                card.addView(testConnStatus)
            })

            col.addView(makeCard("Keyboard Preferences") { card ->
                card.addView(makeToggleRow("Haptic key feedback", prefs.hapticsEnabled) { prefs.hapticsEnabled = it })
                card.addView(makeToggleRow("Key pop-up preview bubble", prefs.keyPopupEnabled) { prefs.keyPopupEnabled = it })
                card.addView(makeToggleRow("Double-space inserts period", prefs.doubleSpacePeriod) { prefs.doubleSpacePeriod = it })
            })

            col.addView(makeCard("Personal Dictionary") { card ->
                card.addView(TextView(this).apply {
                    text = "One protected name, brand, or term per line—preserved verbatim during rewrites."
                    setTextColor(Color.parseColor("#9EA3AE"))
                    setTextSize(TypedValue.COMPLEX_UNIT_SP, 12f)
                    setPadding(0, 0, 0, (8 * dp).toInt())
                })
                val dictIn = makeInput(prefs.dictionaryTerms.joinToString("\n"), hint = "Safetyper\nBengaluru\nIST", multiline = true)
                card.addView(dictIn)
                val dictStatus = TextView(this).apply {
                    setTextColor(Color.parseColor("#9EA3AE"))
                    setTextSize(TypedValue.COMPLEX_UNIT_SP, 11.5f)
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
            setPadding((16 * dp).toInt(), (16 * dp).toInt(), (16 * dp).toInt(), (24 * dp).toInt())
        }
        populate(col)
        return ScrollView(this).apply { addView(col) }
    }

    private fun makeToggleRow(label: String, initial: Boolean, onChange: (Boolean) -> Unit): LinearLayout {
        val dp = resources.displayMetrics.density
        var state = initial
        return LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(0, (4 * dp).toInt(), 0, (8 * dp).toInt())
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

    private fun makeCard(title: String, populate: (LinearLayout) -> Unit): LinearLayout {
        val dp = resources.displayMetrics.density
        return LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            background = roundedBg("#0F1116", "#222630", 12f)
            setPadding((14 * dp).toInt(), (14 * dp).toInt(), (14 * dp).toInt(), (14 * dp).toInt())
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = (14 * dp).toInt() }
            addView(TextView(this@MainActivity).apply {
                text = title
                setTextColor(Color.WHITE)
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 14.5f)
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
            background = roundedBg("#090A0D", "#252832", 9f)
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
            setPadding((13 * dp).toInt(), (8 * dp).toInt(), (13 * dp).toInt(), (8 * dp).toInt())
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
        btn.background = roundedBg(if (primary) "#FFFFFF" else "#181B22", if (primary) "#FFFFFF" else "#2E323E", 9f)
    }

    private fun dividerLine(): View = View(this).apply {
        setBackgroundColor(Color.parseColor("#1D202A"))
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

    private fun copyToClipboard(text: String) {
        val cm = getSystemService(CLIPBOARD_SERVICE) as ClipboardManager
        cm.setPrimaryClip(ClipData.newPlainText("Safetyper", text))
    }

    override fun onDestroy() {
        super.onDestroy()
        scope.cancel()
    }
}
