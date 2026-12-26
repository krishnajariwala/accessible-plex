package com.accessibleplex.tv.plex

import com.accessibleplex.tv.data.PlexHomeUser
import com.accessibleplex.tv.data.PlexPin
import com.accessibleplex.tv.data.PlexUser
import com.accessibleplex.tv.plex.PlexHttp.withPlexHeaders
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.longOrNull
import okhttp3.FormBody
import okhttp3.Request
import java.net.URLEncoder

class PlexAuthService(private val clientId: String) {
    private val json = Json { ignoreUnknownKeys = true }

    suspend fun createPin(): PlexPin = withContext(Dispatchers.IO) {
        // Use standard /api/v2/pins (without strong=true) so Plex returns a short 4-character plex.tv/link TV code.
        val req = Request.Builder()
            .url("https://plex.tv/api/v2/pins")
            .withPlexHeaders(clientId)
            .post(FormBody.Builder().build())
            .build()

        PlexHttp.client.newCall(req).execute().use { resp ->
            val body = resp.body?.string().orEmpty()
            check(resp.isSuccessful) { "Could not create Plex sign-in PIN (HTTP ${resp.code})." }
            val obj = json.parseToJsonElement(body).jsonObject
            val id = obj["id"]?.jsonPrimitive?.longOrNull ?: error("Missing PIN id")
            val code = obj["code"]?.jsonPrimitive?.content ?: error("Missing PIN code")
            PlexPin(id = id, code = code, authUrl = "https://plex.tv/link")
        }
    }

    suspend fun pollPin(pinId: Long): String? = withContext(Dispatchers.IO) {
        val req = Request.Builder()
            .url("https://plex.tv/api/v2/pins/$pinId")
            .withPlexHeaders(clientId)
            .get()
            .build()

        PlexHttp.client.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) return@withContext null
            val obj = json.parseToJsonElement(resp.body?.string().orEmpty()).jsonObject
            val token = obj["authToken"]?.jsonPrimitive?.content
            token?.takeIf { it.isNotBlank() && it != "null" }
        }
    }

    suspend fun getUser(authToken: String): PlexUser? = withContext(Dispatchers.IO) {
        val req = Request.Builder()
            .url("https://plex.tv/api/v2/user")
            .withPlexHeaders(clientId, authToken)
            .get()
            .build()

        PlexHttp.client.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) return@withContext null
            val obj = json.parseToJsonElement(resp.body?.string().orEmpty()).jsonObject
            PlexUser(
                username = obj["username"]?.jsonPrimitive?.content
                    ?: obj["title"]?.jsonPrimitive?.content
                    ?: "Plex User",
                email = obj["email"]?.jsonPrimitive?.content ?: "",
                thumb = obj["thumb"]?.jsonPrimitive?.content ?: ""
            )
        }
    }

    suspend fun getHomeUsers(authToken: String): List<PlexHomeUser> = withContext(Dispatchers.IO) {
        val req = Request.Builder()
            .url("https://plex.tv/api/v2/home/users")
            .withPlexHeaders(clientId, authToken)
            .get()
            .build()

        PlexHttp.client.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) return@withContext emptyList()
            val root = json.parseToJsonElement(resp.body?.string().orEmpty()).jsonObject
            val arr = root["users"]?.jsonArray ?: return@withContext emptyList()
            arr.mapNotNull { elem ->
                val u = elem.jsonObject
                val uuid = u["uuid"]?.jsonPrimitive?.content ?: return@mapNotNull null
                PlexHomeUser(
                    uuid = uuid,
                    title = u["title"]?.jsonPrimitive?.content ?: "",
                    username = u["username"]?.jsonPrimitive?.content ?: "",
                    isProtected = u["protected"]?.jsonPrimitive?.booleanOrNull ?: false
                )
            }
        }
    }

    suspend fun switchHomeUser(authToken: String, uuid: String, pin: String?): String? = withContext(Dispatchers.IO) {
        val form = FormBody.Builder()
        if (!pin.isNullOrBlank()) form.add("pin", pin)
        val req = Request.Builder()
            .url("https://plex.tv/api/v2/home/users/$uuid/switch")
            .withPlexHeaders(clientId, authToken)
            .post(form.build())
            .build()

        PlexHttp.client.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) return@withContext null
            val obj = json.parseToJsonElement(resp.body?.string().orEmpty()).jsonObject
            obj["authToken"]?.jsonPrimitive?.content?.takeIf { it.isNotBlank() }
        }
    }
}
