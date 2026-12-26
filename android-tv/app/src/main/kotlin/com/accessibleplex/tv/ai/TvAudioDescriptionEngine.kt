package com.accessibleplex.tv.ai

import com.accessibleplex.tv.audio.PiperTtsManager
import com.accessibleplex.tv.data.AdVoiceEngine
import com.accessibleplex.tv.data.AiProvider
import com.accessibleplex.tv.playback.AccessiblePlayerEngine
import com.accessibleplex.tv.security.SecureStore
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

class TvAudioDescriptionEngine(
    private val playerEngine: AccessiblePlayerEngine,
    private val ttsManager: PiperTtsManager,
    private val visionClient: AiVisionClient,
    private val secureStore: SecureStore,
    private val onAnnounce: (String) -> Unit
) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private var continuousJob: Job? = null
    private var lastFrameBytes: ByteArray? = null

    private val _isContinuousActive = MutableStateFlow(false)
    val isContinuousActive: StateFlow<Boolean> = _isContinuousActive.asStateFlow()

    fun toggleContinuousAd() {
        if (_isContinuousActive.value) {
            stopContinuous()
            onAnnounce("Continuous AI Audio Description turned off")
        } else {
            val settings = secureStore.loadSettings()
            if (settings.enablePassthrough) {
                playerEngine.switchPassthroughModeInPlace(usePassthrough = false)
            }
            _isContinuousActive.value = true
            lastFrameBytes = null
            onAnnounce("Continuous AI Audio Description enabled")
            startContinuousLoop()
        }
    }

    fun stopContinuous() {
        continuousJob?.cancel()
        continuousJob = null
        _isContinuousActive.value = false
        lastFrameBytes = null
    }

    fun describeSceneNow() {
        scope.launch {
            val settings = secureStore.loadSettings()
            val frame = playerEngine.captureFrameJpeg()
            if (frame == null) {
                onAnnounce("Could not capture current video frame.")
                return@launch
            }
            val wasPlaying = !playerEngine.state.value.isPaused
            if (settings.autoPauseOnDescribeScene && wasPlaying) {
                playerEngine.pause()
            }
            val text = requestDescription(frame)
            if (text.isNullOrBlank()) {
                onAnnounce("AI Audio Description unavailable. Check API key or Windows PC Companion URL in Settings.")
            } else {
                speakWithDuck(text)
            }
            if (settings.autoPauseOnDescribeScene && wasPlaying) {
                playerEngine.resume()
            }
        }
    }

    private fun startContinuousLoop() {
        continuousJob?.cancel()
        continuousJob = scope.launch {
            while (isActive && _isContinuousActive.value) {
                val settings = secureStore.loadSettings()
                val st = playerEngine.state.value
                if (st.isPlaying && !st.isPaused) {
                    val frame = playerEngine.captureFrameJpeg()
                    if (frame != null) {
                        val prev = lastFrameBytes
                        val changed = prev == null || AiVisionClient.computeByteDifference(prev, frame) > 0.08
                        if (changed) {
                            lastFrameBytes = frame
                            val description = requestDescription(frame)
                            if (!description.isNullOrBlank()) {
                                speakWithDuck(description)
                            }
                        }
                    }
                }
                delay((settings.aiAdIntervalSeconds.coerceIn(4, 25)) * 1000L)
            }
        }
    }

    private suspend fun requestDescription(frame: ByteArray): String? {
        val settings = secureStore.loadSettings()
        val provider = runCatching { AiProvider.valueOf(settings.aiProvider) }.getOrDefault(AiProvider.GOOGLE_GEMINI)
        val key = when (provider) {
            AiProvider.GOOGLE_GEMINI -> secureStore.geminiApiKey
            AiProvider.ANTHROPIC_CLAUDE -> secureStore.claudeApiKey
            AiProvider.OPENAI_GPT -> secureStore.openAiApiKey
            AiProvider.WINDOWS_PC_COMPANION -> ""
        }
        return runCatching {
            visionClient.describeFrame(provider, frame, key, settings.companionEndpointUrl)
        }.getOrNull()
    }

    private suspend fun speakWithDuck(text: String) {
        val settings = secureStore.loadSettings()
        val engine = runCatching { AdVoiceEngine.valueOf(settings.voiceEngine) }.getOrDefault(AdVoiceEngine.PIPER_NEURAL)
        onAnnounce(text)
        playerEngine.setDuckVolume(true)
        try {
            ttsManager.speak(text, preferPiper = engine == AdVoiceEngine.PIPER_NEURAL)
        } finally {
            playerEngine.setDuckVolume(false)
        }
    }
}
