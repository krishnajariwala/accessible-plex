package com.accessibleplex.tv.ui

import android.app.Application
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import com.accessibleplex.tv.BuildConfig
import com.accessibleplex.tv.ai.AiVisionClient
import com.accessibleplex.tv.ai.TvAudioDescriptionEngine
import com.accessibleplex.tv.audio.AudioCapabilityInspector
import com.accessibleplex.tv.audio.EarconCue
import com.accessibleplex.tv.audio.EarconManager
import com.accessibleplex.tv.audio.PassthroughStatus
import com.accessibleplex.tv.audio.PiperTtsManager
import com.accessibleplex.tv.data.AcceptedShare
import com.accessibleplex.tv.data.AdVoiceEngine
import com.accessibleplex.tv.data.AiProvider
import com.accessibleplex.tv.data.PendingServerInvite
import com.accessibleplex.tv.data.PlexLibrarySection
import com.accessibleplex.tv.data.PlexMediaItem
import com.accessibleplex.tv.data.PlexPin
import com.accessibleplex.tv.data.PlexServer
import com.accessibleplex.tv.data.PlexStream
import com.accessibleplex.tv.data.TvAppSettings
import com.accessibleplex.tv.data.TvUpdateInfo
import com.accessibleplex.tv.playback.AccessiblePlayerEngine
import com.accessibleplex.tv.playback.PlayerUiState
import com.accessibleplex.tv.plex.PhoneticCodeFormatter
import com.accessibleplex.tv.plex.PlexAuthService
import com.accessibleplex.tv.plex.PlexInviteService
import com.accessibleplex.tv.plex.PlexLibraryService
import com.accessibleplex.tv.plex.PlexServerService
import com.accessibleplex.tv.security.SecureStore
import com.accessibleplex.tv.updates.TvAppUpdateService
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch

enum class TvRoute {
    LOGIN,
    HOME,
    SEARCH,
    SERVERS,
    LIBRARY,
    DETAIL,
    PLAYER,
    INVITES,
    SETTINGS
}

data class TvUiState(
    val route: TvRoute = TvRoute.HOME,
    val isLoading: Boolean = false,
    val statusMessage: String = "Starting Accessible Plex TV...",
    val username: String = "",
    val activePin: PlexPin? = null,
    val servers: List<PlexServer> = emptyList(),
    val selectedServerId: String? = null,
    val continueWatching: List<PlexMediaItem> = emptyList(),
    val recentlyAdded: List<PlexMediaItem> = emptyList(),
    val browseHeading: String = "Home",
    val browseItems: List<PlexMediaItem> = emptyList(),
    val searchQuery: String = "",
    val selectedLibrary: PlexLibrarySection? = null,
    val detailItem: PlexMediaItem? = null,
    val detailChildren: List<PlexMediaItem> = emptyList(),
    val detailSelectedAudio: PlexStream? = null,
    val detailSelectedSub: PlexStream? = null,
    val pendingInvites: List<PendingServerInvite> = emptyList(),
    val acceptedShares: List<AcceptedShare> = emptyList(),
    val settings: TvAppSettings = TvAppSettings(),
    val passthroughStatus: PassthroughStatus = PassthroughStatus(emptyList(), false, false, false, 2),
    val availableUpdate: TvUpdateInfo? = null,
    val showUpdateDialog: Boolean = false,
    val updateProgress: Int = -1,
    val updateStatusText: String = "",
    val geminiKeySet: Boolean = false,
    val claudeKeySet: Boolean = false,
    val openAiKeySet: Boolean = false
)

class TvAppViewModel(application: Application) : AndroidViewModel(application) {
    val secureStore = SecureStore(application)
    val earconManager = EarconManager(application)
    val ttsManager = PiperTtsManager(application)
    private val clientId = secureStore.clientIdentifier
    val authService = PlexAuthService(clientId)
    val serverService = PlexServerService(clientId)
    val libraryService = PlexLibraryService(clientId)
    val inviteService = PlexInviteService(clientId)
    val updateService = TvAppUpdateService(application)
    private val visionClient = AiVisionClient()

    val playerEngine = AccessiblePlayerEngine(
        context = application,
        libraryService = libraryService,
        onStatusAnnounce = { announce(it) },
        onPlaybackEnded = { item, reachedEof -> handlePlaybackEnded(item, reachedEof) }
    )

    val adEngine = TvAudioDescriptionEngine(
        playerEngine = playerEngine,
        ttsManager = ttsManager,
        visionClient = visionClient,
        secureStore = secureStore,
        onAnnounce = { announce(it) }
    )

    val playerState: StateFlow<PlayerUiState> = playerEngine.state
    val continuousAiAdActive: StateFlow<Boolean> = adEngine.isContinuousActive

    private val _uiState = MutableStateFlow(TvUiState())
    val uiState: StateFlow<TvUiState> = _uiState.asStateFlow()

    private val startedAtMs: Long = System.currentTimeMillis()
    private var pinPollJob: Job? = null
    private var pinReadCount: Int = 0
    private var previousRouteBeforeDetail: TvRoute = TvRoute.HOME
    private var previousRouteBeforeSettings: TvRoute = TvRoute.HOME
    private val detailBackStack = ArrayDeque<Triple<PlexMediaItem, List<PlexMediaItem>, List<PlexMediaItem>>>()
    private var currentDetailSiblings: List<PlexMediaItem> = emptyList()
    private var allContinueWatching: List<PlexMediaItem> = emptyList()
    private var allRecentlyAdded: List<PlexMediaItem> = emptyList()
    private var playQueue: List<PlexMediaItem> = emptyList()
    private var playQueueIndex: Int = -1

    init {
        val loaded = secureStore.loadSettings()
        earconManager.enabled = loaded.enableEarcons
        earconManager.volume = loaded.earconVolume
        val caps = AudioCapabilityInspector.inspect(application)

        _uiState.update {
            it.copy(
                settings = loaded,
                passthroughStatus = caps,
                username = secureStore.username,
                geminiKeySet = secureStore.geminiApiKey.isNotBlank(),
                claudeKeySet = secureStore.claudeApiKey.isNotBlank(),
                openAiKeySet = secureStore.openAiApiKey.isNotBlank()
            )
        }

        earconManager.play(EarconCue.APP_STARTUP)

        if (secureStore.authToken.isBlank()) {
            _uiState.update { it.copy(route = TvRoute.LOGIN) }
            startPlexPinLogin()
        } else {
            refreshServersAndHome()
        }

        if (loaded.autoCheckForUpdates) {
            checkForUpdates(silentIfCurrent = true)
        }
    }

    fun announce(message: String, cue: EarconCue? = null) {
        if (cue != null) earconManager.play(cue)
        _uiState.update { it.copy(statusMessage = message) }
    }

    fun startPlexPinLogin() {
        pinPollJob?.cancel()
        viewModelScope.launch {
            _uiState.update { it.copy(isLoading = true, statusMessage = "Requesting Plex sign-in code...") }
            runCatching { authService.createPin() }
                .onSuccess { pin ->
                    val phoneticMsg = PhoneticCodeFormatter.formatFullPhoneticSpoken(pin.code)
                    _uiState.update {
                        it.copy(
                            route = TvRoute.LOGIN,
                            activePin = pin,
                            isLoading = false,
                            statusMessage = "Go to plex.tv/link on your phone or computer. $phoneticMsg"
                        )
                    }
                    readPinCodeSlowly(announceInLiveRegion = false)
                    pinPollJob = viewModelScope.launch {
                        val startedAt = System.currentTimeMillis()
                        val maxPollMs = 15 * 60 * 1000L
                        while (isActive && System.currentTimeMillis() - startedAt < maxPollMs) {
                            delay(2500L)
                            val token = runCatching { authService.pollPin(pin.id) }.getOrNull()
                            if (!token.isNullOrBlank()) {
                                val user = runCatching { authService.getUser(token) }.getOrNull()
                                secureStore.authToken = token
                                secureStore.username = user?.username ?: "Plex User"
                                secureStore.email = user?.email ?: ""
                                _uiState.update {
                                    it.copy(username = secureStore.username, activePin = null)
                                }
                                announce("Signed in as ${secureStore.username}", EarconCue.SIGNED_IN)
                                refreshServersAndHome()
                                return@launch
                            }
                        }
                        if (isActive) {
                            announce("Sign-in code expired. Select Get New Code to generate another.", EarconCue.ERROR)
                        }
                    }
                }
                .onFailure { ex ->
                    _uiState.update { it.copy(isLoading = false) }
                    announce("Could not start Plex sign-in: ${SecureStore.redactSensitiveText(ex.message)}", EarconCue.ERROR)
                }
        }
    }

    fun readPinCodeSlowly(announceInLiveRegion: Boolean = true) {
        val code = _uiState.value.activePin?.code?.trim()?.uppercase() ?: return
        val spoken = PhoneticCodeFormatter.formatFullPhoneticSpoken(code)
        if (announceInLiveRegion) {
            pinReadCount++
            val suffix = if (pinReadCount % 2 == 0) " " else ""
            _uiState.update { it.copy(statusMessage = "Go to plex.tv/link. $spoken$suffix") }
        }
        viewModelScope.launch {
            ttsManager.stop()
            // Use instant Android built-in TTS on the sign-in screen (no heavy ONNX init during login).
            ttsManager.speak(
                spoken,
                preferPiper = false,
                speed = 0.82f
            )
        }
    }

    fun speakSinglePinCharacter(index: Int, c: Char) {
        val code = _uiState.value.activePin?.code?.trim()?.uppercase() ?: return
        val spoken = PhoneticCodeFormatter.formatCharacterSpoken(index, code.length, c)
        _uiState.update { it.copy(statusMessage = spoken) }
        viewModelScope.launch {
            ttsManager.stop()
            ttsManager.speak(
                spoken,
                preferPiper = false,
                speed = 0.85f
            )
        }
    }

    fun refreshServersAndHome() {
        val token = secureStore.authToken
        if (token.isBlank()) {
            startPlexPinLogin()
            return
        }
        viewModelScope.launch {
            _uiState.update { it.copy(isLoading = true, statusMessage = "Connecting to your Plex servers...") }
            runCatching {
                val servers = serverService.discoverServers(token, _uiState.value.settings.allowInsecureLanHttp)
                val reachable = servers.filter { it.isReachable }
                reachable.forEach { libraryService.getSections(it) }
                val cw = libraryService.getUnifiedContinueWatching(servers)
                val recent = libraryService.getUnifiedRecentlyAdded(servers)
                val invites = inviteService.getReceivedPendingInvites(token)
                Triple(servers, Pair(cw, recent), invites)
            }.onSuccess { (servers, feeds, invites) ->
                val (cw, recent) = feeds
                val reachableCount = servers.count { it.isReachable }
                allContinueWatching = cw
                allRecentlyAdded = recent
                val preservedServerId = _uiState.value.selectedServerId?.takeIf { sid ->
                    servers.any { it.clientIdentifier == sid && it.isReachable }
                }
                val filteredCw = if (preservedServerId != null) cw.filter { it.server.clientIdentifier == preservedServerId } else cw
                val filteredRecent = if (preservedServerId != null) recent.filter { it.server.clientIdentifier == preservedServerId } else recent
                _uiState.update {
                    it.copy(
                        route = TvRoute.HOME,
                        isLoading = false,
                        servers = servers,
                        selectedServerId = preservedServerId,
                        continueWatching = filteredCw,
                        recentlyAdded = filteredRecent,
                        pendingInvites = invites
                    )
                }
                if (invites.isNotEmpty()) {
                    announce(
                        "Connected to $reachableCount servers. ${invites.size} pending server invite waiting.",
                        EarconCue.SKIP_MARKER_AVAILABLE
                    )
                } else {
                    announce("Connected to $reachableCount of ${servers.size} Plex servers.", EarconCue.CONNECTED)
                }
                if (_uiState.value.settings.announceAdWhileBrowsing) {
                    probeShowAdBadgesInBackground(cw + recent)
                }
            }.onFailure { ex ->
                _uiState.update { it.copy(isLoading = false) }
                announce("Error connecting to Plex: ${SecureStore.redactSensitiveText(ex.message)}", EarconCue.ERROR)
            }
        }
    }

    private fun probeShowAdBadgesInBackground(items: List<PlexMediaItem>) {
        val shows = items.filter { it.type == "show" && it.hasAudioDescriptionOverride == null }.take(12)
        if (shows.isEmpty()) return
        viewModelScope.launch {
            var changed = false
            shows.forEach { show ->
                val hasAd = runCatching {
                    libraryService.checkShowHasAudioDescription(show.server, show.ratingKey)
                }.getOrDefault(false)
                show.hasAudioDescriptionOverride = hasAd
                if (hasAd) changed = true
            }
            if (changed) {
                _uiState.update { it.copy(continueWatching = it.continueWatching.toList(), recentlyAdded = it.recentlyAdded.toList()) }
            }
        }
    }

    private fun applyServerFilter(serverId: String?) {
        val filteredCw = if (serverId != null) {
            allContinueWatching.filter { it.server.clientIdentifier == serverId }
        } else {
            allContinueWatching
        }
        val filteredRecent = if (serverId != null) {
            allRecentlyAdded.filter { it.server.clientIdentifier == serverId }
        } else {
            allRecentlyAdded
        }
        _uiState.update {
            it.copy(
                selectedServerId = serverId,
                continueWatching = filteredCw,
                recentlyAdded = filteredRecent
            )
        }
    }

    fun openServers() {
        earconManager.play(EarconCue.NAVIGATE_OPEN)
        val servers = _uiState.value.servers
        val reachable = servers.count { it.isReachable }
        val activeName = servers.firstOrNull { it.clientIdentifier == _uiState.value.selectedServerId && it.isReachable }?.name ?: "All Servers"
        _uiState.update { it.copy(route = TvRoute.SERVERS) }
        announce("Servers. $reachable of ${servers.size} online. Currently viewing $activeName.")
    }

    fun selectServer(server: PlexServer?) {
        if (server == null) {
            applyServerFilter(null)
            announce("Showing all servers.", EarconCue.OPTION_CHANGED)
            return
        }
        if (!server.isReachable) {
            announce("${server.name} is currently ${server.statusDescription}. Press Refresh Servers to retry.", EarconCue.ERROR)
            return
        }
        applyServerFilter(server.clientIdentifier)
        if (server.libraries.isEmpty()) {
            viewModelScope.launch {
                val libs = runCatching { libraryService.getSections(server) }.getOrDefault(emptyList())
                _uiState.update { st -> st.copy(servers = st.servers.toList()) }
                announce("Selected ${server.name}. ${libs.size} libraries available.", EarconCue.OPTION_CHANGED)
            }
        } else {
            announce("Selected ${server.name}. ${server.libraries.size} libraries available.", EarconCue.OPTION_CHANGED)
        }
    }

    fun openServerHome(server: PlexServer) {
        applyServerFilter(server.clientIdentifier)
        earconManager.play(EarconCue.NAVIGATE_OPEN)
        _uiState.update { it.copy(route = TvRoute.HOME, browseHeading = "Home — ${server.name}") }
        announce("Home for ${server.name}")
    }

    fun openHome() {
        earconManager.play(EarconCue.NAVIGATE_OPEN)
        val activeName = _uiState.value.servers.firstOrNull { it.clientIdentifier == _uiState.value.selectedServerId && it.isReachable }?.name
        _uiState.update { it.copy(route = TvRoute.HOME, browseHeading = if (activeName != null) "Home — $activeName" else "Home") }
    }

    fun openSearch() {
        earconManager.play(EarconCue.NAVIGATE_OPEN)
        val activeName = _uiState.value.servers.firstOrNull { it.clientIdentifier == _uiState.value.selectedServerId && it.isReachable }?.name
        _uiState.update {
            it.copy(
                route = TvRoute.SEARCH,
                browseHeading = if (activeName != null) "Search $activeName" else "Search All Servers"
            )
        }
    }

    fun updateSearchQuery(query: String) {
        _uiState.update { it.copy(searchQuery = query) }
    }

    fun executeSearch() {
        val q = _uiState.value.searchQuery.trim()
        if (q.isBlank()) return
        val selectedServer = _uiState.value.servers.firstOrNull {
            it.clientIdentifier == _uiState.value.selectedServerId && it.isReachable
        }
        val targets = if (selectedServer != null) listOf(selectedServer) else _uiState.value.servers
        viewModelScope.launch {
            val scopeLabel = selectedServer?.name ?: "all servers"
            _uiState.update { it.copy(isLoading = true, statusMessage = "Searching $scopeLabel for $q...") }
            val results = libraryService.searchAllServers(targets, q)
            val heading = if (selectedServer != null) "Results for \"$q\" on ${selectedServer.name}" else "Results for \"$q\""
            _uiState.update {
                it.copy(isLoading = false, browseItems = results, browseHeading = heading)
            }
            announce("Found ${results.size} results for $q", EarconCue.SEARCH_COMPLETE)
        }
    }

    fun openLibrary(section: PlexLibrarySection) {
        earconManager.play(EarconCue.NAVIGATE_OPEN)
        viewModelScope.launch {
            _uiState.update {
                it.copy(
                    route = TvRoute.LIBRARY,
                    selectedLibrary = section,
                    browseHeading = "${section.title} (${section.server.name})",
                    isLoading = true
                )
            }
            val items = libraryService.getSectionItems(section.server, section.key)
            _uiState.update { it.copy(isLoading = false, browseItems = items) }
            announce("${section.title}: ${items.size} items loaded")
        }
    }

    fun openDetail(item: PlexMediaItem, siblings: List<PlexMediaItem> = emptyList()) {
        earconManager.play(EarconCue.NAVIGATE_OPEN)
        val prev = _uiState.value.route
        val currentItem = _uiState.value.detailItem
        if (prev == TvRoute.DETAIL && currentItem != null && currentItem.ratingKey != item.ratingKey) {
            detailBackStack.addLast(Triple(currentItem, _uiState.value.detailChildren, currentDetailSiblings))
        } else if (prev != TvRoute.DETAIL && prev != TvRoute.PLAYER) {
            previousRouteBeforeDetail = prev
            detailBackStack.clear()
        }
        currentDetailSiblings = siblings

        _uiState.update {
            it.copy(
                route = TvRoute.DETAIL,
                isLoading = true,
                detailItem = item,
                detailChildren = emptyList(),
                detailSelectedAudio = null,
                detailSelectedSub = null
            )
        }

        viewModelScope.launch {
            val full = libraryService.getFullMetadata(item.server, item.ratingKey) ?: item
            val children = if (full.isContainer) libraryService.getChildren(full.server, full.ratingKey) else emptyList()
            val ver = full.bestVersion
            val audioTracks = ver?.audioStreams.orEmpty()
            val preferAd = _uiState.value.settings.preferAudioDescriptionByDefault
            val pickedAudio = if (preferAd) {
                audioTracks.firstOrNull { it.isAudioDescription }
                    ?: audioTracks.firstOrNull { it.selected }
                    ?: audioTracks.firstOrNull()
            } else {
                audioTracks.firstOrNull { it.isTrueHd && it.isDolbyAtmos }
                    ?: audioTracks.firstOrNull { it.isDolbyAtmos }
                    ?: audioTracks.firstOrNull { it.selected }
                    ?: audioTracks.firstOrNull()
            }
            val pickedSub = ver?.subtitleStreams?.firstOrNull { it.selected } ?: PlexStream.OffSubtitle

            _uiState.update {
                it.copy(
                    route = TvRoute.DETAIL,
                    isLoading = false,
                    detailItem = full,
                    detailChildren = children,
                    detailSelectedAudio = pickedAudio,
                    detailSelectedSub = pickedSub
                )
            }
            announce(full.accessibleSummary(_uiState.value.settings.announceAdWhileBrowsing))
        }
    }

    fun cycleDetailAudioTrack() {
        val tracks = _uiState.value.detailItem?.bestVersion?.audioStreams.orEmpty()
        if (tracks.isEmpty()) return
        val curId = _uiState.value.detailSelectedAudio?.id
        val curIdx = tracks.indexOfFirst { it.id == curId }.coerceAtLeast(0)
        val next = tracks[(curIdx + 1) % tracks.size]
        _uiState.update { it.copy(detailSelectedAudio = next) }
        announce("Audio track set to ${next.friendlyLabel}", EarconCue.OPTION_CHANGED)
    }

    fun cycleDetailSubtitleTrack() {
        val subs = listOf(PlexStream.OffSubtitle) + _uiState.value.detailItem?.bestVersion?.subtitleStreams.orEmpty()
        val curId = _uiState.value.detailSelectedSub?.id ?: -1
        val curIdx = subs.indexOfFirst { it.id == curId }.coerceAtLeast(0)
        val next = subs[(curIdx + 1) % subs.size]
        _uiState.update { it.copy(detailSelectedSub = next) }
        announce("Subtitles set to ${next.friendlyLabel}", EarconCue.OPTION_CHANGED)
    }

    fun onPlaybackPauseToggled(paused: Boolean, positionMs: Long) {
        if (paused) {
            announce(
                "Paused at ${PlexMediaItem.formatTime(positionMs)}. Focus is on Resume playback.",
                EarconCue.PLAYBACK_PAUSE
            )
        } else {
            announce("Playing", EarconCue.PLAYBACK_START)
        }
    }

    fun playItem(item: PlexMediaItem, resume: Boolean = true, siblings: List<PlexMediaItem> = emptyList()) {
        viewModelScope.launch {
            val full = if (item.versions.isEmpty()) {
                libraryService.getFullMetadata(item.server, item.ratingKey) ?: item
            } else {
                item
            }
            val part = full.bestVersion?.parts?.firstOrNull()
            if (part == null) {
                if (full.isContainer) {
                    val children = libraryService.getChildren(full.server, full.ratingKey)
                    children.firstOrNull()?.let { playItem(it, resume = true, siblings = children) }
                } else {
                    announce("No playable stream found.", EarconCue.ERROR)
                }
                return@launch
            }
            val effectiveSiblings = when {
                siblings.isNotEmpty() -> siblings
                currentDetailSiblings.isNotEmpty() && currentDetailSiblings.any { it.ratingKey == full.ratingKey } -> currentDetailSiblings
                else -> emptyList()
            }
            if (effectiveSiblings.isNotEmpty()) {
                playQueue = effectiveSiblings
                playQueueIndex = effectiveSiblings.indexOfFirst { it.ratingKey == full.ratingKey }
            }
            val offset = if (resume) full.viewOffsetMs else 0L
            val isActiveDetail = full.ratingKey == _uiState.value.detailItem?.ratingKey
            earconManager.play(EarconCue.PLAYBACK_START)
            _uiState.update { it.copy(route = TvRoute.PLAYER, detailItem = full) }
            playerEngine.startPlayback(
                server = full.server,
                item = full,
                part = part,
                settings = _uiState.value.settings,
                startOffsetMs = offset,
                preferredAudio = if (isActiveDetail) _uiState.value.detailSelectedAudio else null,
                preferredSubtitle = if (isActiveDetail) _uiState.value.detailSelectedSub else null
            )
            if (_uiState.value.settings.enableContinuousAiAd && !full.hasAudioDescription) {
                adEngine.toggleContinuousAd()
            }
            announce("Playing ${full.displayTitle}")
        }
    }

    fun toggleWatched(item: PlexMediaItem) {
        viewModelScope.launch {
            val target = !item.isWatched
            val ok = libraryService.setWatchedState(item.server, item.ratingKey, target)
            if (ok) {
                val updated = item.copy(viewCount = if (target) 1 else 0, viewOffsetMs = 0L)
                _uiState.update { st ->
                    st.copy(detailItem = if (st.detailItem?.ratingKey == item.ratingKey) updated else st.detailItem)
                }
                announce(
                    if (target) "Marked ${item.displayTitle} watched" else "Marked ${item.displayTitle} unwatched",
                    if (target) EarconCue.TOGGLE_ON else EarconCue.TOGGLE_OFF
                )
            }
        }
    }

    fun stopPlayback() {
        adEngine.stopContinuous()
        playerEngine.stop()
        earconManager.play(EarconCue.PLAYBACK_STOP)
    }

    private fun handlePlaybackEnded(endedItem: PlexMediaItem?, reachedEof: Boolean) {
        adEngine.stopContinuous()
        if (reachedEof && _uiState.value.settings.autoPlayNextEpisode &&
            playQueueIndex >= 0 && playQueueIndex + 1 < playQueue.size
        ) {
            playQueueIndex++
            playItem(playQueue[playQueueIndex], resume = false, siblings = playQueue)
            return
        }
        _uiState.update {
            it.copy(route = if (it.detailItem != null) TvRoute.DETAIL else TvRoute.HOME)
        }
    }

    fun openInvites() {
        earconManager.play(EarconCue.NAVIGATE_OPEN)
        _uiState.update { it.copy(route = TvRoute.INVITES) }
        refreshInvites()
    }

    fun refreshInvites() {
        val token = secureStore.authToken
        if (token.isBlank()) return
        viewModelScope.launch {
            val pending = inviteService.getReceivedPendingInvites(token)
            val shares = inviteService.getAcceptedShares(token)
            _uiState.update { it.copy(pendingInvites = pending, acceptedShares = shares) }
        }
    }

    fun acceptInvite(invite: PendingServerInvite) {
        val token = secureStore.authToken
        viewModelScope.launch {
            val ok = inviteService.acceptInvite(token, invite.id)
            if (ok) {
                announce("Accepted invite to ${invite.serverName}. Refreshing servers.", EarconCue.SIGNED_IN)
                refreshServersAndHome()
            } else {
                announce("Could not accept invite to ${invite.serverName}.", EarconCue.ERROR)
            }
        }
    }

    fun declineInvite(invite: PendingServerInvite) {
        val token = secureStore.authToken
        viewModelScope.launch {
            val ok = inviteService.declineInvite(token, invite.id)
            if (ok) {
                announce("Declined invite to ${invite.serverName}.", EarconCue.TOGGLE_OFF)
                refreshInvites()
            }
        }
    }

    fun openSettings() {
        earconManager.play(EarconCue.NAVIGATE_OPEN)
        if (_uiState.value.route != TvRoute.SETTINGS) previousRouteBeforeSettings = _uiState.value.route
        val caps = AudioCapabilityInspector.inspect(getApplication())
        _uiState.update { it.copy(route = TvRoute.SETTINGS, passthroughStatus = caps) }
    }

    fun navigateBack() {
        earconManager.play(EarconCue.NAVIGATE_BACK)
        when (_uiState.value.route) {
            TvRoute.PLAYER -> stopPlayback()
            TvRoute.DETAIL -> {
                if (detailBackStack.isNotEmpty()) {
                    val (prevItem, prevChildren, prevSiblings) = detailBackStack.removeLast()
                    currentDetailSiblings = prevSiblings
                    val ver = prevItem.bestVersion
                    val audioTracks = ver?.audioStreams.orEmpty()
                    val pickedAudio = audioTracks.firstOrNull { it.isTrueHd && it.isDolbyAtmos }
                        ?: audioTracks.firstOrNull { it.isDolbyAtmos }
                        ?: audioTracks.firstOrNull { it.selected }
                        ?: audioTracks.firstOrNull()
                    val pickedSub = ver?.subtitleStreams?.firstOrNull { it.selected } ?: PlexStream.OffSubtitle
                    _uiState.update {
                        it.copy(
                            route = TvRoute.DETAIL,
                            detailItem = prevItem,
                            detailChildren = prevChildren,
                            detailSelectedAudio = pickedAudio,
                            detailSelectedSub = pickedSub
                        )
                    }
                } else {
                    _uiState.update { it.copy(route = previousRouteBeforeDetail) }
                }
            }
            TvRoute.SETTINGS -> _uiState.update { it.copy(route = previousRouteBeforeSettings) }
            else -> _uiState.update { it.copy(route = TvRoute.HOME) }
        }
    }

    fun updateSettings(transform: (TvAppSettings) -> TvAppSettings, announcement: String? = null) {
        val updated = transform(_uiState.value.settings)
        secureStore.saveSettings(updated)
        earconManager.enabled = updated.enableEarcons
        earconManager.volume = updated.earconVolume
        _uiState.update { it.copy(settings = updated) }
        if (announcement != null) announce(announcement, EarconCue.OPTION_CHANGED)
    }

    fun saveApiKey(provider: AiProvider, key: String) {
        if (key.isBlank()) return
        when (provider) {
            AiProvider.GOOGLE_GEMINI -> secureStore.geminiApiKey = key
            AiProvider.ANTHROPIC_CLAUDE -> secureStore.claudeApiKey = key
            AiProvider.OPENAI_GPT -> secureStore.openAiApiKey = key
            AiProvider.WINDOWS_PC_COMPANION -> return
        }
        _uiState.update {
            it.copy(
                geminiKeySet = secureStore.geminiApiKey.isNotBlank(),
                claudeKeySet = secureStore.claudeApiKey.isNotBlank(),
                openAiKeySet = secureStore.openAiApiKey.isNotBlank()
            )
        }
        announce("Saved encrypted ${provider.label} key", EarconCue.TOGGLE_ON)
    }

    fun clearApiKeys() {
        secureStore.clearAiKeys()
        _uiState.update { it.copy(geminiKeySet = false, claudeKeySet = false, openAiKeySet = false) }
        announce("Cleared saved AI API keys", EarconCue.TOGGLE_OFF)
    }

    fun testEarconAndVoice() {
        earconManager.play(EarconCue.SIGNED_IN, forcePlay = true)
        viewModelScope.launch {
            val engine = runCatching { AdVoiceEngine.valueOf(_uiState.value.settings.voiceEngine) }
                .getOrDefault(AdVoiceEngine.PIPER_NEURAL)
            ttsManager.speak(
                "Accessible Plex TV earcons and Audio Description voice are ready.",
                preferPiper = engine == AdVoiceEngine.PIPER_NEURAL
            )
        }
    }

    fun checkForUpdates(silentIfCurrent: Boolean = false) {
        val repo = _uiState.value.settings.updateRepository
        viewModelScope.launch {
            if (!silentIfCurrent) _uiState.update { it.copy(updateStatusText = "Checking GitHub Releases...") }
            val info = runCatching { updateService.checkForUpdate(repo) }.getOrNull()
            if (info == null) {
                if (!silentIfCurrent) {
                    _uiState.update { it.copy(updateStatusText = "You're up to date (v${BuildConfig.VERSION_NAME}).") }
                    announce("You're up to date", EarconCue.CONNECTED)
                }
            } else {
                if (silentIfCurrent) {
                    val remaining = 3000L - (System.currentTimeMillis() - startedAtMs)
                    if (remaining > 0) delay(remaining)
                }
                _uiState.update {
                    it.copy(
                        availableUpdate = info,
                        showUpdateDialog = true,
                        updateStatusText = "Update available: v${info.version}"
                    )
                }
                announce(
                    "Update version ${info.version} is available. Focus is on Install Update. Press Select to install, or Right for Later.",
                    EarconCue.UPDATE_AVAILABLE
                )
            }
        }
    }

    fun installAvailableUpdate() {
        val update = _uiState.value.availableUpdate ?: return
        viewModelScope.launch {
            _uiState.update { it.copy(updateProgress = 0, updateStatusText = "Downloading & verifying SHA-256...") }
            announce("Downloading update version ${update.version}...", EarconCue.OPTION_CHANGED)
            runCatching {
                updateService.downloadVerifyAndPromptInstall(update) { pct ->
                    _uiState.update { it.copy(updateProgress = pct, updateStatusText = "Downloading: $pct%") }
                }
            }.onSuccess { started ->
                val msg = if (started) {
                    "SHA-256 verified! Follow the Android prompt to update."
                } else {
                    "Enable 'Install unknown apps' for Accessible Plex TV, then press Install again."
                }
                _uiState.update { it.copy(updateProgress = -1, updateStatusText = msg) }
                announce(msg, EarconCue.SIGNED_IN)
            }.onFailure { ex ->
                val msg = "Update failed: ${SecureStore.redactSensitiveText(ex.message)}"
                _uiState.update { it.copy(updateProgress = -1, updateStatusText = msg) }
                announce(msg, EarconCue.ERROR)
            }
        }
    }

    fun dismissUpdate() {
        _uiState.update { it.copy(showUpdateDialog = false, updateProgress = -1) }
        announce("Update dismissed. You can install it anytime from Settings.", EarconCue.NAVIGATE_BACK)
    }

    fun signOut() {
        pinPollJob?.cancel()
        secureStore.clearCredentials()
        _uiState.update {
            it.copy(
                route = TvRoute.LOGIN,
                username = "",
                servers = emptyList(),
                continueWatching = emptyList(),
                recentlyAdded = emptyList()
            )
        }
        announce("Signed out of Plex", EarconCue.TOGGLE_OFF)
        startPlexPinLogin()
    }

    override fun onCleared() {
        super.onCleared()
        pinPollJob?.cancel()
        adEngine.stopContinuous()
        playerEngine.releasePlayer()
        ttsManager.release()
        earconManager.release()
    }
}
