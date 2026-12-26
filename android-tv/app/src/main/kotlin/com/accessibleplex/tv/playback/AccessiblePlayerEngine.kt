package com.accessibleplex.tv.playback

import android.content.Context
import android.graphics.Bitmap
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.view.PixelCopy
import android.view.SurfaceView
import androidx.annotation.OptIn
import androidx.media3.common.AudioAttributes
import androidx.media3.common.C
import androidx.media3.common.Format
import androidx.media3.common.MediaItem
import androidx.media3.common.MediaMetadata
import androidx.media3.common.Player
import androidx.media3.common.Tracks
import androidx.media3.common.VideoSize
import androidx.media3.common.util.UnstableApi
import androidx.media3.datasource.okhttp.OkHttpDataSource
import androidx.media3.exoplayer.DefaultRenderersFactory
import androidx.media3.exoplayer.ExoPlayer
import androidx.media3.exoplayer.audio.AudioCapabilities
import androidx.media3.exoplayer.audio.AudioSink
import androidx.media3.exoplayer.audio.DefaultAudioSink
import androidx.media3.exoplayer.source.DefaultMediaSourceFactory
import androidx.media3.session.MediaSession
import com.accessibleplex.tv.data.PlexMarker
import com.accessibleplex.tv.data.PlexMediaItem
import com.accessibleplex.tv.data.PlexPart
import com.accessibleplex.tv.data.PlexServer
import com.accessibleplex.tv.data.PlexStream
import com.accessibleplex.tv.data.TvAppSettings
import com.accessibleplex.tv.plex.PlexHttp
import com.accessibleplex.tv.plex.PlexLibraryService
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.suspendCancellableCoroutine
import java.io.ByteArrayOutputStream
import kotlin.coroutines.resume

data class PlayerTrackInfo(
    val groupIndex: Int,
    val trackIndex: Int,
    val label: String,
    val mimeType: String,
    val isSelected: Boolean,
    val isAudioDescription: Boolean
)

data class PlayerUiState(
    val isPlaying: Boolean = false,
    val isPaused: Boolean = false,
    val isBuffering: Boolean = false,
    val positionMs: Long = 0L,
    val durationMs: Long = 0L,
    val videoAspectRatio: Float = 16f / 9f,
    val activeAudioLabel: String = "",
    val isPassthroughActive: Boolean = false,
    val audioReleasedForPause: Boolean = false,
    val activeMarker: PlexMarker? = null,
    val audioTracks: List<PlayerTrackInfo> = emptyList(),
    val subtitleTracks: List<PlayerTrackInfo> = emptyList(),
    val errorMessage: String? = null
)

@OptIn(UnstableApi::class)
class AccessiblePlayerEngine(
    private val context: Context,
    private val libraryService: PlexLibraryService,
    private val onStatusAnnounce: (String) -> Unit,
    private val onPlaybackEnded: (PlexMediaItem?, Boolean) -> Unit
) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private var exoPlayer: ExoPlayer? = null
    private var mediaSession: MediaSession? = null
    private var progressJob: Job? = null
    private var currentSurfaceView: SurfaceView? = null

    private var currentServer: PlexServer? = null
    private var currentItem: PlexMediaItem? = null
    private var currentSettings: TvAppSettings = TvAppSettings()
    private var activeUsePassthrough: Boolean = true
    private var pendingAudioPref: PlexStream? = null
    private var pendingSubtitlePref: PlexStream? = null
    private var appliedInitialTrackPrefs: Boolean = false
    private var lastTimelineMs: Long = 0L
    private var lastAnnouncedMarkerKey: String? = null
    private var userStopped: Boolean = false

    private val _state = MutableStateFlow(PlayerUiState())
    val state: StateFlow<PlayerUiState> = _state.asStateFlow()

    val player: ExoPlayer? get() = exoPlayer

    fun attachSurfaceView(surfaceView: SurfaceView?) {
        currentSurfaceView = surfaceView
        exoPlayer?.setVideoSurfaceView(surfaceView)
    }

    fun startPlayback(
        server: PlexServer,
        item: PlexMediaItem,
        part: PlexPart,
        settings: TvAppSettings,
        startOffsetMs: Long = 0L,
        preferPassthrough: Boolean = settings.enablePassthrough,
        preferredAudio: PlexStream? = null,
        preferredSubtitle: PlexStream? = null
    ) {
        releasePlayer()
        currentServer = server
        currentItem = item
        currentSettings = settings
        activeUsePassthrough = preferPassthrough
        pendingAudioPref = preferredAudio
        pendingSubtitlePref = preferredSubtitle
        appliedInitialTrackPrefs = false
        userStopped = false
        lastAnnouncedMarkerKey = null
        lastTimelineMs = 0L

        val dataSourceFactory = OkHttpDataSource.Factory(PlexHttp.client)
            .setDefaultRequestProperties(
                mapOf(
                    "X-Plex-Token" to server.accessToken,
                    "X-Plex-Product" to "Accessible Plex TV"
                )
            )

        val renderersFactory = object : DefaultRenderersFactory(context) {
            override fun buildAudioSink(
                context: Context,
                enableFloatOutput: Boolean,
                enableAudioTrackPlaybackParams: Boolean
            ): AudioSink {
                val capabilities = if (activeUsePassthrough) {
                    AudioCapabilities.getCapabilities(context)
                } else {
                    AudioCapabilities.DEFAULT_AUDIO_CAPABILITIES
                }
                return DefaultAudioSink.Builder(context)
                    .setAudioCapabilities(capabilities)
                    .setEnableFloatOutput(enableFloatOutput)
                    .setEnableAudioTrackPlaybackParams(enableAudioTrackPlaybackParams)
                    .build()
            }
        }.setExtensionRendererMode(DefaultRenderersFactory.EXTENSION_RENDERER_MODE_PREFER)

        val audioAttrs = AudioAttributes.Builder()
            .setUsage(C.USAGE_MEDIA)
            .setContentType(C.AUDIO_CONTENT_TYPE_MOVIE)
            .build()

        val exo = ExoPlayer.Builder(context, renderersFactory)
            .setMediaSourceFactory(DefaultMediaSourceFactory(dataSourceFactory))
            .setAudioAttributes(audioAttrs, true)
            .setHandleAudioBecomingNoisy(true)
            .build()

        exo.addListener(playerListener)
        exo.setVideoSurfaceView(currentSurfaceView)

        val directUrl = libraryService.buildDirectPlayUrl(server, part)
        val mediaItem = MediaItem.Builder()
            .setUri(directUrl)
            .setMediaMetadata(MediaMetadata.Builder().setTitle(item.displayTitle).build())
            .build()

        exo.setMediaItem(mediaItem, startOffsetMs.coerceAtLeast(0L))
        exo.prepare()
        exo.playWhenReady = true

        exoPlayer = exo
        mediaSession = MediaSession.Builder(context, exo).build()

        _state.value = PlayerUiState(
            isPlaying = true,
            isPaused = false,
            isBuffering = true,
            positionMs = startOffsetMs,
            durationMs = if (part.durationMs > 0) part.durationMs else item.durationMs,
            isPassthroughActive = activeUsePassthrough
        )
        startProgressLoop()
    }

    fun switchPassthroughModeInPlace(usePassthrough: Boolean) {
        val server = currentServer ?: return
        val item = currentItem ?: return
        val part = item.bestVersion?.parts?.firstOrNull() ?: return
        val pos = exoPlayer?.currentPosition ?: _state.value.positionMs
        if (activeUsePassthrough == usePassthrough) return
        startPlayback(
            server = server,
            item = item,
            part = part,
            settings = currentSettings,
            startOffsetMs = pos,
            preferPassthrough = usePassthrough,
            preferredAudio = pendingAudioPref,
            preferredSubtitle = pendingSubtitlePref
        )
    }

    fun togglePause() {
        val exo = exoPlayer ?: return
        if (exo.playWhenReady) {
            pause()
        } else {
            resume()
        }
    }

    fun pause() {
        val exo = exoPlayer ?: return
        exo.pause()
        _state.value = _state.value.copy(isPlaying = true, isPaused = true)
        releaseAudioForPause()
    }

    fun resume() {
        val exo = exoPlayer ?: return
        restoreAudioAfterPause()
        exo.play()
        _state.value = _state.value.copy(isPlaying = true, isPaused = false)
    }

    fun seekRelative(deltaMs: Long) {
        val exo = exoPlayer ?: return
        val target = (exo.currentPosition + deltaMs).coerceIn(0L, exo.duration.coerceAtLeast(0L))
        exo.seekTo(target)
        _state.value = _state.value.copy(positionMs = target)
    }

    fun setDuckVolume(ducked: Boolean) {
        val exo = exoPlayer ?: return
        if (activeUsePassthrough) return // Cannot software-duck raw bitstream
        exo.volume = if (ducked) (currentSettings.duckVolumePercent / 100f).coerceIn(0.15f, 0.85f) else 1.0f
    }

    fun selectAudioTrack(info: PlayerTrackInfo) {
        val exo = exoPlayer ?: return
        val groups = exo.currentTracks.groups
        if (info.groupIndex !in groups.indices) return
        val group = groups[info.groupIndex]
        val override = androidx.media3.common.TrackSelectionOverride(group.mediaTrackGroup, info.trackIndex)
        exo.trackSelectionParameters = exo.trackSelectionParameters.buildUpon()
            .setTrackTypeDisabled(C.TRACK_TYPE_AUDIO, false)
            .setOverrideForType(override)
            .build()
        onStatusAnnounce("Audio track: ${info.label}")
    }

    fun selectSubtitleTrack(info: PlayerTrackInfo?) {
        val exo = exoPlayer ?: return
        val builder = exo.trackSelectionParameters.buildUpon()
        if (info == null) {
            builder.setTrackTypeDisabled(C.TRACK_TYPE_TEXT, true)
            builder.clearOverridesOfType(C.TRACK_TYPE_TEXT)
            onStatusAnnounce("Subtitles off")
        } else {
            val groups = exo.currentTracks.groups
            if (info.groupIndex !in groups.indices) return
            val group = groups[info.groupIndex]
            val override = androidx.media3.common.TrackSelectionOverride(group.mediaTrackGroup, info.trackIndex)
            builder.setTrackTypeDisabled(C.TRACK_TYPE_TEXT, false)
            builder.setOverrideForType(override)
            onStatusAnnounce("Subtitles: ${info.label}")
        }
        exo.trackSelectionParameters = builder.build()
    }

    fun skipActiveMarker() {
        val marker = _state.value.activeMarker ?: return
        val exo = exoPlayer ?: return
        exo.seekTo(marker.endTimeOffsetMs)
        onStatusAnnounce("Skipped to ${PlexMediaItem.formatTime(marker.endTimeOffsetMs)}")
        _state.value = _state.value.copy(activeMarker = null)
    }

    fun stop() {
        userStopped = true
        val item = currentItem
        val server = currentServer
        val pos = exoPlayer?.currentPosition ?: _state.value.positionMs
        val dur = exoPlayer?.duration ?: _state.value.durationMs
        if (server != null && item != null && dur > 0) {
            scope.launch { libraryService.reportTimeline(server, item, "stopped", pos, dur) }
        }
        releasePlayer()
        _state.value = PlayerUiState()
        onPlaybackEnded(item, false)
    }

    suspend fun captureFrameJpeg(): ByteArray? {
        val view = currentSurfaceView ?: return null
        if (view.width <= 0 || view.height <= 0) return null
        return suspendCancellableCoroutine { cont ->
            val targetW = 768
            val targetH = ((view.height.toFloat() / view.width) * targetW).toInt().coerceAtLeast(180)
            val bitmap = Bitmap.createBitmap(targetW, targetH, Bitmap.Config.ARGB_8888)
            try {
                PixelCopy.request(view, bitmap, { result ->
                    if (result == PixelCopy.SUCCESS) {
                        val bos = ByteArrayOutputStream()
                        bitmap.compress(Bitmap.CompressFormat.JPEG, 78, bos)
                        bitmap.recycle()
                        cont.resume(bos.toByteArray())
                    } else {
                        bitmap.recycle()
                        cont.resume(null)
                    }
                }, Handler(Looper.getMainLooper()))
            } catch (_: Throwable) {
                bitmap.recycle()
                cont.resume(null)
            }
        }
    }

    private fun releaseAudioForPause() {
        if (!currentSettings.releasePassthroughOnPause || !activeUsePassthrough) return
        val exo = exoPlayer ?: return
        exo.trackSelectionParameters = exo.trackSelectionParameters.buildUpon()
            .setTrackTypeDisabled(C.TRACK_TYPE_AUDIO, true)
            .build()
        _state.value = _state.value.copy(audioReleasedForPause = true)
    }

    private fun restoreAudioAfterPause() {
        if (!_state.value.audioReleasedForPause) return
        val exo = exoPlayer ?: return
        exo.trackSelectionParameters = exo.trackSelectionParameters.buildUpon()
            .setTrackTypeDisabled(C.TRACK_TYPE_AUDIO, false)
            .build()
        _state.value = _state.value.copy(audioReleasedForPause = false)
    }

    private val playerListener = object : Player.Listener {
        override fun onPlaybackStateChanged(playbackState: Int) {
            val exo = exoPlayer ?: return
            val buffering = playbackState == Player.STATE_BUFFERING
            _state.value = _state.value.copy(
                isBuffering = buffering,
                durationMs = exo.duration.coerceAtLeast(0L)
            )
            if (playbackState == Player.STATE_ENDED && !userStopped) {
                val item = currentItem
                val server = currentServer
                val dur = exo.duration.coerceAtLeast(0L)
                if (server != null && item != null && dur > 0) {
                    scope.launch { libraryService.reportTimeline(server, item, "stopped", dur, dur) }
                }
                releasePlayer()
                _state.value = PlayerUiState()
                onPlaybackEnded(item, true)
            }
        }

        override fun onIsPlayingChanged(isPlaying: Boolean) {
            val exo = exoPlayer ?: return
            val paused = !exo.playWhenReady
            _state.value = _state.value.copy(isPlaying = true, isPaused = paused)
            if (paused) {
                releaseAudioForPause()
            } else if (isPlaying) {
                restoreAudioAfterPause()
            }
            val server = currentServer
            val item = currentItem
            if (server != null && item != null) {
                scope.launch {
                    libraryService.reportTimeline(
                        server, item, if (paused) "paused" else "playing",
                        exo.currentPosition, exo.duration.coerceAtLeast(0L)
                    )
                }
            }
        }

        override fun onTracksChanged(tracks: Tracks) {
            refreshTracks(tracks)
        }

        override fun onVideoSizeChanged(videoSize: VideoSize) {
            if (videoSize.width > 0 && videoSize.height > 0) {
                val ratio = (videoSize.width * videoSize.pixelWidthHeightRatio) / videoSize.height.toFloat()
                if (ratio.isFinite() && ratio > 0.1f) {
                    _state.value = _state.value.copy(videoAspectRatio = ratio)
                }
            }
        }

        override fun onPlayerError(error: androidx.media3.common.PlaybackException) {
            val msg = "Playback error: ${error.errorCodeName}"
            _state.value = _state.value.copy(errorMessage = msg, isBuffering = false)
            onStatusAnnounce(msg)
        }
    }

    private fun refreshTracks(tracks: Tracks) {
        val audioList = mutableListOf<PlayerTrackInfo>()
        val subList = mutableListOf<PlayerTrackInfo>()
        var activeAudio = ""

        tracks.groups.forEachIndexed { gIdx, group ->
            for (tIdx in 0 until group.length) {
                val fmt = group.getTrackFormat(tIdx)
                val selected = group.isTrackSelected(tIdx)
                when (group.type) {
                    C.TRACK_TYPE_AUDIO -> {
                        val isAd = fmt.roleFlags and C.ROLE_FLAG_DESCRIBES_VIDEO != 0 ||
                            (fmt.label?.contains("description", ignoreCase = true) == true)
                        val label = buildAudioLabel(fmt, isAd)
                        if (selected) activeAudio = label
                        audioList += PlayerTrackInfo(gIdx, tIdx, label, fmt.sampleMimeType.orEmpty(), selected, isAd)
                    }
                    C.TRACK_TYPE_TEXT -> {
                        val label = listOfNotNull(
                            fmt.language?.uppercase(),
                            fmt.label?.takeIf { it.isNotBlank() },
                            fmt.sampleMimeType?.substringAfter("/")?.uppercase()
                        ).joinToString(" · ").ifBlank { "Subtitle ${tIdx + 1}" }
                        subList += PlayerTrackInfo(gIdx, tIdx, label, fmt.sampleMimeType.orEmpty(), selected, false)
                    }
                }
            }
        }

        _state.value = _state.value.copy(
            audioTracks = audioList,
            subtitleTracks = subList,
            activeAudioLabel = activeAudio.ifBlank { _state.value.activeAudioLabel }
        )

        if (!appliedInitialTrackPrefs && (audioList.isNotEmpty() || subList.isNotEmpty())) {
            appliedInitialTrackPrefs = true
            pendingAudioPref?.let { pref ->
                if (audioList.isNotEmpty()) {
                    val match = audioList.firstOrNull { track ->
                        track.isAudioDescription == pref.isAudioDescription &&
                            pref.language.isNotBlank() &&
                            track.label.contains(pref.language, ignoreCase = true) &&
                            pref.shortAudioBadge.isNotBlank() &&
                            track.label.contains(pref.shortAudioBadge, ignoreCase = true)
                    } ?: audioList.firstOrNull { track ->
                        track.isAudioDescription == pref.isAudioDescription &&
                            pref.language.isNotBlank() &&
                            track.label.contains(pref.language, ignoreCase = true)
                    } ?: audioList.firstOrNull { track ->
                        track.isAudioDescription == pref.isAudioDescription &&
                            (pref.shortAudioBadge.isNotBlank() && track.label.contains(pref.shortAudioBadge, ignoreCase = true))
                    } ?: audioList.firstOrNull { track ->
                        track.isAudioDescription == pref.isAudioDescription
                    }
                    if (match != null && !match.isSelected) {
                        selectAudioTrack(match)
                    }
                }
            }
            pendingSubtitlePref?.let { subPref ->
                if (subPref.id == -1) {
                    selectSubtitleTrack(null)
                } else if (subList.isNotEmpty()) {
                    val match = subList.firstOrNull { track ->
                        subPref.language.isNotBlank() &&
                            track.label.contains(subPref.language, ignoreCase = true) &&
                            (subPref.displayTitle.isBlank() || track.label.contains(subPref.displayTitle, ignoreCase = true))
                    } ?: subList.firstOrNull { track ->
                        subPref.language.isNotBlank() &&
                            track.label.contains(subPref.language, ignoreCase = true)
                    }
                    if (match != null && !match.isSelected) {
                        selectSubtitleTrack(match)
                    }
                }
            }
        }
    }

    private fun buildAudioLabel(fmt: Format, isAd: Boolean): String {
        val mime = fmt.sampleMimeType.orEmpty().lowercase()
        val codec = when {
            mime.contains("truehd") -> "TrueHD"
            mime.contains("eac3-joc") -> "DD+ Atmos"
            mime.contains("eac3") -> "DD+"
            mime.contains("ac3") -> "AC-3"
            mime.contains("dts-hd") -> "DTS-HD"
            mime.contains("dts") -> "DTS"
            else -> mime.substringAfter("/").uppercase()
        }
        val ch = if (fmt.channelCount > 0) "${fmt.channelCount}ch" else ""
        val lang = fmt.language?.uppercase().orEmpty()
        val extra = if (isAd) "AD" else ""
        return listOf(lang, fmt.label.orEmpty(), codec, ch, extra).filter { it.isNotBlank() }.joinToString(" · ")
    }

    private fun startProgressLoop() {
        progressJob?.cancel()
        progressJob = scope.launch {
            while (isActive) {
                val exo = exoPlayer ?: break
                val pos = exo.currentPosition.coerceAtLeast(0L)
                val dur = exo.duration.coerceAtLeast(0L)
                val marker = currentItem?.markers?.firstOrNull {
                    pos in it.startTimeOffsetMs until it.endTimeOffsetMs
                }
                if (marker != null) {
                    val key = "${marker.type}:${marker.startTimeOffsetMs}"
                    if (key != lastAnnouncedMarkerKey) {
                        lastAnnouncedMarkerKey = key
                        if (currentSettings.autoSkipIntro && marker.type == "intro") {
                            exo.seekTo(marker.endTimeOffsetMs)
                            onStatusAnnounce("Auto-skipped intro")
                        } else {
                            onStatusAnnounce("${marker.label} available")
                        }
                    }
                }
                _state.value = _state.value.copy(
                    positionMs = pos,
                    durationMs = dur,
                    activeMarker = marker
                )

                val now = System.currentTimeMillis()
                val server = currentServer
                val item = currentItem
                if (server != null && item != null && now - lastTimelineMs >= 15_000L && exo.isPlaying) {
                    lastTimelineMs = now
                    libraryService.reportTimeline(server, item, "playing", pos, dur)
                }
                delay(500L)
            }
        }
    }

    fun releasePlayer() {
        progressJob?.cancel()
        progressJob = null
        mediaSession?.release()
        mediaSession = null
        exoPlayer?.removeListener(playerListener)
        exoPlayer?.release()
        exoPlayer = null
    }
}
