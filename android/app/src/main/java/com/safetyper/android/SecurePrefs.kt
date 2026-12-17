package com.safetyper.android

import android.content.Context
import android.content.SharedPreferences
import androidx.security.crypto.EncryptedSharedPreferences
import androidx.security.crypto.MasterKey
import org.json.JSONArray
import org.json.JSONObject

enum class AiProvider { GEMINI, GROQ, LOCAL }

enum class ToneMode(val label: String) {
    AUTO("Auto"),
    CASUAL("Casual"),
    BALANCED("Balanced"),
    PROFESSIONAL("Professional"),
    CONCISE("Concise");

    fun next(): ToneMode = entries[(ordinal + 1) % entries.size]
}

data class VoiceProfile(
    val name: String = "",
    val role: String = "",
    val signOff: String = "",
    val styleRules: String = ""
) {
    fun buildGuidance(includeSignOff: Boolean): String {
        val parts = mutableListOf<String>()
        if (name.isNotBlank()) parts.add("Writer's name: ${name.trim()}.")
        if (role.isNotBlank()) parts.add("Writer's role: ${role.trim()}.")
        if (includeSignOff && signOff.isNotBlank()) {
            parts.add("Preferred email sign-off (placed after a blank line with closing and name on separate lines, e.g. 'Best,\\nName'): ${signOff.trim()}.")
        }
        if (styleRules.isNotBlank()) parts.add("Personal style rules: ${styleRules.trim()}")
        return if (parts.isEmpty()) "" else " Writer voice profile: ${parts.joinToString(" ")}"
    }
}

data class HistoryItem(
    val timestamp: Long,
    val action: String,
    val provider: String,
    val elapsedMs: Long,
    val original: String,
    val result: String
)

class SecurePrefs(context: Context) {
    private val prefs: SharedPreferences = try {
        val masterKey = MasterKey.Builder(context)
            .setKeyScheme(MasterKey.KeyScheme.AES256_GCM)
            .build()
        EncryptedSharedPreferences.create(
            context,
            "safetyper_secure_prefs",
            masterKey,
            EncryptedSharedPreferences.PrefKeyEncryptionScheme.AES256_SIV,
            EncryptedSharedPreferences.PrefValueEncryptionScheme.AES256_GCM
        )
    } catch (_: Exception) {
        context.getSharedPreferences("safetyper_prefs_fallback", Context.MODE_PRIVATE)
    }

    var provider: AiProvider
        get() = AiProvider.entries.firstOrNull { it.name == prefs.getString("provider", "GEMINI") }
            ?: AiProvider.GEMINI
        set(value) = prefs.edit().putString("provider", value.name).apply()

    var tone: ToneMode
        get() = ToneMode.entries.firstOrNull { it.name == prefs.getString("tone", "AUTO") }
            ?: ToneMode.AUTO
        set(value) = prefs.edit().putString("tone", value.name).apply()

    var geminiKey: String
        get() = prefs.getString("gemini_key", "") ?: ""
        set(value) = prefs.edit().putString("gemini_key", value.trim()).apply()

    var groqKey: String
        get() = prefs.getString("groq_key", "") ?: ""
        set(value) = prefs.edit().putString("groq_key", value.trim()).apply()

    var localUrl: String
        get() = prefs.getString("local_url", "http://192.168.1.10:8081/v1/chat/completions")
            ?: "http://192.168.1.10:8081/v1/chat/completions"
        set(value) = prefs.edit().putString("local_url", value.trim()).apply()

    var localModel: String
        get() = prefs.getString("local_model", "local-model") ?: "local-model"
        set(value) = prefs.edit().putString("local_model", value.trim()).apply()

    var activeVoiceModel: String
        get() = prefs.getString("active_voice_model", "moonshine-tiny") ?: "moonshine-tiny"
        set(value) = prefs.edit().putString("active_voice_model", value.trim()).apply()

    var hapticsEnabled: Boolean
        get() = prefs.getBoolean("kb_haptics", true)
        set(value) = prefs.edit().putBoolean("kb_haptics", value).apply()

    var keyPopupEnabled: Boolean
        get() = prefs.getBoolean("kb_popup", true)
        set(value) = prefs.edit().putBoolean("kb_popup", value).apply()

    var doubleSpacePeriod: Boolean
        get() = prefs.getBoolean("kb_double_space", true)
        set(value) = prefs.edit().putBoolean("kb_double_space", value).apply()

    var dictionaryTerms: List<String>
        get() = (prefs.getString("dictionary_terms", "") ?: "")
            .split('\n')
            .map { it.trim() }
            .filter { it.isNotEmpty() }
        set(value) = prefs.edit().putString("dictionary_terms", value.joinToString("\n")).apply()

    var voiceProfile: VoiceProfile
        get() = VoiceProfile(
            name = prefs.getString("vp_name", "") ?: "",
            role = prefs.getString("vp_role", "") ?: "",
            signOff = prefs.getString("vp_signoff", "") ?: "",
            styleRules = prefs.getString("vp_rules", "") ?: ""
        )
        set(value) = prefs.edit()
            .putString("vp_name", value.name.trim())
            .putString("vp_role", value.role.trim())
            .putString("vp_signoff", value.signOff.trim())
            .putString("vp_rules", value.styleRules.trim())
            .apply()

    fun getHistory(): List<HistoryItem> {
        val raw = prefs.getString("rewrite_history_json", "") ?: return emptyList()
        if (raw.isBlank()) return emptyList()
        return try {
            val arr = JSONArray(raw)
            val list = ArrayList<HistoryItem>(arr.length())
            for (i in 0 until arr.length()) {
                val o = arr.getJSONObject(i)
                list.add(
                    HistoryItem(
                        timestamp = o.optLong("ts", 0L),
                        action = o.optString("action", "Rewrite"),
                        provider = o.optString("provider", ""),
                        elapsedMs = o.optLong("ms", 0L),
                        original = o.optString("orig", ""),
                        result = o.optString("res", "")
                    )
                )
            }
            list
        } catch (_: Exception) {
            emptyList()
        }
    }

    fun addHistory(action: String, elapsedMs: Long, original: String, result: String) {
        if (result.isBlank()) return
        val current = getHistory().toMutableList()
        current.add(0, HistoryItem(System.currentTimeMillis(), action, provider.name, elapsedMs, original, result))
        val trimmed = current.take(50)
        val arr = JSONArray()
        for (item in trimmed) {
            arr.put(
                JSONObject()
                    .put("ts", item.timestamp)
                    .put("action", item.action)
                    .put("provider", item.provider)
                    .put("ms", item.elapsedMs)
                    .put("orig", item.original)
                    .put("res", item.result)
            )
        }
        prefs.edit().putString("rewrite_history_json", arr.toString()).apply()
    }

    fun clearHistory() {
        prefs.edit().remove("rewrite_history_json").apply()
    }
}
