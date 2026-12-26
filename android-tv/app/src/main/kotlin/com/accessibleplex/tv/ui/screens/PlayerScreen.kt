package com.accessibleplex.tv.ui.screens

import android.view.KeyEvent
import android.view.SurfaceView
import androidx.compose.foundation.background
import androidx.compose.foundation.focusable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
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
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.tv.material3.Button
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.Text
import com.accessibleplex.tv.data.PlexMediaItem
import com.accessibleplex.tv.playback.AccessiblePlayerEngine
import com.accessibleplex.tv.playback.PlayerUiState
import com.accessibleplex.tv.ui.theme.PlexPalette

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
    onStop: () -> Unit
) {
    var showOverlay by remember { mutableStateOf(true) }
    val surfaceFocus = remember { FocusRequester() }
    val pauseBtnFocus = remember { FocusRequester() }

    LaunchedEffect(showOverlay) {
        runCatching {
            if (showOverlay) pauseBtnFocus.requestFocus() else surfaceFocus.requestFocus()
        }
    }

    DisposableEffect(Unit) {
        onDispose { playerEngine.attachSurfaceView(null) }
    }

    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(Color.Black)
            .focusRequester(surfaceFocus)
            .focusable()
            .onPreviewKeyEvent { keyEvent ->
                val native = keyEvent.nativeKeyEvent
                if (native.action != KeyEvent.ACTION_DOWN) return@onPreviewKeyEvent false
                when (native.keyCode) {
                    KeyEvent.KEYCODE_MEDIA_PLAY_PAUSE -> {
                        playerEngine.togglePause()
                        showOverlay = true
                        true
                    }
                    KeyEvent.KEYCODE_MEDIA_PLAY -> {
                        playerEngine.resume()
                        true
                    }
                    KeyEvent.KEYCODE_MEDIA_PAUSE -> {
                        playerEngine.pause()
                        showOverlay = true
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
                    KeyEvent.KEYCODE_DPAD_CENTER, KeyEvent.KEYCODE_ENTER -> {
                        if (!showOverlay) {
                            showOverlay = true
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
                SurfaceView(ctx).also { sv ->
                    sv.keepScreenOn = true
                    playerEngine.attachSurfaceView(sv)
                }
            },
            modifier = Modifier.fillMaxSize()
        )

        if (showOverlay) {
            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .align(Alignment.BottomCenter)
                    .background(Color(0xDD0F1117))
                    .padding(horizontal = 32.dp, vertical = 20.dp)
            ) {
                Column {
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
                        val modeLabel = when {
                            playerState.audioReleasedForPause -> "HDMI Released (TalkBack Ready)"
                            playerState.isPassthroughActive -> "Passthrough Active"
                            else -> "Decoded PCM (Mix Mode)"
                        }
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
                            color = PlexPalette.FocusGold,
                            modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite }
                        )
                    }

                    Spacer(Modifier.height(14.dp))
                    Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        Button(
                            onClick = { playerEngine.togglePause() },
                            modifier = Modifier.focusRequester(pauseBtnFocus)
                        ) {
                            Text(if (playerState.isPaused) "Resume" else "Pause")
                        }
                        Button(
                            onClick = { playerEngine.seekRelative(-15_000L) },
                            modifier = Modifier.clearAndSetSemantics {
                                role = Role.Button
                                contentDescription = "Rewind 15 seconds"
                            }
                        ) { Text("-15s") }
                        Button(
                            onClick = { playerEngine.seekRelative(30_000L) },
                            modifier = Modifier.clearAndSetSemantics {
                                role = Role.Button
                                contentDescription = "Fast forward 30 seconds"
                            }
                        ) { Text("+30s") }
                        if (playerState.activeMarker != null) {
                            Button(onClick = { playerEngine.skipActiveMarker() }) {
                                Text(playerState.activeMarker.label)
                            }
                        }
                        Button(onClick = {
                            val tracks = playerState.audioTracks
                            if (tracks.size > 1) {
                                val cur = tracks.indexOfFirst { it.isSelected }.coerceAtLeast(0)
                                playerEngine.selectAudioTrack(tracks[(cur + 1) % tracks.size])
                            }
                        }) { Text("Audio Track") }
                        Button(onClick = {
                            val subs = playerState.subtitleTracks
                            val cur = subs.indexOfFirst { it.isSelected }
                            val next = if (cur == -1) subs.firstOrNull() else subs.getOrNull(cur + 1)
                            playerEngine.selectSubtitleTrack(next)
                        }) { Text("Subtitles") }
                        Button(onClick = onDescribeSceneNow) { Text("Describe Scene") }
                        Button(onClick = onToggleContinuousAiAd) {
                            Text(if (continuousAiAdActive) "AI AD: On" else "AI AD: Off")
                        }
                        Button(onClick = {
                            playerEngine.switchPassthroughModeInPlace(!playerState.isPassthroughActive)
                        }) {
                            Text(if (playerState.isPassthroughActive) "Switch to PCM" else "Enable Passthrough")
                        }
                        Button(onClick = onStop) { Text("Stop") }
                    }
                }
            }
        }
    }
}
