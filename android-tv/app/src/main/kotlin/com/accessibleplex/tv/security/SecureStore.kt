package com.accessibleplex.tv.security

import android.content.Context
import android.content.SharedPreferences
import androidx.security.crypto.EncryptedSharedPreferences
import androidx.security.crypto.MasterKey
import com.accessibleplex.tv.data.TvAppSettings
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import java.util.UUID

class SecureStore(context: Context) {
    private val prefs: SharedPreferences = createEncryptedPrefs(context)
    private val json = Json { ignoreUnknownKeys = true; encodeDefaults = true }

    var authToken: String
        get() = prefs.getString(KEY_TOKEN, "") ?: ""
        set(value) = prefs.edit().putString(KEY_TOKEN, value).apply()

    var username: String
        get() = prefs.getString(KEY_USERNAME, "") ?: ""
        set(value) = prefs.edit().putString(KEY_USERNAME, value).apply()

    var email: String
        get() = prefs.getString(KEY_EMAIL, "") ?: ""
        set(value) = prefs.edit().putString(KEY_EMAIL, value).apply()

    val clientIdentifier: String
        get() {
            val existing = prefs.getString(KEY_CLIENT_ID, null)
            if (!existing.isNullOrBlank()) return existing
            val created = "accessible-plex-tv-${UUID.randomUUID()}"
            prefs.edit().putString(KEY_CLIENT_ID, created).apply()
            return created
        }

    var geminiApiKey: String
        get() = prefs.getString(KEY_GEMINI, "") ?: ""
        set(value) = prefs.edit().putString(KEY_GEMINI, value.trim()).apply()

    var claudeApiKey: String
        get() = prefs.getString(KEY_CLAUDE, "") ?: ""
        set(value) = prefs.edit().putString(KEY_CLAUDE, value.trim()).apply()

    var openAiApiKey: String
        get() = prefs.getString(KEY_OPENAI, "") ?: ""
        set(value) = prefs.edit().putString(KEY_OPENAI, value.trim()).apply()

    fun loadSettings(): TvAppSettings {
        val raw = prefs.getString(KEY_SETTINGS, null) ?: return TvAppSettings()
        return runCatching { json.decodeFromString<TvAppSettings>(raw) }.getOrDefault(TvAppSettings())
    }

    fun saveSettings(settings: TvAppSettings) {
        prefs.edit().putString(KEY_SETTINGS, json.encodeToString(settings)).apply()
    }

    fun clearCredentials() {
        prefs.edit()
            .remove(KEY_TOKEN)
            .remove(KEY_USERNAME)
            .remove(KEY_EMAIL)
            .apply()
    }

    fun clearAiKeys() {
        prefs.edit()
            .remove(KEY_GEMINI)
            .remove(KEY_CLAUDE)
            .remove(KEY_OPENAI)
            .apply()
    }

    private fun createEncryptedPrefs(context: Context): SharedPreferences {
        return try {
            val masterKey = MasterKey.Builder(context)
                .setKeyScheme(MasterKey.KeyScheme.AES256_GCM)
                .build()
            EncryptedSharedPreferences.create(
                context,
                "accessible_plex_tv_secure",
                masterKey,
                EncryptedSharedPreferences.PrefKeyEncryptionScheme.AES256_SIV,
                EncryptedSharedPreferences.PrefValueEncryptionScheme.AES256_GCM
            )
        } catch (_: Exception) {
            context.getSharedPreferences("accessible_plex_tv_fallback", Context.MODE_PRIVATE)
        }
    }

    companion object {
        private const val KEY_TOKEN = "plex_token"
        private const val KEY_USERNAME = "plex_username"
        private const val KEY_EMAIL = "plex_email"
        private const val KEY_CLIENT_ID = "plex_client_id"
        private const val KEY_GEMINI = "gemini_api_key"
        private const val KEY_CLAUDE = "claude_api_key"
        private const val KEY_OPENAI = "openai_api_key"
        private const val KEY_SETTINGS = "app_settings_json"

        private val TOKEN_REGEX = Regex(
            """(X-Plex-Token[=:]\s*|sk-[A-Za-z0-9_-]{8,}|AIza[A-Za-z0-9_-]{12,}|Bearer\s+)[^\s&"']+""",
            RegexOption.IGNORE_CASE
        )

        fun redactSensitiveText(input: String?): String {
            if (input.isNullOrBlank()) return ""
            return TOKEN_REGEX.replace(input, "$1[REDACTED]")
        }
    }
}
