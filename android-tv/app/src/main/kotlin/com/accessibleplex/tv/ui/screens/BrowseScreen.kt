package com.accessibleplex.tv.ui.screens

import androidx.compose.foundation.background
import androidx.compose.foundation.border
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
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.OutlinedTextField
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.tv.material3.Border
import androidx.tv.material3.Button
import androidx.tv.material3.Card
import androidx.tv.material3.CardDefaults
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.Text
import coil.compose.AsyncImage
import coil.request.ImageRequest
import androidx.compose.ui.platform.LocalContext
import com.accessibleplex.tv.data.PlexMediaItem
import com.accessibleplex.tv.plex.PlexLibraryService
import com.accessibleplex.tv.ui.theme.PlexPalette

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun HomeScreen(
    continueWatching: List<PlexMediaItem>,
    recentlyAdded: List<PlexMediaItem>,
    announceAd: Boolean,
    libraryService: PlexLibraryService,
    activeServerName: String? = null,
    onItemClick: (PlexMediaItem) -> Unit
) {
    LazyColumn(
        modifier = Modifier.fillMaxSize(),
        contentPadding = PaddingValues(horizontal = 32.dp, vertical = 20.dp),
        verticalArrangement = Arrangement.spacedBy(24.dp)
    ) {
        if (!activeServerName.isNullOrBlank()) {
            item {
                Text(
                    text = "Home — $activeServerName",
                    fontSize = 26.sp,
                    fontWeight = FontWeight.Bold,
                    color = PlexPalette.AccentAmber,
                    modifier = Modifier.semantics { heading() }
                )
            }
        }
        if (continueWatching.isNotEmpty()) {
            item {
                Text(
                    "Continue Watching",
                    fontSize = 24.sp,
                    fontWeight = FontWeight.SemiBold,
                    color = PlexPalette.TextPrimary
                )
                Spacer(Modifier.height(12.dp))
                LazyRow(horizontalArrangement = Arrangement.spacedBy(16.dp)) {
                    items(continueWatching, key = { "cw:${it.server.clientIdentifier}:${it.ratingKey}" }) { item ->
                        MediaPosterCard(item, announceAd, libraryService) { onItemClick(item) }
                    }
                }
            }
        }

        item {
            Text(
                "Recently Added",
                fontSize = 24.sp,
                fontWeight = FontWeight.SemiBold,
                color = PlexPalette.TextPrimary
            )
            Spacer(Modifier.height(12.dp))
            if (recentlyAdded.isEmpty()) {
                Text(
                    "No items found yet. Check server connections in Settings.",
                    fontSize = 16.sp,
                    color = PlexPalette.TextSecondary
                )
            } else {
                LazyRow(horizontalArrangement = Arrangement.spacedBy(16.dp)) {
                    items(recentlyAdded, key = { "ra:${it.server.clientIdentifier}:${it.ratingKey}" }) { item ->
                        MediaPosterCard(item, announceAd, libraryService) { onItemClick(item) }
                    }
                }
            }
        }
    }
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun GridBrowseScreen(
    heading: String,
    items: List<PlexMediaItem>,
    announceAd: Boolean,
    libraryService: PlexLibraryService,
    showSearchBox: Boolean = false,
    searchQuery: String = "",
    onSearchQueryChange: (String) -> Unit = {},
    onExecuteSearch: () -> Unit = {},
    onItemClick: (PlexMediaItem) -> Unit
) {
    Column(
        modifier = Modifier
            .fillMaxSize()
            .padding(horizontal = 32.dp, vertical = 20.dp)
    ) {
        Text(heading, fontSize = 26.sp, fontWeight = FontWeight.Bold, color = PlexPalette.TextPrimary)
        Spacer(Modifier.height(12.dp))

        if (showSearchBox) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(12.dp),
                modifier = Modifier.fillMaxWidth()
            ) {
                OutlinedTextField(
                    value = searchQuery,
                    onValueChange = onSearchQueryChange,
                    label = { Text("Search across all owned and invited servers") },
                    singleLine = true,
                    modifier = Modifier.weight(1f)
                )
                Button(onClick = onExecuteSearch) {
                    Text("Search")
                }
            }
            Spacer(Modifier.height(16.dp))
        }

        LazyVerticalGrid(
            columns = GridCells.Adaptive(minSize = 165.dp),
            horizontalArrangement = Arrangement.spacedBy(16.dp),
            verticalArrangement = Arrangement.spacedBy(18.dp),
            modifier = Modifier.fillMaxSize()
        ) {
            items(items, key = { "${it.server.clientIdentifier}:${it.ratingKey}" }) { item ->
                MediaPosterCard(item, announceAd, libraryService) { onItemClick(item) }
            }
        }
    }
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun MediaPosterCard(
    item: PlexMediaItem,
    announceAd: Boolean,
    libraryService: PlexLibraryService,
    onClick: () -> Unit
) {
    val context = LocalContext.current
    val posterUrl = libraryService.buildPosterUrl(item.server, item.thumbPath, 300, 450)
    val spokenSummary = item.accessibleSummary(announceAd)

    Card(
        onClick = onClick,
        border = CardDefaults.border(
            focusedBorder = Border(
                border = androidx.compose.foundation.BorderStroke(3.dp, PlexPalette.FocusGold),
                shape = RoundedCornerShape(10.dp)
            )
        ),
        colors = CardDefaults.colors(containerColor = PlexPalette.BgCard),
        modifier = Modifier
            .width(165.dp)
            .semantics(mergeDescendants = true) {
                contentDescription = spokenSummary
            }
    ) {
        Column(modifier = Modifier.clearAndSetSemantics {}) {
            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .height(235.dp)
                    .background(PlexPalette.BgElevated)
            ) {
                if (posterUrl.isNotBlank()) {
                    AsyncImage(
                        model = ImageRequest.Builder(context)
                            .data(posterUrl)
                            .addHeader("X-Plex-Token", item.server.accessToken)
                            .crossfade(true)
                            .build(),
                        contentDescription = null,
                        contentScale = ContentScale.Crop,
                        modifier = Modifier.fillMaxSize()
                    )
                }

                if (item.resolutionBadge.isNotBlank()) {
                    PillBadge(
                        text = item.resolutionBadge,
                        bg = Color(0xCC111318),
                        fg = PlexPalette.TextPrimary,
                        modifier = Modifier
                            .align(Alignment.TopStart)
                            .padding(6.dp)
                    )
                }

                if (item.isInProgress) {
                    Box(
                        modifier = Modifier
                            .fillMaxWidth()
                            .height(5.dp)
                            .align(Alignment.BottomStart)
                            .background(Color(0x88000000))
                    ) {
                        Box(
                            modifier = Modifier
                                .fillMaxWidth(item.progressPercent / 100f)
                                .height(5.dp)
                                .background(PlexPalette.AccentAmber)
                        )
                    }
                }
            }

            Column(modifier = Modifier.padding(10.dp)) {
                Text(
                    text = item.title,
                    fontSize = 14.sp,
                    fontWeight = FontWeight.SemiBold,
                    color = PlexPalette.TextPrimary,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
                Spacer(Modifier.height(4.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(5.dp)) {
                    if (item.audioBadge.isNotBlank()) {
                        PillBadge(
                            text = item.audioBadge,
                            bg = Color(0x33E5A00D),
                            fg = PlexPalette.FocusGold
                        )
                    }
                    if (item.hasAudioDescription) {
                        PillBadge(
                            text = "AD",
                            bg = Color(0x283ECF8E),
                            fg = PlexPalette.SuccessGreen
                        )
                    }
                }
            }
        }
    }
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun PillBadge(text: String, bg: Color, fg: Color, modifier: Modifier = Modifier) {
    Box(
        modifier = modifier
            .clip(RoundedCornerShape(6.dp))
            .background(bg)
            .border(1.dp, fg.copy(alpha = 0.45f), RoundedCornerShape(6.dp))
            .padding(horizontal = 6.dp, vertical = 2.dp)
    ) {
        Text(text = text, fontSize = 10.sp, fontWeight = FontWeight.Bold, color = fg, maxLines = 1)
    }
}
