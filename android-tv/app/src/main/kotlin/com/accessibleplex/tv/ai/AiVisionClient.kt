package com.accessibleplex.tv.ai

import android.util.Base64
import com.accessibleplex.tv.data.AiProvider
import com.accessibleplex.tv.plex.PlexHttp
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.buildJsonArray
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonArray
import kotlinx.serialization.json.putJsonObject
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody

class AiVisionClient {
    private val json = Json { ignoreUnknownKeys = true }
    private val jsonMedia = "application/json; charset=utf-8".toMediaType()

    private val systemPrompt =
        "You are a concise, natural audio describer for blind viewers watching a movie or TV show. " +
            "Describe only the key visual action, expressions, and setting in 1 short sentence (max 22 words). " +
            "Do not say 'I see' or 'In this image'."

    suspend fun describeFrame(
        provider: AiProvider,
        jpegBytes: ByteArray,
        apiKey: String,
        companionEndpointUrl: String
    ): String? = withContext(Dispatchers.IO) {
        val b64 = Base64.encodeToString(jpegBytes, Base64.NO_WRAP)
        when (provider) {
            AiProvider.WINDOWS_PC_COMPANION -> callOpenAiCompatible(companionEndpointUrl, apiKey, "local", b64)
            AiProvider.OPENAI_GPT -> callOpenAiCompatible("https://api.openai.com/v1/chat/completions", apiKey, "gpt-4o-mini", b64)
            AiProvider.GOOGLE_GEMINI -> callGemini(apiKey, b64)
            AiProvider.ANTHROPIC_CLAUDE -> callClaude(apiKey, b64)
        }
    }

    private fun callOpenAiCompatible(url: String, apiKey: String, model: String, b64Jpeg: String): String? {
        if (url.isBlank()) return null
        val payload = buildJsonObject {
            put("model", model)
            put("max_tokens", 80)
            putJsonArray("messages") {
                add(buildJsonObject {
                    put("role", "system")
                    put("content", systemPrompt)
                })
                add(buildJsonObject {
                    put("role", "user")
                    putJsonArray("content") {
                        add(buildJsonObject {
                            put("type", "text")
                            put("text", "Describe the current scene concisely.")
                        })
                        add(buildJsonObject {
                            put("type", "image_url")
                            putJsonObject("image_url") {
                                put("url", "data:image/jpeg;base64,$b64Jpeg")
                            }
                        })
                    }
                })
            }
        }
        val reqBuilder = Request.Builder()
            .url(url)
            .post(payload.toString().toRequestBody(jsonMedia))
        if (apiKey.isNotBlank()) reqBuilder.header("Authorization", "Bearer $apiKey")
        return PlexHttp.client.newCall(reqBuilder.build()).execute().use { resp ->
            if (!resp.isSuccessful) return@use null
            parseOpenAiResponse(resp.body?.string().orEmpty())
        }
    }

    private fun callGemini(apiKey: String, b64Jpeg: String): String? {
        if (apiKey.isBlank()) return null
        val payload = buildJsonObject {
            putJsonArray("contents") {
                add(buildJsonObject {
                    putJsonArray("parts") {
                        add(buildJsonObject { put("text", systemPrompt) })
                        add(buildJsonObject {
                            putJsonObject("inline_data") {
                                put("mime_type", "image/jpeg")
                                put("data", b64Jpeg)
                            }
                        })
                    }
                })
            }
        }
        val url = "https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent"
        val req = Request.Builder()
            .url(url)
            .header("x-goog-api-key", apiKey)
            .post(payload.toString().toRequestBody(jsonMedia))
            .build()
        return PlexHttp.client.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) return@use null
            parseGeminiResponse(resp.body?.string().orEmpty())
        }
    }

    private fun callClaude(apiKey: String, b64Jpeg: String): String? {
        if (apiKey.isBlank()) return null
        val payload = buildJsonObject {
            put("model", "claude-sonnet-4-5")
            put("max_tokens", 80)
            put("system", systemPrompt)
            putJsonArray("messages") {
                add(buildJsonObject {
                    put("role", "user")
                    putJsonArray("content") {
                        add(buildJsonObject {
                            put("type", "image")
                            putJsonObject("source") {
                                put("type", "base64")
                                put("media_type", "image/jpeg")
                                put("data", b64Jpeg)
                            }
                        })
                        add(buildJsonObject {
                            put("type", "text")
                            put("text", "Describe the current scene concisely.")
                        })
                    }
                })
            }
        }
        val req = Request.Builder()
            .url("https://api.anthropic.com/v1/messages")
            .header("x-api-key", apiKey)
            .header("anthropic-version", "2023-06-01")
            .post(payload.toString().toRequestBody(jsonMedia))
            .build()
        return PlexHttp.client.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) return@use null
            parseClaudeResponse(resp.body?.string().orEmpty())
        }
    }

    fun parseOpenAiResponse(body: String): String? = runCatching {
        json.parseToJsonElement(body).jsonObject["choices"]?.jsonArray
            ?.firstOrNull()?.jsonObject?.get("message")?.jsonObject?.get("content")
            ?.jsonPrimitive?.content?.trim()?.takeIf { it.isNotBlank() }
    }.getOrNull()

    fun parseGeminiResponse(body: String): String? = runCatching {
        json.parseToJsonElement(body).jsonObject["candidates"]?.jsonArray
            ?.firstOrNull()?.jsonObject?.get("content")?.jsonObject?.get("parts")?.jsonArray
            ?.firstOrNull()?.jsonObject?.get("text")?.jsonPrimitive?.content?.trim()?.takeIf { it.isNotBlank() }
    }.getOrNull()

    fun parseClaudeResponse(body: String): String? = runCatching {
        json.parseToJsonElement(body).jsonObject["content"]?.jsonArray
            ?.firstOrNull()?.jsonObject?.get("text")?.jsonPrimitive?.content?.trim()?.takeIf { it.isNotBlank() }
    }.getOrNull()

    companion object {
        fun computeByteDifference(a: ByteArray, b: ByteArray): Double {
            if (a.isEmpty() || b.isEmpty()) return 1.0
            val len = minOf(a.size, b.size)
            val step = (len / 256).coerceAtLeast(1)
            var diff = 0.0
            var count = 0
            var i = 0
            while (i < len) {
                diff += kotlin.math.abs((a[i].toInt() and 0xFF) - (b[i].toInt() and 0xFF)) / 255.0
                count++
                i += step
            }
            return if (count == 0) 0.0 else diff / count
        }
    }
}
