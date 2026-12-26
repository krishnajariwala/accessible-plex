package com.accessibleplex.tv.ui.screens

import androidx.compose.foundation.background
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.paneTitle
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.tv.material3.Button
import androidx.tv.material3.Card
import androidx.tv.material3.CardDefaults
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.Text
import coil.compose.AsyncImage
import coil.request.ImageRequest
import com.accessibleplex.tv.data.PlexMediaItem
import com.accessibleplex.tv.data.PlexStream
import com.accessibleplex.tv.data.TvAppSettings
import com.accessibleplex.tv.plex.PlexLibraryService
import com.accessibleplex.tv.ui.theme.PlexPalette
import kotlinx.coroutines.delay

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun DetailScreen(
    item: PlexMediaItem,
    children: List<PlexMediaItem>,
    selectedAudio: PlexStream?,
    selectedSubtitle: PlexStream?,
    settings: TvAppSettings,
    announceAd: Boolean,
    libraryService: PlexLibraryService,
    onPlay: (PlexMediaItem, Boolean) -> Unit,
    onToggleWatched: (PlexMediaItem) -> Unit,
    onCycleAudio: () -> Unit,
    onCycleSubtitle: () -> Unit,
    onTogglePassthrough: () -> Unit,
    onToggleContinuousAiAd: () -> Unit,
    onOpenChild: (PlexMediaItem) -> Unit,
    onBack: () -> Unit
) {
    val context = LocalContext.current
    val playFocus = remember { FocusRequester() }
    LaunchedEffect(item.ratingKey) {
        delay(150L)
        runCatching { playFocus.requestFocus() }
    }

    val backdropUrl = libraryService.buildPosterUrl(item.server, item.artPath.ifBlank { item.thumbPath }, 1280, 720)
    val posterUrl = libraryService.buildPosterUrl(item.server, item.thumbPath, 340, 510)
    val audioTracks = item.bestVersion?.audioStreams.orEmpty()
    val subtitleTracks = item.bestVersion?.subtitleStreams.orEmpty()

    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(PlexPalette.BgPrimary)
            .semantics { paneTitle = item.displayTitle }
    ) {
        if (backdropUrl.isNotBlank()) {
            AsyncImage(
                model = ImageRequest.Builder(context)
                    .data(backdropUrl)
                    .addHeader("X-Plex-Token", item.server.accessToken)
                    .crossfade(true)
                    .build(),
                contentDescription = null,
                contentScale = ContentScale.Crop,
                alpha = 0.30f,
                modifier = Modifier.fillMaxSize()
            )
            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .background(
                        Brush.verticalGradient(
                            colors = listOf(Color(0xBB0F1117), Color(0xEE0F1117), PlexPalette.BgPrimary)
                        )
                    )
            )
        }

        LazyColumn(
            contentPadding = PaddingValues(horizontal = 40.dp, vertical = 28.dp),
            verticalArrangement = Arrangement.spacedBy(18.dp),
            modifier = Modifier.fillMaxSize()
        ) {
            item {
                Row(horizontalArrangement = Arrangement.spacedBy(28.dp)) {
                    Box(
                        modifier = Modifier
                            .width(200.dp)
                            .height(295.dp)
                            .clip(RoundedCornerShape(12.dp))
                            .background(PlexPalette.BgCard)
                    ) {
                        if (posterUrl.isNotBlank()) {
                            AsyncImage(
                                model = ImageRequest.Builder(context)
                                    .data(posterUrl)
                                    .addHeader("X-Plex-Token", item.server.accessToken)
                                    .build(),
                                contentDescription = null,
                                contentScale = ContentScale.Crop,
                                modifier = Modifier.fillMaxSize()
                            )
                        }
                    }

                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = item.displayTitle,
                            fontSize = 34.sp,
                            fontWeight = FontWeight.Bold,
                            color = PlexPalette.TextPrimary,
                            modifier = Modifier.semantics { heading() }
                        )
                        if (item.tagline.isNotBlank()) {
                            Spacer(Modifier.height(4.dp))
                            Text(
                                text = item.tagline,
                                fontSize = 15.sp,
                                color = PlexPalette.FocusGold
                            )
                        }
                        Spacer(Modifier.height(10.dp))
                        Row(
                            horizontalArrangement = Arrangement.spacedBy(8.dp),
                            modifier = Modifier.horizontalScroll(rememberScrollState())
                        ) {
                            if (item.year > 0) {
                                PillBadge(item.year.toString(), PlexPalette.BgCard, PlexPalette.TextSecondary)
                            }
                            if (item.contentRating.isNotBlank()) {
                                PillBadge(item.contentRating, PlexPalette.BgCard, PlexPalette.TextPrimary)
                            }
                            val runtime = PlexMediaItem.formatDuration(item.durationMs)
                            if (runtime.isNotBlank()) {
                                PillBadge(runtime, PlexPalette.BgCard, PlexPalette.TextSecondary)
                            }
                            if (item.resolutionBadge.isNotBlank()) {
                                PillBadge(item.resolutionBadge, PlexPalette.BgCard, PlexPalette.TextPrimary)
                            }
                            if (item.audioBadge.isNotBlank()) {
                                PillBadge(item.audioBadge, Color(0x33E5A00D), PlexPalette.FocusGold)
                            }
                            if (item.hasAudioDescription) {
                                PillBadge("AD Available", Color(0x283ECF8E), PlexPalette.SuccessGreen)
                            }
                            if (item.server.name.isNotBlank()) {
                                PillBadge(item.server.name, PlexPalette.BgCard, PlexPalette.TextSecondary)
                            }
                        }

                        Spacer(Modifier.height(18.dp))
                        val primaryLabel = when {
                            item.isInProgress -> "Resume (${PlexMediaItem.formatTime(item.viewOffsetMs)})"
                            item.type == "show" -> "Play Show"
                            item.type == "season" -> "Play Season"
                            else -> "Play"
                        }
                        Row(
                            horizontalArrangement = Arrangement.spacedBy(12.dp),
                            modifier = Modifier.horizontalScroll(rememberScrollState())
                        ) {
                            Button(
                                onClick = { onPlay(item, true) },
                                modifier = Modifier
                                    .focusRequester(playFocus)
                                    .semantics(mergeDescendants = true) {
                                        contentDescription = primaryLabel
                                    }
                            ) {
                                Text(primaryLabel, modifier = Modifier.clearAndSetSemantics {})
                            }
                            if (item.isInProgress || item.isWatched) {
                                Button(
                                    onClick = { onPlay(item, false) },
                                    modifier = Modifier.semantics(mergeDescendants = true) {
                                        contentDescription = "Play From Start"
                                    }
                                ) {
                                    Text("Play From Start", modifier = Modifier.clearAndSetSemantics {})
                                }
                            }
                            val watchedLabel = if (item.isWatched) "Mark Unwatched" else "Mark Watched"
                            Button(
                                onClick = { onToggleWatched(item) },
                                modifier = Modifier.semantics(mergeDescendants = true) {
                                    contentDescription = watchedLabel
                                }
                            ) {
                                Text(watchedLabel, modifier = Modifier.clearAndSetSemantics {})
                            }
                            Button(
                                onClick = onBack,
                                modifier = Modifier.semantics(mergeDescendants = true) {
                                    contentDescription = "Go back"
                                }
                            ) {
                                Text("Back", modifier = Modifier.clearAndSetSemantics {})
                            }
                        }

                        Spacer(Modifier.height(14.dp))
                        Text(
                            text = "Playback Options",
                            fontSize = 14.sp,
                            fontWeight = FontWeight.SemiBold,
                            color = PlexPalette.TextSecondary
                        )
                        Spacer(Modifier.height(8.dp))
                        Row(
                            horizontalArrangement = Arrangement.spacedBy(10.dp),
                            modifier = Modifier.horizontalScroll(rememberScrollState())
                        ) {
                            if (audioTracks.isNotEmpty()) {
                                val audioLabel = "Audio: ${selectedAudio?.friendlyLabel ?: audioTracks.first().friendlyLabel}"
                                Button(
                                    onClick = onCycleAudio,
                                    modifier = Modifier.semantics(mergeDescendants = true) {
                                        contentDescription = "$audioLabel. Press Select to switch audio track."
                                    }
                                ) {
                                    Text(audioLabel, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.clearAndSetSemantics {})
                                }
                            }
                            if (subtitleTracks.isNotEmpty()) {
                                val subLabel = "Subtitles: ${selectedSubtitle?.friendlyLabel ?: "Off"}"
                                Button(
                                    onClick = onCycleSubtitle,
                                    modifier = Modifier.semantics(mergeDescendants = true) {
                                        contentDescription = "$subLabel. Press Select to switch subtitles."
                                    }
                                ) {
                                    Text(subLabel, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.clearAndSetSemantics {})
                                }
                            }
                            val modeLabel = "Audio Mode: ${if (settings.enablePassthrough) "HDMI Passthrough" else "Decoded PCM"}"
                            Button(
                                onClick = onTogglePassthrough,
                                modifier = Modifier.semantics(mergeDescendants = true) {
                                    contentDescription = "$modeLabel. Press Select to toggle."
                                }
                            ) {
                                Text(modeLabel, modifier = Modifier.clearAndSetSemantics {})
                            }
                            val aiAdLabel = "AI Audio Description: ${if (settings.enableContinuousAiAd) "On" else "Off"}"
                            Button(
                                onClick = onToggleContinuousAiAd,
                                modifier = Modifier.semantics(mergeDescendants = true) {
                                    contentDescription = "$aiAdLabel. Press Select to toggle."
                                }
                            ) {
                                Text(aiAdLabel, modifier = Modifier.clearAndSetSemantics {})
                            }
                        }
                    }
                }
            }

            item {
                val fullInfo = item.fullInformationText(announceAd)
                Card(
                    onClick = {},
                    colors = CardDefaults.colors(containerColor = PlexPalette.BgSecondary),
                    modifier = Modifier
                        .fillMaxWidth()
                        .semantics(mergeDescendants = true) {
                            contentDescription = fullInfo
                        }
                ) {
                    Column(
                        verticalArrangement = Arrangement.spacedBy(8.dp),
                        modifier = Modifier
                            .padding(18.dp)
                            .clearAndSetSemantics {}
                    ) {
                        Text(
                            text = "Information & Summary",
                            fontSize = 18.sp,
                            fontWeight = FontWeight.SemiBold,
                            color = PlexPalette.FocusGold
                        )
                        Text(
                            text = item.summary.ifBlank { "No summary available." },
                            fontSize = 15.sp,
                            lineHeight = 22.sp,
                            color = PlexPalette.TextPrimary
                        )
                        val metaLines = buildList {
                            if (item.genres.isNotEmpty()) add("Genres: ${item.genres.joinToString(", ")}")
                            if (item.directors.isNotEmpty()) add("Director: ${item.directors.joinToString(", ")}")
                            if (item.cast.isNotEmpty()) add("Cast: ${item.cast.joinToString(", ")}")
                            if (item.studio.isNotBlank()) add("Studio: ${item.studio}")
                            val rt = PlexMediaItem.formatDuration(item.durationMs)
                            if (rt.isNotBlank()) add("Runtime: $rt")
                            if (item.server.name.isNotBlank()) add("Server: ${item.server.name}")
                        }
                        if (metaLines.isNotEmpty()) {
                            Spacer(Modifier.height(4.dp))
                            metaLines.forEach { line ->
                                Text(text = line, fontSize = 14.sp, color = PlexPalette.TextSecondary)
                            }
                        }
                    }
                }
            }

            if (children.isNotEmpty()) {
                item {
                    Spacer(Modifier.height(4.dp))
                    Text(
                        text = if (item.type == "show") "Seasons (${children.size})" else "Episodes (${children.size})",
                        fontSize = 22.sp,
                        fontWeight = FontWeight.SemiBold,
                        color = PlexPalette.TextPrimary,
                        modifier = Modifier.semantics { heading() }
                    )
                }
                items(children, key = { it.ratingKey }) { child ->
                    Card(
                        onClick = { onOpenChild(child) },
                        modifier = Modifier
                            .fillMaxWidth()
                            .semantics(mergeDescendants = true) {
                                contentDescription = child.accessibleSummary(announceAd)
                            }
                    ) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            modifier = Modifier.padding(14.dp).clearAndSetSemantics {}
                        ) {
                            Column(modifier = Modifier.weight(1f)) {
                                Text(child.title, fontSize = 17.sp, fontWeight = FontWeight.SemiBold, color = PlexPalette.TextPrimary)
                                Text(child.subtitleLine, fontSize = 13.sp, color = PlexPalette.TextSecondary)
                            }
                            if (child.hasAudioDescription) {
                                PillBadge("AD", Color(0x283ECF8E), PlexPalette.SuccessGreen)
                            }
                        }
                    }
                }
            }
        }
    }
}
