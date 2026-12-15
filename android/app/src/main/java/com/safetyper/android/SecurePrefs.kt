package com.safetyper.android

import android.content.Context
import android.content.SharedPreferences
import androidx.security.crypto.EncryptedSharedPreferences
import androidx.security.crypto.MasterKey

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
}
