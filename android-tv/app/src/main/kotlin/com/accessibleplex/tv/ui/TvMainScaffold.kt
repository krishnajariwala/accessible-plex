package com.accessibleplex.tv.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.tv.material3.DrawerValue
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.NavigationDrawer
import androidx.tv.material3.NavigationDrawerItem
import androidx.tv.material3.NavigationDrawerScope
import androidx.tv.material3.Text
import androidx.tv.material3.rememberDrawerState
import com.accessibleplex.tv.ui.screens.DetailScreen
import com.accessibleplex.tv.ui.screens.GridBrowseScreen
import com.accessibleplex.tv.ui.screens.HomeScreen
import com.accessibleplex.tv.ui.screens.InvitesScreen
import com.accessibleplex.tv.ui.screens.LoginScreen
import com.accessibleplex.tv.ui.screens.PlayerScreen
import com.accessibleplex.tv.ui.screens.ServersScreen
import com.accessibleplex.tv.ui.screens.SettingsScreen
import com.accessibleplex.tv.ui.screens.UpdateAvailableDialog
import com.accessibleplex.tv.ui.theme.PlexPalette

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun TvMainScaffold(
    vm: TvAppViewModel,
    state: TvUiState,
    playerState: com.accessibleplex.tv.playback.PlayerUiState,
    continuousAiAdActive: Boolean
) {
    if (state.route != TvRoute.PLAYER && state.showUpdateDialog) {
        state.availableUpdate?.let { upd ->
            UpdateAvailableDialog(
                update = upd,
                updateProgress = state.updateProgress,
                statusText = state.updateStatusText,
                onInstall = { vm.installAvailableUpdate() },
                onDismiss = { vm.dismissUpdate() }
            )
        }
    }

    if (state.route == TvRoute.LOGIN) {
        LoginScreen(
            pin = state.activePin,
            statusMessage = state.statusMessage,
            isLoading = state.isLoading,
            onReadCodeSlowly = { vm.readPinCodeSlowly() },
            onSpeakCharacter = { idx, ch -> vm.speakSinglePinCharacter(idx, ch) },
            onRequestNewCode = { vm.startPlexPinLogin() }
        )
        return
    }

    if (state.route == TvRoute.PLAYER) {
        PlayerScreen(
            title = state.detailItem?.displayTitle ?: "Playing",
            playerEngine = vm.playerEngine,
            playerState = playerState,
            continuousAiAdActive = continuousAiAdActive,
            statusMessage = state.statusMessage,
            onDescribeSceneNow = { vm.adEngine.describeSceneNow() },
            onToggleContinuousAiAd = { vm.adEngine.toggleContinuousAd() },
            onPauseStateChanged = { paused, pos -> vm.onPlaybackPauseToggled(paused, pos) },
            onStop = { vm.stopPlayback() }
        )
        return
    }

    if (state.route == TvRoute.DETAIL) {
        state.detailItem?.let { item ->
            DetailScreen(
                item = item,
                children = state.detailChildren,
                selectedAudio = state.detailSelectedAudio,
                selectedSubtitle = state.detailSelectedSub,
                settings = state.settings,
                announceAd = state.settings.announceAdWhileBrowsing,
                libraryService = vm.libraryService,
                onPlay = { media, resume -> vm.playItem(media, resume) },
                onToggleWatched = { vm.toggleWatched(it) },
                onCycleAudio = { vm.cycleDetailAudioTrack() },
                onCycleSubtitle = { vm.cycleDetailSubtitleTrack() },
                onTogglePassthrough = {
                    val next = !state.settings.enablePassthrough
                    vm.updateSettings(
                        { it.copy(enablePassthrough = next) },
                        if (next) "HDMI Passthrough enabled" else "Decoded PCM Mix Mode enabled"
                    )
                },
                onToggleContinuousAiAd = {
                    val next = !state.settings.enableContinuousAiAd
                    vm.updateSettings(
                        { it.copy(enableContinuousAiAd = next) },
                        if (next) "Continuous AI Audio Description on" else "Continuous AI Audio Description off"
                    )
                },
                onOpenChild = { child -> vm.openDetail(child, siblings = state.detailChildren) },
                onBack = { vm.navigateBack() }
            )
            return
        }
    }

    val drawerState = rememberDrawerState(initialValue = DrawerValue.Closed)
    val activeServer = state.servers.firstOrNull { it.clientIdentifier == state.selectedServerId && it.isReachable }

    NavigationDrawer(
        drawerState = drawerState,
        drawerContent = {
            Column(
                modifier = Modifier
                    .fillMaxHeight()
                    .width(260.dp)
                    .background(PlexPalette.BgSecondary)
                    .padding(horizontal = 12.dp, vertical = 20.dp)
                    .verticalScroll(rememberScrollState()),
                verticalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Text(
                    "Accessible Plex",
                    fontSize = 20.sp,
                    fontWeight = FontWeight.Bold,
                    color = PlexPalette.AccentAmber,
                    modifier = Modifier.padding(horizontal = 8.dp, vertical = 6.dp)
                )

                AccessibleDrawerItem(
                    label = "Home",
                    glyph = "⌂",
                    selected = state.route == TvRoute.HOME,
                    onClick = { vm.openHome() }
                )

                AccessibleDrawerItem(
                    label = "Search",
                    glyph = "⌕",
                    selected = state.route == TvRoute.SEARCH,
                    onClick = { vm.openSearch() }
                )

                val serversLabel = when {
                    activeServer != null -> "Servers: ${activeServer.name}"
                    state.servers.isNotEmpty() -> "Servers (${state.servers.size})"
                    else -> "Servers"
                }
                AccessibleDrawerItem(
                    label = serversLabel,
                    glyph = "▤",
                    selected = state.route == TvRoute.SERVERS,
                    onClick = { vm.openServers() }
                )

                val invitesLabel = if (state.pendingInvites.isNotEmpty()) {
                    "Invites (${state.pendingInvites.size})"
                } else "Invites"
                AccessibleDrawerItem(
                    label = invitesLabel,
                    glyph = "✉",
                    selected = state.route == TvRoute.INVITES,
                    onClick = { vm.openInvites() }
                )

                val drawerServers = if (activeServer != null) listOf(activeServer) else state.servers.filter { it.isReachable }
                drawerServers.forEach { server ->
                    Spacer(Modifier.height(6.dp))
                    Text(
                        server.name,
                        fontSize = 12.sp,
                        fontWeight = FontWeight.SemiBold,
                        color = PlexPalette.TextSecondary,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.padding(horizontal = 10.dp)
                    )
                    server.libraries.forEach { lib ->
                        val libLabel = if (drawerServers.size > 1) "${lib.title}, ${server.name}" else lib.title
                        AccessibleDrawerItem(
                            label = libLabel,
                            glyph = "▸",
                            selected = state.route == TvRoute.LIBRARY && state.selectedLibrary?.key == lib.key && state.selectedLibrary.server.clientIdentifier == server.clientIdentifier,
                            onClick = { vm.openLibrary(lib) }
                        )
                    }
                }

                Spacer(Modifier.height(8.dp))
                AccessibleDrawerItem(
                    label = "Settings",
                    glyph = "⚙",
                    selected = state.route == TvRoute.SETTINGS,
                    onClick = { vm.openSettings() }
                )
            }
        }
    ) {
        Column(modifier = Modifier.fillMaxSize().background(PlexPalette.BgPrimary)) {
            Box(modifier = Modifier.weight(1f)) {
                when (state.route) {
                    TvRoute.HOME -> HomeScreen(
                        continueWatching = state.continueWatching,
                        recentlyAdded = state.recentlyAdded,
                        announceAd = state.settings.announceAdWhileBrowsing,
                        libraryService = vm.libraryService,
                        activeServerName = activeServer?.name,
                        onItemClick = { vm.openDetail(it) }
                    )
                    TvRoute.SERVERS -> ServersScreen(
                        servers = state.servers,
                        selectedServerId = state.selectedServerId,
                        isLoading = state.isLoading,
                        onSelectAllServers = { vm.selectServer(null) },
                        onSelectServer = { vm.selectServer(it) },
                        onOpenServerHome = { vm.openServerHome(it) },
                        onOpenLibrary = { vm.openLibrary(it) },
                        onRefreshServers = { vm.refreshServersAndHome() }
                    )
                    TvRoute.SEARCH -> GridBrowseScreen(
                        heading = state.browseHeading,
                        items = state.browseItems,
                        announceAd = state.settings.announceAdWhileBrowsing,
                        libraryService = vm.libraryService,
                        showSearchBox = true,
                        searchQuery = state.searchQuery,
                        onSearchQueryChange = { vm.updateSearchQuery(it) },
                        onExecuteSearch = { vm.executeSearch() },
                        onItemClick = { vm.openDetail(it) }
                    )
                    TvRoute.LIBRARY -> GridBrowseScreen(
                        heading = state.browseHeading,
                        items = state.browseItems,
                        announceAd = state.settings.announceAdWhileBrowsing,
                        libraryService = vm.libraryService,
                        onItemClick = { vm.openDetail(it) }
                    )
                    TvRoute.INVITES -> InvitesScreen(
                        pendingInvites = state.pendingInvites,
                        acceptedShares = state.acceptedShares,
                        onAccept = { vm.acceptInvite(it) },
                        onDecline = { vm.declineInvite(it) },
                        onRefresh = { vm.refreshInvites() }
                    )
                    TvRoute.SETTINGS -> SettingsScreen(
                        settings = state.settings,
                        passthroughStatus = state.passthroughStatus,
                        username = state.username,
                        geminiKeySet = state.geminiKeySet,
                        claudeKeySet = state.claudeKeySet,
                        openAiKeySet = state.openAiKeySet,
                        updateStatusText = state.updateStatusText,
                        hasUpdateAvailable = state.availableUpdate != null,
                        onUpdateSettings = { transform, msg -> vm.updateSettings(transform, msg) },
                        onSaveApiKey = { provider, key -> vm.saveApiKey(provider, key) },
                        onClearApiKeys = { vm.clearApiKeys() },
                        onTestEarconAndVoice = { vm.testEarconAndVoice() },
                        onCheckForUpdates = { vm.checkForUpdates(silentIfCurrent = false) },
                        onInstallUpdate = { vm.installAvailableUpdate() },
                        onRefreshServers = { vm.refreshServersAndHome() },
                        onSignOut = { vm.signOut() }
                    )
                    else -> {}
                }
            }

            // Accessible LiveRegion status bar
            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .background(PlexPalette.BgSecondary)
                    .padding(horizontal = 24.dp, vertical = 8.dp)
            ) {
                Text(
                    text = state.statusMessage,
                    fontSize = 13.sp,
                    color = PlexPalette.TextSecondary,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite }
                )
            }
        }
    }
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
private fun NavigationDrawerScope.AccessibleDrawerItem(
    label: String,
    glyph: String,
    selected: Boolean,
    onClick: () -> Unit
) {
    NavigationDrawerItem(
        selected = selected,
        onClick = onClick,
        modifier = Modifier.semantics { contentDescription = label },
        leadingContent = {
            Text(glyph, modifier = Modifier.clearAndSetSemantics {})
        }
    ) {
        Text(
            text = label,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis,
            modifier = Modifier.clearAndSetSemantics {}
        )
    }
}
