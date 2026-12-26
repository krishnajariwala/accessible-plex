package com.accessibleplex.tv.data

import kotlinx.serialization.Serializable

data class PlexPin(
    val id: Long,
    val code: String,
    val authUrl: String,
    val authToken: String? = null
)

data class PlexUser(
    val username: String,
    val email: String = "",
    val thumb: String = ""
)

data class PlexHomeUser(
    val uuid: String,
    val title: String,
    val username: String,
    val isProtected: Boolean
) {
    val displayName: String get() = title.ifBlank { username }
}

data class PlexConnection(
    val protocol: String,
    val address: String,
    val port: Int,
    val uri: String,
    val local: Boolean,
    val relay: Boolean
)

data class PlexServer(
    val name: String,
    val clientIdentifier: String,
    val owned: Boolean,
    val accessToken: String,
    val sourceTitle: String = "",
    val lastSeenAtEpoch: Long = 0,
    val connections: List<PlexConnection> = emptyList(),
    var activeUri: String = "",
    var isReachable: Boolean = false,
    var libraries: List<PlexLibrarySection> = emptyList()
) {
    val ownershipLabel: String get() = if (owned) "Owned" else "Shared"
    val statusDescription: String
        get() = when {
            isReachable -> "Online"
            lastSeenAtEpoch > 0 -> "Offline"
            else -> "Unreachable"
        }
}

data class PlexLibrarySection(
    val key: String,
    val title: String,
    val type: String,
    val server: PlexServer
)

data class PlexStream(
    val id: Int,
    val streamType: Int, // 1=video, 2=audio, 3=subtitle
    val index: Int?,
    val codec: String,
    val title: String,
    val displayTitle: String,
    val language: String,
    val channels: Int,
    val selected: Boolean,
    val forced: Boolean,
    val visualImpaired: Boolean,
    val height: Int = 0,
    val videoRange: String = "",
    val colorTransfer: String = "",
    val dolbyVisionProfile: Int = 0
) {
    private val combinedText: String
        get() = "$displayTitle $title $codec".lowercase()

    val isTrueHd: Boolean get() = codec.equals("truehd", ignoreCase = true) || combinedText.contains("truehd")
    val isEac3: Boolean get() = codec.equals("eac3", ignoreCase = true) || combinedText.contains("e-ac-3") || combinedText.contains("eac3")
    val isDolbyAtmos: Boolean
        get() = combinedText.contains("atmos") ||
            (isTrueHd && (channels >= 8 || combinedText.contains("7.1"))) ||
            (isEac3 && combinedText.contains("joc"))
    val isDtsX: Boolean get() = combinedText.contains("dts:x") || combinedText.contains("dts-x") || combinedText.contains("dtsx")
    val isDtsHdMa: Boolean get() = combinedText.contains("dts-hd ma") || combinedText.contains("dca-ma") || combinedText.contains("dts-hd")
    val isAudioDescription: Boolean
        get() = streamType == 2 && (
            visualImpaired ||
                combinedText.contains("audio description") ||
                combinedText.contains("descriptive") ||
                combinedText.contains("visually impaired") ||
                Regex("""\b(ad|dvs)\b""", RegexOption.IGNORE_CASE).containsMatchIn("$title $displayTitle")
            )

    val isDolbyVision: Boolean
        get() = dolbyVisionProfile > 0 || combinedText.contains("dolby vision") || combinedText.contains("dovi") || combinedText.contains("dv ")
    val isHdr: Boolean
        get() = isDolbyVision ||
            videoRange.contains("hdr", ignoreCase = true) ||
            colorTransfer.contains("smpte2084", ignoreCase = true) ||
            colorTransfer.contains("arib-std-b67", ignoreCase = true)

    val shortAudioBadge: String
        get() = when {
            isTrueHd && isDolbyAtmos -> "TrueHD Atmos"
            isEac3 && isDolbyAtmos -> "DD+ Atmos"
            isDtsX -> "DTS:X"
            isDtsHdMa -> "DTS-HD MA"
            isTrueHd -> "TrueHD"
            codec.equals("eac3", ignoreCase = true) -> "DD+"
            codec.equals("ac3", ignoreCase = true) -> "DD 5.1"
            codec.equals("dca", ignoreCase = true) || codec.equals("dts", ignoreCase = true) -> "DTS"
            codec.equals("flac", ignoreCase = true) -> "FLAC"
            codec.equals("pcm", ignoreCase = true) || codec.startsWith("pcm_", ignoreCase = true) -> "LPCM"
            else -> codec.uppercase().ifBlank { if (channels > 0) "${channels}ch" else "" }
        }

    val friendlyLabel: String
        get() {
            if (id == -1) return "Off"
            val parts = mutableListOf<String>()
            if (language.isNotBlank()) parts += language
            if (displayTitle.isNotBlank()) parts += displayTitle
            else if (title.isNotBlank()) parts += title
            else parts += shortAudioBadge.ifBlank { codec.uppercase() }
            if (isAudioDescription && !parts.joinToString(" ").contains("Audio Description", ignoreCase = true)) {
                parts += "Audio Description"
            }
            if (forced && !parts.joinToString(" ").contains("Forced", ignoreCase = true)) {
                parts += "Forced"
            }
            return parts.joinToString(" — ").ifBlank { "Track ${index ?: id}" }
        }

    companion object {
        val OffSubtitle = PlexStream(
            id = -1,
            streamType = 3,
            index = null,
            codec = "",
            title = "Off",
            displayTitle = "Off",
            language = "",
            channels = 0,
            selected = false,
            forced = false,
            visualImpaired = false
        )
    }
}

data class PlexPart(
    val id: Long,
    val key: String,
    val durationMs: Long,
    val sizeBytes: Long,
    val container: String,
    val streams: List<PlexStream> = emptyList()
)

data class PlexMediaVersion(
    val id: Long,
    val width: Int,
    val height: Int,
    val bitrate: Int,
    val videoCodec: String,
    val audioCodec: String,
    val audioChannels: Int,
    val container: String,
    val parts: List<PlexPart> = emptyList()
) {
    val allStreams: List<PlexStream> get() = parts.firstOrNull()?.streams.orEmpty()
    val videoStreams: List<PlexStream> get() = allStreams.filter { it.streamType == 1 }
    val audioStreams: List<PlexStream> get() = allStreams.filter { it.streamType == 2 }
    val subtitleStreams: List<PlexStream> get() = allStreams.filter { it.streamType == 3 }

    val videoQualityLabel: String
        get() {
            val res = when {
                height >= 2000 || width >= 3600 -> "4K"
                height >= 1000 || width >= 1800 -> "1080p"
                height >= 700 || width >= 1200 -> "720p"
                height > 0 -> "${height}p"
                else -> ""
            }
            val vs = videoStreams.firstOrNull()
            val hdr = when {
                vs?.isDolbyVision == true -> "DV"
                vs?.isHdr == true -> "HDR"
                else -> ""
            }
            return listOf(res, hdr).filter { it.isNotBlank() }.joinToString(" ")
        }

    val friendlyLabel: String
        get() = listOf(
            videoQualityLabel.ifBlank { videoCodec.uppercase() },
            audioStreams.firstOrNull { it.isDolbyAtmos }?.shortAudioBadge ?: audioCodec.uppercase(),
            if (bitrate > 0) "${bitrate / 1000} Mbps" else "",
            container.uppercase()
        ).filter { it.isNotBlank() }.joinToString(" · ")
}

data class PlexMarker(
    val type: String, // "intro" or "credits"
    val startTimeOffsetMs: Long,
    val endTimeOffsetMs: Long
) {
    val label: String
        get() = if (type.equals("credits", ignoreCase = true)) "Skip Credits" else "Skip Intro"
}

data class PlexMediaItem(
    val ratingKey: String,
    val key: String,
    val title: String,
    val type: String, // movie, show, season, episode, artist, album, track, collection, playlist
    val year: Int = 0,
    val summary: String = "",
    val tagline: String = "",
    val contentRating: String = "",
    val rating: Double? = null,
    val audienceRating: Double? = null,
    val durationMs: Long = 0,
    val viewOffsetMs: Long = 0,
    val viewCount: Int = 0,
    val grandparentTitle: String = "",
    val parentIndex: Int = 0,
    val index: Int = 0,
    val thumbPath: String = "",
    val artPath: String = "",
    val studio: String = "",
    val genres: List<String> = emptyList(),
    val directors: List<String> = emptyList(),
    val cast: List<String> = emptyList(),
    val server: PlexServer,
    val versions: List<PlexMediaVersion> = emptyList(),
    val markers: List<PlexMarker> = emptyList(),
    var hasAudioDescriptionOverride: Boolean? = null
) {
    val isContainer: Boolean get() = type in setOf("show", "season", "artist", "album")
    val isVideo: Boolean get() = type in setOf("movie", "episode")
    val isAudio: Boolean get() = type == "track"
    val isWatched: Boolean get() = viewCount > 0 && viewOffsetMs <= 0
    val isInProgress: Boolean get() = viewOffsetMs > 0 && durationMs > 0
    val progressPercent: Int
        get() = if (durationMs > 0 && viewOffsetMs > 0) ((viewOffsetMs * 100) / durationMs).toInt().coerceIn(0, 100) else 0

    val displayTitle: String
        get() = when {
            type == "episode" && grandparentTitle.isNotBlank() ->
                "$grandparentTitle S${parentIndex.toString().padStart(2, '0')}E${index.toString().padStart(2, '0')} — $title"
            else -> title
        }

    val bestVersion: PlexMediaVersion? get() = versions.firstOrNull()
    val resolutionBadge: String get() = bestVersion?.videoQualityLabel.orEmpty()
    val audioBadge: String
        get() {
            val streams = bestVersion?.audioStreams.orEmpty()
            val pick = streams.firstOrNull { it.isDolbyAtmos }
                ?: streams.firstOrNull { it.selected }
                ?: streams.firstOrNull()
            return pick?.shortAudioBadge.orEmpty()
        }
    val hasAudioDescription: Boolean
        get() = hasAudioDescriptionOverride ?: versions.any { v -> v.audioStreams.any { it.isAudioDescription } }

    val subtitleLine: String
        get() = when (type) {
            "episode" -> listOf(
                if (parentIndex > 0 || index > 0) "S${parentIndex}E${index}" else "",
                formatDuration(durationMs),
                if (isWatched) "Watched" else if (isInProgress) "$progressPercent% watched" else ""
            ).filter { it.isNotBlank() }.joinToString(" · ")
            else -> listOf(
                if (year > 0) year.toString() else "",
                type.replaceFirstChar { it.uppercase() },
                server.name
            ).filter { it.isNotBlank() }.joinToString(" · ")
        }

    fun accessibleSummary(announceAd: Boolean): String {
        val parts = mutableListOf(displayTitle)
        if (year > 0 && type != "episode") parts += year.toString()
        if (resolutionBadge.isNotBlank()) parts += resolutionBadge
        if (audioBadge.isNotBlank()) parts += audioBadge
        if (announceAd && hasAudioDescription) parts += "Audio Description available"
        when {
            isInProgress -> parts += "$progressPercent percent watched"
            isWatched -> parts += "Watched"
        }
        if (server.name.isNotBlank()) parts += "on ${server.name}"
        return parts.joinToString(", ")
    }

    fun fullInformationText(announceAd: Boolean): String {
        val parts = mutableListOf(displayTitle)
        if (tagline.isNotBlank()) parts += tagline
        if (year > 0 && type != "episode") parts += year.toString()
        if (contentRating.isNotBlank()) parts += "Rated $contentRating"
        val runtime = formatDuration(durationMs)
        if (runtime.isNotBlank()) parts += "Runtime $runtime"
        if (studio.isNotBlank()) parts += "Studio $studio"
        if (genres.isNotEmpty()) parts += "Genres: ${genres.joinToString(", ")}"
        if (directors.isNotEmpty()) parts += "Directed by ${directors.joinToString(", ")}"
        if (cast.isNotEmpty()) parts += "Starring ${cast.joinToString(", ")}"
        if (resolutionBadge.isNotBlank()) parts += resolutionBadge
        if (audioBadge.isNotBlank()) parts += audioBadge
        if (announceAd && hasAudioDescription) parts += "Audio Description available"
        when {
            isInProgress -> parts += "$progressPercent percent watched"
            isWatched -> parts += "Watched"
        }
        if (server.name.isNotBlank()) parts += "on ${server.name}"
        parts += summary.ifBlank { "No summary available." }
        return parts.joinToString(". ")
    }

    companion object {
        fun formatTime(ms: Long): String {
            val totalSec = (ms / 1000L).coerceAtLeast(0L)
            val h = totalSec / 3600
            val m = (totalSec % 3600) / 60
            val s = totalSec % 60
            return if (h > 0) "%d:%02d:%02d".format(h, m, s) else "%d:%02d".format(m, s)
        }

        fun formatDuration(ms: Long): String {
            if (ms <= 0) return ""
            val totalMin = ms / 60000L
            val h = totalMin / 60
            val m = totalMin % 60
            return if (h > 0) "${h}h ${m}m" else "${m}m"
        }
    }
}

data class PlexPlaylist(
    val ratingKey: String,
    val key: String,
    val title: String,
    val playlistType: String,
    val leafCount: Int,
    val server: PlexServer
)

data class PendingServerInvite(
    val id: String,
    val serverName: String,
    val ownerName: String,
    val ownerEmail: String,
    val machineIdentifier: String
) {
    val accessibleLabel: String
        get() = "Invite to $serverName from $ownerName. Press Select to accept."
}

data class AcceptedShare(
    val id: String,
    val serverName: String,
    val username: String,
    val owned: Boolean
) {
    val displayLabel: String
        get() = if (owned) "$serverName — shared with $username" else "$serverName — shared by $username"
}

enum class AdVoiceEngine(val label: String) {
    PIPER_NEURAL("Piper Neural Offline Voice (Bundled)"),
    ANDROID_TTS("Android Built-in Speech (TalkBack TTS)")
}

enum class AiProvider(val label: String) {
    WINDOWS_PC_COMPANION("Windows PC Companion (Free Local AI on LAN)"),
    GOOGLE_GEMINI("Google Gemini (API Key)"),
    ANTHROPIC_CLAUDE("Anthropic Claude (API Key)"),
    OPENAI_GPT("OpenAI GPT (API Key)")
}

@Serializable
data class TvAppSettings(
    val enablePassthrough: Boolean = true,
    val releasePassthroughOnPause: Boolean = true,
    val preferAudioDescriptionByDefault: Boolean = false,
    val announceAdWhileBrowsing: Boolean = true,
    val enableContinuousAiAd: Boolean = false,
    val autoPauseOnDescribeScene: Boolean = false,
    val aiAdIntervalSeconds: Int = 8,
    val duckVolumePercent: Int = 40,
    val voiceEngine: String = AdVoiceEngine.PIPER_NEURAL.name,
    val aiProvider: String = AiProvider.GOOGLE_GEMINI.name,
    val companionEndpointUrl: String = "http://192.168.1.100:8080/v1/chat/completions",
    val enableEarcons: Boolean = true,
    val earconVolume: Float = 0.8f,
    val autoSkipIntro: Boolean = false,
    val autoPlayNextEpisode: Boolean = true,
    val allowInsecureLanHttp: Boolean = false,
    val autoCheckForUpdates: Boolean = true,
    val updateRepository: String = "krishnajariwala/accessible-plex",
    val skippedUpdateVersion: String = ""
)

data class TvUpdateInfo(
    val version: String,
    val assetName: String,
    val downloadUrl: String,
    val sumsUrl: String,
    val releaseNotes: String,
    val releasePageUrl: String
)
