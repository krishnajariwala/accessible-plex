package com.accessibleplex.tv.ui.screens

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.paneTitle
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.tv.material3.Border
import androidx.tv.material3.Button
import androidx.tv.material3.Card
import androidx.tv.material3.CardDefaults
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.Text
import com.accessibleplex.tv.data.PlexLibrarySection
import com.accessibleplex.tv.data.PlexServer
import com.accessibleplex.tv.ui.theme.PlexPalette
import kotlinx.coroutines.delay

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun ServersScreen(
    servers: List<PlexServer>,
    selectedServerId: String?,
    isLoading: Boolean,
    onSelectAllServers: () -> Unit,
    onSelectServer: (PlexServer) -> Unit,
    onOpenServerHome: (PlexServer) -> Unit,
    onOpenLibrary: (PlexLibrarySection) -> Unit,
    onRefreshServers: () -> Unit
) {
    val firstFocus = remember { FocusRequester() }
    val activeServer = servers.firstOrNull { it.clientIdentifier == selectedServerId && it.isReachable }
    val onlineCount = servers.count { it.isReachable }

    LaunchedEffect(Unit) {
        delay(150L)
        runCatching { firstFocus.requestFocus() }
    }

    LazyColumn(
        modifier = Modifier
            .fillMaxSize()
            .semantics { paneTitle = "Plex Servers" },
        contentPadding = PaddingValues(horizontal = 36.dp, vertical = 24.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp)
    ) {
        item {
            Text(
                text = "Plex Servers",
                fontSize = 28.sp,
                fontWeight = FontWeight.Bold,
                color = PlexPalette.AccentAmber,
                modifier = Modifier.semantics { heading() }
            )
            Spacer(Modifier.height(6.dp))
            Text(
                text = "$onlineCount of ${servers.size} servers online · Viewing: ${activeServer?.name ?: "All Servers"}",
                fontSize = 15.sp,
                color = PlexPalette.TextSecondary
            )
            Spacer(Modifier.height(14.dp))
            Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                val allLabel = if (selectedServerId == null) "All Servers (Active)" else "All Servers"
                Button(
                    onClick = onSelectAllServers,
                    modifier = Modifier
                        .then(if (servers.isEmpty()) Modifier.focusRequester(firstFocus) else Modifier)
                        .semantics(mergeDescendants = true) {
                            contentDescription = if (selectedServerId == null) {
                                "All Servers, currently active"
                            } else {
                                "Show All Servers"
                            }
                        }
                ) {
                    Text(allLabel, modifier = Modifier.clearAndSetSemantics {})
                }
                Button(
                    onClick = onRefreshServers,
                    modifier = Modifier.semantics(mergeDescendants = true) {
                        contentDescription = "Refresh Servers"
                    }
                ) {
                    Text("Refresh Servers", modifier = Modifier.clearAndSetSemantics {})
                }
            }
        }

        if (servers.isEmpty()) {
            item {
                Text(
                    text = if (isLoading) {
                        "Discovering your Plex servers..."
                    } else {
                        "No Plex servers found yet. Press Refresh Servers to try again."
                    },
                    fontSize = 16.sp,
                    color = PlexPalette.TextSecondary
                )
            }
        } else {
            itemsIndexed(servers, key = { _, server -> server.clientIdentifier }) { index, server ->
                val isSelected = server.clientIdentifier == selectedServerId
                val ownerText = when {
                    server.owned -> "Owned"
                    server.sourceTitle.isNotBlank() -> "Shared from ${server.sourceTitle}"
                    else -> "Shared"
                }
                val libCountText = if (server.isReachable) {
                    val word = if (server.libraries.size == 1) "library" else "libraries"
                    "${server.libraries.size} $word"
                } else ""
                val spokenParts = buildList {
                    add(server.name)
                    add(ownerText)
                    add(server.statusDescription)
                    if (libCountText.isNotBlank()) add(libCountText)
                    if (isSelected) add("Currently selected")
                }
                val spokenLabel = spokenParts.joinToString(", ")

                Card(
                    onClick = { onSelectServer(server) },
                    border = CardDefaults.border(
                        focusedBorder = Border(
                            border = BorderStroke(3.dp, PlexPalette.FocusGold),
                            shape = RoundedCornerShape(12.dp)
                        )
                    ),
                    colors = CardDefaults.colors(containerColor = PlexPalette.BgCard),
                    modifier = Modifier
                        .fillMaxWidth()
                        .then(if (index == 0) Modifier.focusRequester(firstFocus) else Modifier)
                        .semantics(mergeDescendants = true) {
                            contentDescription = spokenLabel
                        }
                ) {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(16.dp)
                            .clearAndSetSemantics {},
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                text = server.name,
                                fontSize = 18.sp,
                                fontWeight = FontWeight.Bold,
                                color = PlexPalette.TextPrimary
                            )
                            Spacer(Modifier.height(4.dp))
                            Text(
                                text = if (libCountText.isNotBlank()) "$ownerText · $libCountText" else ownerText,
                                fontSize = 14.sp,
                                color = PlexPalette.TextSecondary
                            )
                        }
                        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            PillBadge(
                                text = server.ownershipLabel,
                                bg = PlexPalette.BgElevated,
                                fg = PlexPalette.TextSecondary
                            )
                            PillBadge(
                                text = server.statusDescription,
                                bg = if (server.isReachable) Color(0x283ECF8E) else PlexPalette.BgElevated,
                                fg = if (server.isReachable) PlexPalette.SuccessGreen else PlexPalette.TextSecondary
                            )
                            if (isSelected) {
                                PillBadge(
                                    text = "Selected",
                                    bg = Color(0x33E5A00D),
                                    fg = PlexPalette.FocusGold
                                )
                            }
                        }
                    }
                }
            }
        }

        if (activeServer != null && activeServer.isReachable) {
            item {
                Spacer(Modifier.height(8.dp))
                Text(
                    text = "Libraries on ${activeServer.name}",
                    fontSize = 22.sp,
                    fontWeight = FontWeight.SemiBold,
                    color = PlexPalette.TextPrimary,
                    modifier = Modifier.semantics { heading() }
                )
                Spacer(Modifier.height(10.dp))
                Button(
                    onClick = { onOpenServerHome(activeServer) },
                    modifier = Modifier.semantics(mergeDescendants = true) {
                        contentDescription = "Open ${activeServer.name} Home"
                    }
                ) {
                    Text("Open ${activeServer.name} Home", modifier = Modifier.clearAndSetSemantics {})
                }
            }

            if (activeServer.libraries.isEmpty()) {
                item {
                    Text(
                        text = "No libraries reported on ${activeServer.name} yet.",
                        fontSize = 15.sp,
                        color = PlexPalette.TextSecondary
                    )
                }
            } else {
                items(
                    activeServer.libraries,
                    key = { "lib:${activeServer.clientIdentifier}:${it.key}" }
                ) { lib ->
                    val libLabel = "${lib.title} library on ${activeServer.name}"
                    Card(
                        onClick = { onOpenLibrary(lib) },
                        border = CardDefaults.border(
                            focusedBorder = Border(
                                border = BorderStroke(3.dp, PlexPalette.FocusGold),
                                shape = RoundedCornerShape(10.dp)
                            )
                        ),
                        colors = CardDefaults.colors(containerColor = PlexPalette.BgSecondary),
                        modifier = Modifier
                            .fillMaxWidth()
                            .semantics(mergeDescendants = true) {
                                contentDescription = libLabel
                            }
                    ) {
                        Row(
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(14.dp)
                                .clearAndSetSemantics {},
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Text(
                                text = lib.title,
                                fontSize = 17.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = PlexPalette.TextPrimary
                            )
                            PillBadge(
                                text = lib.type.replaceFirstChar { it.uppercase() },
                                bg = PlexPalette.BgElevated,
                                fg = PlexPalette.TextSecondary
                            )
                        }
                    }
                }
            }
        }
    }
}
