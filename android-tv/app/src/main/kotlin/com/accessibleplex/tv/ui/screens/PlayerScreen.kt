package com.accessibleplex.tv.ui.screens

import android.view.Gravity
import android.view.KeyEvent
import android.view.SurfaceView
import android.view.View
import android.widget.FrameLayout
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.key.onPreviewKeyEvent
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.isTraversalGroup
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.paneTitle
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.traversalIndex
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.media3.common.util.UnstableApi
import androidx.media3.ui.AspectRatioFrameLayout
import androidx.tv.material3.Button
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.Text
import com.accessibleplex.tv.data.PlexMediaItem
import com.accessibleplex.tv.playback.AccessiblePlayerEngine
import com.accessibleplex.tv.playback.PlayerUiState
import com.accessibleplex.tv.ui.theme.PlexPalette
import kotlinx.coroutines.delay

@androidx.annotation.OptIn(UnstableApi::class)
@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun PlayerScreen(
    title: String,
    playerEngine: AccessiblePlayerEngine,
    playerState: PlayerUiState,
    continuousAiAdActive: Boolean,
    statusMessage: String,
    onDescribeSceneNow: () -> Unit,
    onToggleContinuousAiAd: () -> Unit,
    onPauseStateChanged: (Boolean, Long) -> Unit = { _, _ -> },
    onStop: () -> Unit
) {
    var showOverlay by remember { mutableStateOf(true) }
    var focusPauseTrigger by remember { mutableIntStateOf(0) }
    var lastInteractionTick by remember { mutableIntStateOf(0) }
    var previousPaused by remember { mutableStateOf(false) }
    val surfaceFocus = remember { FocusRequester() }
    val pauseBtnFocus = remember { FocusRequester() }

    LaunchedEffect(showOverlay, focusPauseTrigger) {
        if (showOverlay) {
            delay(150L)
            runCatching { pauseBtnFocus.requestFocus() }
        } else {
            runCatching { surfaceFocus.requestFocus() }
        }
    }

    LaunchedEffect(showOverlay, playerState.isPaused, lastInteractionTick) {
        if (showOverlay && !playerState.isPaused) {
            delay(5000L)
            if (!playerState.isPaused) {
                showOverlay = false
            }
        }
    }

    LaunchedEffect(playerState.isPaused) {
        if (playerState.isPaused != previousPaused) {
            previousPaused = playerState.isPaused
            if (playerState.isPaused) {
                showOverlay = true
                delay(300L) // Wait for HDMI passthrough release so TalkBack PCM audio is active
                onPauseStateChanged(true, playerState.positionMs)
                focusPauseTrigger++
                runCatching { pauseBtnFocus.requestFocus() }
            } else {
                onPauseStateChanged(false, playerState.positionMs)
                if (showOverlay) {
                    delay(100L)
                    runCatching { pauseBtnFocus.requestFocus() }
                }
            }
        }
    }

    DisposableEffect(Unit) {
        onDispose { playerEngine.attachSurfaceView(null) }
    }

    val modeLabel = when {
        playerState.audioReleasedForPause -> "HDMI Released (TalkBack Ready)"
        playerState.isPassthroughActive -> "Passthrough Active"
        else -> "Decoded PCM (Mix Mode)"
    }

    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(Color.Black)
            .semantics {
                paneTitle = "Video Player: $title"
                isTraversalGroup = true
            }
            .onPreviewKeyEvent { keyEvent ->
                val native = keyEvent.nativeKeyEvent
                if (native.action != KeyEvent.ACTION_DOWN) return@onPreviewKeyEvent false
                if (showOverlay) {
                    lastInteractionTick++
                }
                when (native.keyCode) {
                    KeyEvent.KEYCODE_MEDIA_PLAY_PAUSE -> {
                        playerEngine.togglePause()
                        showOverlay = true
                        focusPauseTrigger++
                        lastInteractionTick++
                        true
                    }
                    KeyEvent.KEYCODE_MEDIA_PLAY -> {
                        playerEngine.resume()
                        true
                    }
                    KeyEvent.KEYCODE_MEDIA_PAUSE -> {
                        playerEngine.pause()
                        showOverlay = true
                        focusPauseTrigger++
                        lastInteractionTick++
                        true
                    }
                    KeyEvent.KEYCODE_MEDIA_FAST_FORWARD -> {
                        playerEngine.seekRelative(30_000L)
                        true
                    }
                    KeyEvent.KEYCODE_MEDIA_REWIND -> {
                        playerEngine.seekRelative(-15_000L)
                        true
                    }
                    KeyEvent.KEYCODE_DPAD_CENTER,
                    KeyEvent.KEYCODE_ENTER,
                    KeyEvent.KEYCODE_NUMPAD_ENTER,
                    KeyEvent.KEYCODE_SPACE -> {
                        if (!showOverlay) {
                            playerEngine.togglePause()
                            showOverlay = true
                            focusPauseTrigger++
                            lastInteractionTick++
                            true
                        } else {
                            false
                        }
                    }
                    KeyEvent.KEYCODE_DPAD_UP,
                    KeyEvent.KEYCODE_DPAD_DOWN -> {
                        if (!showOverlay) {
                            showOverlay = true
                            focusPauseTrigger++
                            lastInteractionTick++
                            true
                        } else {
                            false
                        }
                    }
                    KeyEvent.KEYCODE_DPAD_LEFT -> {
                        if (!showOverlay) {
                            playerEngine.seekRelative(-10_000L)
                            true
                        } else false
                    }
                    KeyEvent.KEYCODE_DPAD_RIGHT -> {
                        if (!showOverlay) {
                            playerEngine.seekRelative(10_000L)
                            true
                        } else false
                    }
                    KeyEvent.KEYCODE_BACK -> {
                        if (showOverlay) {
                            showOverlay = false
                            true
                        } else {
                            onStop()
                            true
                        }
                    }
                    else -> false
                }
            }
    ) {
        AndroidView(
            factory = { ctx ->
                val root = FrameLayout(ctx).apply {
                    setBackgroundColor(android.graphics.Color.BLACK)
                    isFocusable = false
                    isFocusableInTouchMode = false
                    importantForAccessibility = View.IMPORTANT_FOR_ACCESSIBILITY_NO
                }
                val arFrame = AspectRatioFrameLayout(ctx).apply {
                    resizeMode = AspectRatioFrameLayout.RESIZE_MODE_FIT
                    setAspectRatio(playerState.videoAspectRatio)
                    isFocusable = false
                    isFocusableInTouchMode = false
                    importantForAccessibility = View.IMPORTANT_FOR_ACCESSIBILITY_NO
                }
                val sv = SurfaceView(ctx).apply {
                    keepScreenOn = true
                    isFocusable = false
                    isFocusableInTouchMode = false
                    importantForAccessibility = View.IMPORTANT_FOR_ACCESSIBILITY_NO
                }
                arFrame.addView(
                    sv,
                    FrameLayout.LayoutParams(
                        FrameLayout.LayoutParams.MATCH_PARENT,
                        FrameLayout.LayoutParams.MATCH_PARENT,
                        Gravity.CENTER
                    )
                )
                root.addView(
                    arFrame,
                    FrameLayout.LayoutParams(
                        FrameLayout.LayoutParams.MATCH_PARENT,
                        FrameLayout.LayoutParams.MATCH_PARENT,
                        Gravity.CENTER
                    )
                )
                root.tag = arFrame
                playerEngine.attachSurfaceView(sv)
                root
            },
            update = { root ->
                (root.tag as? AspectRatioFrameLayout)?.setAspectRatio(playerState.videoAspectRatio)
            },
            modifier = Modifier.fillMaxSize()
        )

        if (!showOverlay) {
            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .focusRequester(surfaceFocus)
                    .clickable {
                        playerEngine.togglePause()
                        showOverlay = true
                        focusPauseTrigger++
                        lastInteractionTick++
                    }
                    .semantics {
                        contentDescription = if (playerState.isPaused) {
                            "Resume playback, $title"
                        } else {
                            "Pause playback, $title"
                        }
                    }
            )
        } else {
            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .align(Alignment.BottomCenter)
                    .background(Color(0xDD0F1117))
                    .padding(horizontal = 32.dp, vertical = 20.dp)
            ) {
                Column {
                    // Decorative visual header silenced so TalkBack lands straight on Play/Pause
                    Column(modifier = Modifier.clearAndSetSemantics {}) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(10.dp)
                        ) {
                            Text(
                                text = title,
                                fontSize = 22.sp,
                                fontWeight = FontWeight.Bold,
                                color = PlexPalette.TextPrimary,
                                modifier = Modifier.weight(1f)
                            )
                            PillBadge(modeLabel, Color(0x33E5A00D), PlexPalette.FocusGold)
                            if (playerState.activeAudioLabel.isNotBlank()) {
                                PillBadge(playerState.activeAudioLabel, PlexPalette.BgCard, PlexPalette.TextPrimary)
                            }
                        }

                        Spacer(Modifier.height(6.dp))
                        val progressFraction = if (playerState.durationMs > 0) {
                            (playerState.positionMs.toFloat() / playerState.durationMs).coerceIn(0f, 1f)
                        } else 0f
                        Box(
                            modifier = Modifier
                                .fillMaxWidth()
                                .height(6.dp)
                                .background(PlexPalette.BgCard, RoundedCornerShape(3.dp))
                        ) {
                            Box(
                                modifier = Modifier
                                    .fillMaxWidth(progressFraction)
                                    .height(6.dp)
                                    .background(PlexPalette.AccentAmber, RoundedCornerShape(3.dp))
                            )
                        }

                        Spacer(Modifier.height(6.dp))
                        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                            Text(
                                text = "${PlexMediaItem.formatTime(playerState.positionMs)} / ${PlexMediaItem.formatTime(playerState.durationMs)}",
                                fontSize = 14.sp,
                                color = PlexPalette.TextSecondary
                            )
                            Text(
                                text = statusMessage,
                                fontSize = 13.sp,
                                color = PlexPalette.FocusGold
                            )
                        }
                    }

                    Spacer(Modifier.height(14.dp))
                    Row(
                        horizontalArrangement = Arrangement.spacedBy(10.dp),
                        modifier = Modifier
                            .fillMaxWidth()
                            .horizontalScroll(rememberScrollState())
                    ) {
                        val pauseLabel = if (playerState.isPaused) {
                            "Resume playback, $title, at ${PlexMediaItem.formatTime(playerState.positionMs)}"
                        } else {
                            "Pause playback, $title"
                        }
                        Button(
                            onClick = { playerEngine.togglePause() },
                            modifier = Modifier
                                .focusRequester(pauseBtnFocus)
                                .semantics(mergeDescendants = true) {
                                    traversalIndex = -10f
                                    contentDescription = pauseLabel
                                }
                        ) {
                            Text(
                                if (playerState.isPaused) "Resume" else "Pause",
                                modifier = Modifier.clearAndSetSemantics {}
                            )
                        }
                        Button(
                            onClick = { playerEngine.seekRelative(-15_000L) },
                            modifier = Modifier.semantics(mergeDescendants = true) {
                                contentDescription = "Rewind 15 seconds"
                            }
                        ) { Text("-15s", modifier = Modifier.clearAndSetSemantics {}) }
                        Button(
                            onClick = { playerEngine.seekRelative(30_000L) },
                            modifier = Modifier.semantics(mergeDescendants = true) {
                                contentDescription = "Fast forward 30 seconds"
                            }
                        ) { Text("+30s", modifier = Modifier.clearAndSetSemantics {}) }
                        if (playerState.activeMarker != null) {
                            Button(
                                onClick = { playerEngine.skipActiveMarker() },
                                modifier = Modifier.semantics(mergeDescendants = true) {
                                    contentDescription = playerState.activeMarker.label
                                }
                            ) {
                                Text(playerState.activeMarker.label, modifier = Modifier.clearAndSetSemantics {})
                            }
                        }
                        Button(
                            onClick = {
                                val tracks = playerState.audioTracks
                                if (tracks.size > 1) {
                                    val cur = tracks.indexOfFirst { it.isSelected }.coerceAtLeast(0)
                                    playerEngine.selectAudioTrack(tracks[(cur + 1) % tracks.size])
                                }
                            },
                            modifier = Modifier.semantics(mergeDescendants = true) {
                                contentDescription = "Switch audio track"
                            }
                        ) { Text("Audio Track", modifier = Modifier.clearAndSetSemantics {}) }
                        Button(
                            onClick = {
                                val subs = playerState.subtitleTracks
                                val cur = subs.indexOfFirst { it.isSelected }
                                val next = if (cur == -1) subs.firstOrNull() else subs.getOrNull(cur + 1)
                                playerEngine.selectSubtitleTrack(next)
                            },
                            modifier = Modifier.semantics(mergeDescendants = true) {
                                contentDescription = "Switch subtitles"
                            }
                        ) { Text("Subtitles", modifier = Modifier.clearAndSetSemantics {}) }
                        Button(
                            onClick = onDescribeSceneNow,
                            modifier = Modifier.semantics(mergeDescendants = true) {
                                contentDescription = "Describe current scene with AI"
                            }
                        ) { Text("Describe Scene", modifier = Modifier.clearAndSetSemantics {}) }
                        val aiAdDesc = if (continuousAiAdActive) "Continuous AI Audio Description is On. Press Select to turn off." else "Continuous AI Audio Description is Off. Press Select to turn on."
                        Button(
                            onClick = onToggleContinuousAiAd,
                            modifier = Modifier.semantics(mergeDescendants = true) {
                                contentDescription = aiAdDesc
                            }
                        ) {
                            Text(if (continuousAiAdActive) "AI AD: On" else "AI AD: Off", modifier = Modifier.clearAndSetSemantics {})
                        }
                        val ptDesc = if (playerState.isPassthroughActive) "Switch audio mode to decoded PCM" else "Enable HDMI audio passthrough"
                        Button(
                            onClick = {
                                playerEngine.switchPassthroughModeInPlace(!playerState.isPassthroughActive)
                            },
                            modifier = Modifier.semantics(mergeDescendants = true) {
                                contentDescription = ptDesc
                            }
                        ) {
                            Text(if (playerState.isPassthroughActive) "Switch to PCM" else "Enable Passthrough", modifier = Modifier.clearAndSetSemantics {})
                        }
                        val infoParts = listOf(
                            title,
                            "${PlexMediaItem.formatTime(playerState.positionMs)} of ${PlexMediaItem.formatTime(playerState.durationMs)}",
                            modeLabel,
                            playerState.activeAudioLabel
                        ).filter { it.isNotBlank() }.joinToString(", ")
                        Button(
                            onClick = {},
                            modifier = Modifier.semantics(mergeDescendants = true) {
                                contentDescription = "Info and Time: $infoParts"
                            }
                        ) { Text("Info & Time", modifier = Modifier.clearAndSetSemantics {}) }
                        Button(
                            onClick = onStop,
                            modifier = Modifier.semantics(mergeDescendants = true) {
                                contentDescription = "Stop playback and return"
                            }
                        ) { Text("Stop", modifier = Modifier.clearAndSetSemantics {}) }
                    }

                    // Live region placed after controls so it speaks status changes without grabbing initial focus
                    Text(
                        text = statusMessage,
                        fontSize = 1.sp,
                        color = Color.Transparent,
                        maxLines = 1,
                        modifier = Modifier
                            .height(1.dp)
                            .semantics {
                                liveRegion = LiveRegionMode.Polite
                                traversalIndex = 100f
                            }
                    )
                }
            }
        }
    }
}
