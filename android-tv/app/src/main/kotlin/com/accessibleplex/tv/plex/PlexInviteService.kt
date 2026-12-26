package com.accessibleplex.tv.plex

import com.accessibleplex.tv.data.AcceptedShare
import com.accessibleplex.tv.data.PendingServerInvite
import com.accessibleplex.tv.plex.PlexHttp.withPlexHeaders
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody

class PlexInviteService(private val clientId: String) {
    private val json = Json { ignoreUnknownKeys = true }

    suspend fun getReceivedPendingInvites(accountToken: String): List<PendingServerInvite> =
        withContext(Dispatchers.IO) {
            val req = Request.Builder()
                .url("https://plex.tv/api/v2/shared_servers/invites/received/pending")
                .withPlexHeaders(clientId, accountToken)
                .get()
                .build()
            PlexHttp.client.newCall(req).execute().use { resp ->
                if (!resp.isSuccessful) return@withContext emptyList()
                parsePendingInvitesJson(resp.body?.string().orEmpty())
            }
        }

    fun parsePendingInvitesJson(body: String): List<PendingServerInvite> {
        val arr = runCatching { json.parseToJsonElement(body).jsonArray }.getOrNull() ?: return emptyList()
        return arr.mapNotNull { elem ->
            val o = elem.jsonObject
            val id = o["id"]?.jsonPrimitive?.content ?: return@mapNotNull null
            val owner = o["owner"]?.jsonObject
            val serverName = o["machineName"]?.jsonPrimitive?.content
                ?: o["name"]?.jsonPrimitive?.content
                ?: owner?.get("title")?.jsonPrimitive?.content?.let { "$it's Server" }
                ?: "Plex Server"
            PendingServerInvite(
                id = id,
                serverName = serverName,
                ownerName = owner?.get("username")?.jsonPrimitive?.content
                    ?: owner?.get("title")?.jsonPrimitive?.content
                    ?: "Plex Friend",
                ownerEmail = owner?.get("email")?.jsonPrimitive?.content ?: "",
                machineIdentifier = o["machineIdentifier"]?.jsonPrimitive?.content ?: ""
            )
        }
    }

    suspend fun acceptInvite(accountToken: String, inviteId: String): Boolean = withContext(Dispatchers.IO) {
        val req = Request.Builder()
            .url("https://plex.tv/api/v2/shared_servers/invites/received/$inviteId/accept")
            .withPlexHeaders(clientId, accountToken)
            .post("".toRequestBody())
            .build()
        runCatching { PlexHttp.client.newCall(req).execute().use { it.isSuccessful } }.getOrDefault(false)
    }

    suspend fun declineInvite(accountToken: String, inviteId: String): Boolean = withContext(Dispatchers.IO) {
        val req = Request.Builder()
            .url("https://plex.tv/api/v2/shared_servers/invites/received/$inviteId")
            .withPlexHeaders(clientId, accountToken)
            .delete()
            .build()
        runCatching { PlexHttp.client.newCall(req).execute().use { it.isSuccessful } }.getOrDefault(false)
    }

    suspend fun getAcceptedShares(accountToken: String): List<AcceptedShare> = withContext(Dispatchers.IO) {
        val req = Request.Builder()
            .url("https://plex.tv/api/v2/shared_servers/accepted")
            .withPlexHeaders(clientId, accountToken)
            .get()
            .build()
        PlexHttp.client.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) return@withContext emptyList()
            val arr = runCatching { json.parseToJsonElement(resp.body?.string().orEmpty()).jsonArray }.getOrNull() ?: return@withContext emptyList()
            arr.mapNotNull { elem ->
                val o = elem.jsonObject
                val id = o["id"]?.jsonPrimitive?.content ?: return@mapNotNull null
                val serverName = o["machineName"]?.jsonPrimitive?.content ?: o["name"]?.jsonPrimitive?.content ?: "Plex Server"
                val owned = o["owned"]?.jsonPrimitive?.booleanOrNull ?: false
                val userObj = if (owned) o["invited"]?.jsonObject else o["owner"]?.jsonObject
                AcceptedShare(
                    id = id,
                    serverName = serverName,
                    username = userObj?.get("username")?.jsonPrimitive?.content ?: userObj?.get("title")?.jsonPrimitive?.content ?: "Friend",
                    owned = owned
                )
            }
        }
    }
}
