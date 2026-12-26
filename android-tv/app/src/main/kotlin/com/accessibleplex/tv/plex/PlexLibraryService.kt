package com.accessibleplex.tv.plex

import com.accessibleplex.tv.data.PlexLibrarySection
import com.accessibleplex.tv.data.PlexMarker
import com.accessibleplex.tv.data.PlexMediaItem
import com.accessibleplex.tv.data.PlexMediaVersion
import com.accessibleplex.tv.data.PlexPart
import com.accessibleplex.tv.data.PlexPlaylist
import com.accessibleplex.tv.data.PlexServer
import com.accessibleplex.tv.data.PlexStream
import com.accessibleplex.tv.plex.PlexHttp.withPlexHeaders
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.awaitAll
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.doubleOrNull
import kotlinx.serialization.json.intOrNull
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.longOrNull
import okhttp3.Request
import java.net.URLEncoder

class PlexLibraryService(private val clientId: String) {
    private val json = Json { ignoreUnknownKeys = true }

    suspend fun getSections(server: PlexServer): List<PlexLibrarySection> = withContext(Dispatchers.IO) {
        if (!server.isReachable || server.activeUri.isBlank()) return@withContext emptyList()
        val body = getJson(server, "/library/sections") ?: return@withContext emptyList()
        val dirs = mediaContainer(body)?.get("Directory")?.jsonArray ?: return@withContext emptyList()
        val sections = dirs.mapNotNull { elem ->
            val d = elem.jsonObject
            val key = d["key"]?.jsonPrimitive?.content ?: return@mapNotNull null
            PlexLibrarySection(
                key = key,
                title = d["title"]?.jsonPrimitive?.content ?: "Library",
                type = d["type"]?.jsonPrimitive?.content ?: "movie",
                server = server
            )
        }
        server.libraries = sections
        sections
    }

    suspend fun getUnifiedContinueWatching(servers: List<PlexServer>): List<PlexMediaItem> =
        coroutineScope {
            servers.filter { it.isReachable }.map { server ->
                async(Dispatchers.IO) {
                    val body = getJson(server, "/library/onDeck?X-Plex-Container-Size=25") ?: return@async emptyList()
                    parseMetadataList(body, server)
                }
            }.awaitAll().flatten()
        }

    suspend fun getUnifiedRecentlyAdded(servers: List<PlexServer>): List<PlexMediaItem> =
        coroutineScope {
            servers.filter { it.isReachable }.map { server ->
                async(Dispatchers.IO) {
                    val body = getJson(server, "/library/recentlyAdded?X-Plex-Container-Size=25") ?: return@async emptyList()
                    parseMetadataList(body, server)
                }
            }.awaitAll().flatten()
        }

    suspend fun getSectionItems(
        server: PlexServer,
        sectionKey: String,
        sort: String = "titleSort:asc",
        unwatchedOnly: Boolean = false
    ): List<PlexMediaItem> = withContext(Dispatchers.IO) {
        val extra = if (unwatchedOnly) "&unwatched=1" else ""
        val path = "/library/sections/$sectionKey/all?sort=${URLEncoder.encode(sort, "UTF-8")}&X-Plex-Container-Size=200$extra"
        val body = getJson(server, path) ?: return@withContext emptyList()
        parseMetadataList(body, server)
    }

    suspend fun getCollections(server: PlexServer, sectionKey: String): List<PlexMediaItem> = withContext(Dispatchers.IO) {
        val body = getJson(server, "/library/sections/$sectionKey/collections") ?: return@withContext emptyList()
        parseMetadataList(body, server)
    }

    suspend fun getPlaylists(servers: List<PlexServer>): List<PlexPlaylist> = coroutineScope {
        servers.filter { it.isReachable }.map { server ->
            async(Dispatchers.IO) {
                val body = getJson(server, "/playlists") ?: return@async emptyList()
                val arr = mediaContainer(body)?.get("Metadata")?.jsonArray ?: return@async emptyList()
                arr.mapNotNull { elem ->
                    val o = elem.jsonObject
                    val rk = o["ratingKey"]?.jsonPrimitive?.content ?: return@mapNotNull null
                    PlexPlaylist(
                        ratingKey = rk,
                        key = o["key"]?.jsonPrimitive?.content ?: "/playlists/$rk/items",
                        title = o["title"]?.jsonPrimitive?.content ?: "Playlist",
                        playlistType = o["playlistType"]?.jsonPrimitive?.content ?: "video",
                        leafCount = o["leafCount"]?.jsonPrimitive?.intOrNull ?: 0,
                        server = server
                    )
                }
            }
        }.awaitAll().flatten()
    }

    suspend fun getFullMetadata(server: PlexServer, ratingKey: String): PlexMediaItem? = withContext(Dispatchers.IO) {
        val body = getJson(server, "/library/metadata/$ratingKey?includeMarkers=1&includeConcerts=0") ?: return@withContext null
        parseMetadataList(body, server).firstOrNull()
    }

    suspend fun getChildren(server: PlexServer, ratingKey: String): List<PlexMediaItem> = withContext(Dispatchers.IO) {
        val body = getJson(server, "/library/metadata/$ratingKey/children") ?: return@withContext emptyList()
        parseMetadataList(body, server)
    }

    suspend fun getCollectionItems(server: PlexServer, ratingKey: String): List<PlexMediaItem> = withContext(Dispatchers.IO) {
        val body = getJson(server, "/library/collections/$ratingKey/children") ?: return@withContext emptyList()
        parseMetadataList(body, server)
    }

    suspend fun getPlaylistItems(playlist: PlexPlaylist): List<PlexMediaItem> = withContext(Dispatchers.IO) {
        val body = getJson(playlist.server, playlist.key) ?: return@withContext emptyList()
        parseMetadataList(body, playlist.server)
    }

    suspend fun searchAllServers(servers: List<PlexServer>, query: String): List<PlexMediaItem> =
        coroutineScope {
            val encoded = URLEncoder.encode(query.trim(), "UTF-8")
            servers.filter { it.isReachable }.map { server ->
                async(Dispatchers.IO) {
                    val body = getJson(server, "/hubs/search?query=$encoded&limit=15") ?: return@async emptyList()
                    val hubs = mediaContainer(body)?.get("Hub")?.jsonArray ?: return@async emptyList()
                    hubs.flatMap { hub ->
                        val meta = hub.jsonObject["Metadata"]?.jsonArray ?: return@flatMap emptyList()
                        meta.mapNotNull { parseMetadataObject(it.jsonObject, server) }
                    }
                }
            }.awaitAll().flatten()
        }

    suspend fun setWatchedState(server: PlexServer, ratingKey: String, watched: Boolean): Boolean =
        withContext(Dispatchers.IO) {
            val action = if (watched) "scrobble" else "unscrobble"
            val url = "${server.activeUri}/:/$action?identifier=com.plexapp.plugins.library&key=$ratingKey"
            val req = Request.Builder().url(url).withPlexHeaders(clientId, server.accessToken).get().build()
            runCatching { PlexHttp.client.newCall(req).execute().use { it.isSuccessful } }.getOrDefault(false)
        }

    suspend fun reportTimeline(
        server: PlexServer,
        item: PlexMediaItem,
        state: String,
        timeMs: Long,
        durationMs: Long
    ) = withContext(Dispatchers.IO) {
        if (!server.isReachable || server.activeUri.isBlank()) return@withContext
        val url = buildTimelineUrl(server.activeUri, item.ratingKey, item.key, state, timeMs, durationMs)
        val req = Request.Builder().url(url).withPlexHeaders(clientId, server.accessToken).get().build()
        runCatching { PlexHttp.client.newCall(req).execute().close() }
    }

    suspend fun checkShowHasAudioDescription(server: PlexServer, showRatingKey: String): Boolean =
        withContext(Dispatchers.IO) {
            val seasons = getChildren(server, showRatingKey)
            val firstSeason = seasons.firstOrNull { it.type == "season" && it.index > 0 } ?: seasons.firstOrNull() ?: return@withContext false
            val episodes = getChildren(server, firstSeason.ratingKey)
            val firstEp = episodes.firstOrNull() ?: return@withContext false
            val full = getFullMetadata(server, firstEp.ratingKey) ?: return@withContext false
            full.hasAudioDescription
        }

    fun buildDirectPlayUrl(server: PlexServer, part: PlexPart): String =
        "${server.activeUri}${part.key}"

    fun buildPosterUrl(server: PlexServer, path: String, width: Int = 340, height: Int = 510): String {
        if (path.isBlank() || !server.isReachable || server.activeUri.isBlank()) return ""
        val encodedPath = URLEncoder.encode(path, "UTF-8")
        return "${server.activeUri}/photo/:/transcode?width=$width&height=$height&minSize=1&upscale=1&url=$encodedPath"
    }

    fun parseMetadataList(body: String, server: PlexServer): List<PlexMediaItem> {
        val arr = mediaContainer(body)?.get("Metadata")?.jsonArray ?: return emptyList()
        return arr.mapNotNull { parseMetadataObject(it.jsonObject, server) }
    }

    private fun parseMetadataObject(o: JsonObject, server: PlexServer): PlexMediaItem? {
        val rk = o["ratingKey"]?.jsonPrimitive?.content ?: return null
        val versions = o["Media"]?.jsonArray?.mapNotNull { parseMediaVersion(it.jsonObject) }.orEmpty()
        val markers = o["Marker"]?.jsonArray?.mapNotNull { mElem ->
            val m = mElem.jsonObject
            val type = m["type"]?.jsonPrimitive?.content ?: return@mapNotNull null
            if (type != "intro" && type != "credits") return@mapNotNull null
            PlexMarker(
                type = type,
                startTimeOffsetMs = m["startTimeOffset"]?.jsonPrimitive?.longOrNull ?: 0L,
                endTimeOffsetMs = m["endTimeOffset"]?.jsonPrimitive?.longOrNull ?: 0L
            )
        }.orEmpty()

        return PlexMediaItem(
            ratingKey = rk,
            key = o["key"]?.jsonPrimitive?.content ?: "/library/metadata/$rk",
            title = o["title"]?.jsonPrimitive?.content ?: "Untitled",
            type = o["type"]?.jsonPrimitive?.content ?: "movie",
            year = o["year"]?.jsonPrimitive?.intOrNull ?: 0,
            summary = o["summary"]?.jsonPrimitive?.content ?: "",
            tagline = o["tagline"]?.jsonPrimitive?.content ?: "",
            contentRating = o["contentRating"]?.jsonPrimitive?.content ?: "",
            rating = o["rating"]?.jsonPrimitive?.doubleOrNull,
            audienceRating = o["audienceRating"]?.jsonPrimitive?.doubleOrNull,
            durationMs = o["duration"]?.jsonPrimitive?.longOrNull ?: 0L,
            viewOffsetMs = o["viewOffset"]?.jsonPrimitive?.longOrNull ?: 0L,
            viewCount = o["viewCount"]?.jsonPrimitive?.intOrNull ?: 0,
            grandparentTitle = o["grandparentTitle"]?.jsonPrimitive?.content ?: "",
            parentIndex = o["parentIndex"]?.jsonPrimitive?.intOrNull ?: 0,
            index = o["index"]?.jsonPrimitive?.intOrNull ?: 0,
            thumbPath = o["thumb"]?.jsonPrimitive?.content ?: "",
            artPath = o["art"]?.jsonPrimitive?.content ?: "",
            studio = o["studio"]?.jsonPrimitive?.content ?: "",
            genres = o["Genre"]?.jsonArray?.mapNotNull { it.jsonObject["tag"]?.jsonPrimitive?.content }?.take(5).orEmpty(),
            directors = o["Director"]?.jsonArray?.mapNotNull { it.jsonObject["tag"]?.jsonPrimitive?.content }?.take(3).orEmpty(),
            cast = o["Role"]?.jsonArray?.mapNotNull { it.jsonObject["tag"]?.jsonPrimitive?.content }?.take(6).orEmpty(),
            server = server,
            versions = versions,
            markers = markers
        )
    }

    private fun parseMediaVersion(o: JsonObject): PlexMediaVersion {
        val parts = o["Part"]?.jsonArray?.mapNotNull { pElem ->
            val p = pElem.jsonObject
            val key = p["key"]?.jsonPrimitive?.content ?: return@mapNotNull null
            val streams = p["Stream"]?.jsonArray?.mapNotNull { parseStream(it.jsonObject) }.orEmpty()
            PlexPart(
                id = p["id"]?.jsonPrimitive?.longOrNull ?: 0L,
                key = key,
                durationMs = p["duration"]?.jsonPrimitive?.longOrNull ?: 0L,
                sizeBytes = p["size"]?.jsonPrimitive?.longOrNull ?: 0L,
                container = p["container"]?.jsonPrimitive?.content ?: "",
                streams = streams
            )
        }.orEmpty()

        return PlexMediaVersion(
            id = o["id"]?.jsonPrimitive?.longOrNull ?: 0L,
            width = o["width"]?.jsonPrimitive?.intOrNull ?: 0,
            height = o["height"]?.jsonPrimitive?.intOrNull ?: 0,
            bitrate = o["bitrate"]?.jsonPrimitive?.intOrNull ?: 0,
            videoCodec = o["videoCodec"]?.jsonPrimitive?.content ?: "",
            audioCodec = o["audioCodec"]?.jsonPrimitive?.content ?: "",
            audioChannels = o["audioChannels"]?.jsonPrimitive?.intOrNull ?: 0,
            container = o["container"]?.jsonPrimitive?.content ?: "",
            parts = parts
        )
    }

    private fun parseStream(s: JsonObject): PlexStream {
        return PlexStream(
            id = s["id"]?.jsonPrimitive?.intOrNull ?: 0,
            streamType = s["streamType"]?.jsonPrimitive?.intOrNull ?: 0,
            index = s["index"]?.jsonPrimitive?.intOrNull,
            codec = s["codec"]?.jsonPrimitive?.content ?: "",
            title = s["title"]?.jsonPrimitive?.content ?: "",
            displayTitle = s["displayTitle"]?.jsonPrimitive?.content ?: "",
            language = s["language"]?.jsonPrimitive?.content ?: "",
            channels = s["channels"]?.jsonPrimitive?.intOrNull ?: 0,
            selected = s["selected"]?.jsonPrimitive?.booleanOrNull ?: false,
            forced = s["forced"]?.jsonPrimitive?.booleanOrNull ?: false,
            visualImpaired = s["visualImpaired"]?.jsonPrimitive?.booleanOrNull ?: false,
            height = s["height"]?.jsonPrimitive?.intOrNull ?: 0,
            videoRange = s["videoRange"]?.jsonPrimitive?.content ?: "",
            colorTransfer = s["colorTransfer"]?.jsonPrimitive?.content ?: "",
            dolbyVisionProfile = s["DOVIProfile"]?.jsonPrimitive?.intOrNull ?: 0
        )
    }

    private fun mediaContainer(body: String): JsonObject? {
        return runCatching {
            json.parseToJsonElement(body).jsonObject["MediaContainer"]?.jsonObject
        }.getOrNull()
    }

    private fun getJson(server: PlexServer, path: String): String? {
        val req = Request.Builder()
            .url("${server.activeUri}$path")
            .withPlexHeaders(clientId, server.accessToken)
            .get()
            .build()
        return runCatching {
            PlexHttp.client.newCall(req).execute().use { resp ->
                if (!resp.isSuccessful) null else resp.body?.string()
            }
        }.getOrNull()
    }

    companion object {
        fun buildTimelineUrl(
            activeUri: String,
            ratingKey: String,
            key: String,
            state: String,
            timeMs: Long,
            durationMs: Long
        ): String {
            val encodedKey = URLEncoder.encode(key, "UTF-8")
            return "$activeUri/:/timeline?ratingKey=$ratingKey&key=$encodedKey&state=$state&time=${timeMs.coerceAtLeast(0)}&duration=${durationMs.coerceAtLeast(0)}"
        }
    }
}
