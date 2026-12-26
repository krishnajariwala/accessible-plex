package com.accessibleplex.tv.ui.screens

import androidx.compose.foundation.background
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
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.tv.material3.Button
import androidx.tv.material3.Card
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.Text
import coil.compose.AsyncImage
import coil.request.ImageRequest
import com.accessibleplex.tv.data.PlexMediaItem
import com.accessibleplex.tv.plex.PlexLibraryService
import com.accessibleplex.tv.ui.theme.PlexPalette

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun DetailScreen(
    item: PlexMediaItem,
    children: List<PlexMediaItem>,
    announceAd: Boolean,
    libraryService: PlexLibraryService,
    onPlay: (PlexMediaItem, Boolean) -> Unit,
    onToggleWatched: (PlexMediaItem) -> Unit,
    onOpenChild: (PlexMediaItem) -> Unit
) {
    val context = LocalContext.current
    val playFocus = remember { FocusRequester() }
    LaunchedEffect(item.ratingKey) { runCatching { playFocus.requestFocus() } }

    val backdropUrl = libraryService.buildPosterUrl(item.server, item.artPath.ifBlank { item.thumbPath }, 1280, 720)
    val posterUrl = libraryService.buildPosterUrl(item.server, item.thumbPath, 340, 510)

    Box(modifier = Modifier.fillMaxSize().background(PlexPalette.BgPrimary)) {
        if (backdropUrl.isNotBlank()) {
            AsyncImage(
                model = ImageRequest.Builder(context)
                    .data(backdropUrl)
                    .addHeader("X-Plex-Token", item.server.accessToken)
                    .crossfade(true)
                    .build(),
                contentDescription = null,
                contentScale = ContentScale.Crop,
                alpha = 0.28f,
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
            contentPadding = PaddingValues(horizontal = 36.dp, vertical = 24.dp),
            verticalArrangement = Arrangement.spacedBy(16.dp),
            modifier = Modifier.fillMaxSize()
        ) {
            item {
                Row(horizontalArrangement = Arrangement.spacedBy(24.dp)) {
                    Box(
                        modifier = Modifier
                            .width(190.dp)
                            .height(280.dp)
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
                            fontSize = 32.sp,
                            fontWeight = FontWeight.Bold,
                            color = PlexPalette.TextPrimary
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
                        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            if (item.resolutionBadge.isNotBlank()) {
                                PillBadge(item.resolutionBadge, PlexPalette.BgCard, PlexPalette.TextPrimary)
                            }
                            if (item.audioBadge.isNotBlank()) {
                                PillBadge(item.audioBadge, Color(0x33E5A00D), PlexPalette.FocusGold)
                            }
                            if (item.hasAudioDescription) {
                                PillBadge("AD Available", Color(0x283ECF8E), PlexPalette.SuccessGreen)
                            }
                            if (item.year > 0) {
                                PillBadge(item.year.toString(), PlexPalette.BgCard, PlexPalette.TextSecondary)
                            }
                        }
                        Spacer(Modifier.height(12.dp))
                        Text(
                            text = item.summary.ifBlank { "No summary available." },
                            fontSize = 15.sp,
                            lineHeight = 22.sp,
                            color = PlexPalette.TextPrimary,
                            maxLines = 4,
                            overflow = TextOverflow.Ellipsis
                        )
                        Spacer(Modifier.height(18.dp))
                        Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                            Button(
                                onClick = { onPlay(item, true) },
                                modifier = Modifier.focusRequester(playFocus)
                            ) {
                                Text(
                                    if (item.isInProgress) "Resume (${PlexMediaItem.formatTime(item.viewOffsetMs)})"
                                    else "Play"
                                )
                            }
                            if (item.isInProgress) {
                                Button(onClick = { onPlay(item, false) }) {
                                    Text("Play From Start")
                                }
                            }
                            Button(onClick = { onToggleWatched(item) }) {
                                Text(if (item.isWatched) "Mark Unwatched" else "Mark Watched")
                            }
                        }
                    }
                }
            }

            if (children.isNotEmpty()) {
                item {
                    Spacer(Modifier.height(8.dp))
                    Text(
                        text = if (item.type == "show") "Seasons (${children.size})" else "Episodes (${children.size})",
                        fontSize = 22.sp,
                        fontWeight = FontWeight.SemiBold,
                        color = PlexPalette.TextPrimary
                    )
                }
                items(children, key = { it.ratingKey }) { child ->
                    Card(
                        onClick = { onOpenChild(child) },
                        modifier = Modifier
                            .fillMaxWidth()
                            .clearAndSetSemantics {
                                role = Role.Button
                                contentDescription = child.accessibleSummary(announceAd)
                            }
                    ) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            modifier = Modifier.padding(14.dp)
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
