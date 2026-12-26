package com.accessibleplex.tv.plex

import com.accessibleplex.tv.data.PlexConnection
import com.accessibleplex.tv.data.PlexServer
import com.accessibleplex.tv.plex.PlexHttp.withPlexHeaders
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.awaitAll
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.intOrNull
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.longOrNull
import okhttp3.Request

class PlexServerService(private val clientId: String) {
    private val json = Json { ignoreUnknownKeys = true }

    suspend fun discoverServers(accountToken: String, allowInsecureLanHttp: Boolean): List<PlexServer> =
        withContext(Dispatchers.IO) {
            val req = Request.Builder()
                .url("https://plex.tv/api/v2/resources?includeHttps=1&includeRelay=1&includeIPv6=1")
                .withPlexHeaders(clientId, accountToken)
                .get()
                .build()

            val servers = PlexHttp.client.newCall(req).execute().use { resp ->
                check(resp.isSuccessful) { "Failed to load Plex servers (HTTP ${resp.code})." }
                parseResourcesJson(resp.body?.string().orEmpty(), accountToken)
            }

            coroutineScope {
                servers.map { server ->
                    async { probeServer(server, allowInsecureLanHttp) }
                }.awaitAll()
            }.sortedWith(compareByDescending<PlexServer> { it.isReachable }.thenByDescending { it.owned }.thenBy { it.name })
        }

    fun parseResourcesJson(body: String, fallbackToken: String): List<PlexServer> {
        val arr = json.parseToJsonElement(body).jsonArray
        return arr.mapNotNull { elem ->
            val obj = elem.jsonObject
            val provides = obj["provides"]?.jsonPrimitive?.content ?: ""
            if (!provides.contains("server", ignoreCase = true)) return@mapNotNull null
            val name = obj["name"]?.jsonPrimitive?.content ?: "Plex Server"
            val cid = obj["clientIdentifier"]?.jsonPrimitive?.content ?: return@mapNotNull null
            val owned = obj["owned"]?.jsonPrimitive?.booleanOrNull ?: false
            val token = obj["accessToken"]?.jsonPrimitive?.content?.takeIf { it.isNotBlank() && it != "null" } ?: fallbackToken
            val sourceTitle = obj["sourceTitle"]?.jsonPrimitive?.content ?: ""
            val lastSeen = obj["lastSeenAt"]?.jsonPrimitive?.longOrNull ?: 0L
            val conns = obj["connections"]?.jsonArray?.mapNotNull { cElem ->
                val c = cElem.jsonObject
                val uri = c["uri"]?.jsonPrimitive?.content ?: return@mapNotNull null
                PlexConnection(
                    protocol = c["protocol"]?.jsonPrimitive?.content ?: "https",
                    address = c["address"]?.jsonPrimitive?.content ?: "",
                    port = c["port"]?.jsonPrimitive?.intOrNull ?: 32400,
                    uri = uri.trimEnd('/'),
                    local = c["local"]?.jsonPrimitive?.booleanOrNull ?: false,
                    relay = c["relay"]?.jsonPrimitive?.booleanOrNull ?: false
                )
            }.orEmpty()

            PlexServer(
                name = name,
                clientIdentifier = cid,
                owned = owned,
                accessToken = token,
                sourceTitle = sourceTitle,
                lastSeenAtEpoch = lastSeen,
                connections = conns
            )
        }
    }

    fun prioritizeConnections(connections: List<PlexConnection>, allowInsecureLanHttp: Boolean): List<PlexConnection> {
        return connections
            .filter { c ->
                c.protocol.equals("https", ignoreCase = true) ||
                    (allowInsecureLanHttp && c.local && c.protocol.equals("http", ignoreCase = true))
            }
            .sortedBy { c ->
                when {
                    c.protocol.equals("https", true) && c.local && !c.relay -> 0
                    c.protocol.equals("https", true) && !c.local && !c.relay -> 1
                    c.protocol.equals("https", true) && c.relay -> 2
                    else -> 3
                }
            }
    }

    private fun probeServer(server: PlexServer, allowInsecureLanHttp: Boolean): PlexServer {
        val candidates = prioritizeConnections(server.connections, allowInsecureLanHttp)
        for (conn in candidates) {
            val req = Request.Builder()
                .url("${conn.uri}/identity")
                .withPlexHeaders(clientId, server.accessToken)
                .get()
                .build()
            val ok = runCatching {
                PlexHttp.probeClient.newCall(req).execute().use { it.isSuccessful }
            }.getOrDefault(false)
            if (ok) {
                server.activeUri = conn.uri
                server.isReachable = true
                return server
            }
        }
        server.isReachable = false
        return server
    }
}
