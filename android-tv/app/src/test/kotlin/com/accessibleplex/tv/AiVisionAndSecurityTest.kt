package com.accessibleplex.tv

import com.accessibleplex.tv.ai.AiVisionClient
import com.accessibleplex.tv.security.SecureStore
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class AiVisionAndSecurityTest {

    @Test
    fun aiVisionClient_parsesOpenAiGeminiAndClaudeResponses() {
        val client = AiVisionClient()
        val openAi = """{"choices":[{"message":{"content":"A knight walks into a sunlit courtyard."}}]}"""
        val gemini = """{"candidates":[{"content":{"parts":[{"text":"She opens the heavy wooden door slowly."}]}}]}"""
        val claude = """{"content":[{"text":"Rain pours down on the empty street."}]}"""

        assertEquals("A knight walks into a sunlit courtyard.", client.parseOpenAiResponse(openAi))
        assertEquals("She opens the heavy wooden door slowly.", client.parseGeminiResponse(gemini))
        assertEquals("Rain pours down on the empty street.", client.parseClaudeResponse(claude))
    }

    @Test
    fun computeByteDifference_distinguishesStaticAndChangedFrames() {
        val a = ByteArray(512) { 40 }
        val same = ByteArray(512) { 40 }
        val changed = ByteArray(512) { 190.toByte() }
        assertEquals(0.0, AiVisionClient.computeByteDifference(a, same), 0.0001)
        assertTrue(AiVisionClient.computeByteDifference(a, changed) > 0.5)
    }

    @Test
    fun redactSensitiveText_stripsTokensAndKeys() {
        val input = "Error X-Plex-Token=abc123def key=AIzaSyDummyKey1234567890"
        val redacted = SecureStore.redactSensitiveText(input)
        assertFalse(redacted.contains("abc123def"))
        assertFalse(redacted.contains("DummyKey1234567890"))
    }

    @Test
    fun bundledPiperOnnx_containsSherpaOnnxMetadata_whenPresent() {
        val model = java.io.File("src/main/assets/piper/en_US-lessac-medium.onnx")
        if (!model.exists()) return
        val len = model.length()
        val tailSize = minOf(len, 65_536L).toInt()
        val tail = ByteArray(tailSize)
        java.io.RandomAccessFile(model, "r").use { raf ->
            raf.seek(len - tailSize)
            raf.readFully(tail)
        }
        val text = String(tail, Charsets.ISO_8859_1)
        assertTrue("Piper ONNX must include sample_rate metadata for sherpa-onnx", text.contains("sample_rate"))
        assertTrue("Piper ONNX must include has_espeak metadata for sherpa-onnx", text.contains("has_espeak"))
        assertTrue("Piper ONNX must include model_type metadata for sherpa-onnx", text.contains("model_type"))
        assertTrue("Piper ONNX must include n_speakers metadata for sherpa-onnx", text.contains("n_speakers"))
    }

    @Test
    fun navigationDrawerIcons_areHiddenFromTalkBack() {
        val scaffold = java.io.File("src/main/kotlin/com/accessibleplex/tv/ui/TvMainScaffold.kt")
        assertTrue("TvMainScaffold.kt must exist", scaffold.exists())
        val content = scaffold.readText()
        assertTrue("TvMainScaffold.kt must define/use AccessibleDrawerItem", content.contains("AccessibleDrawerItem"))
        assertTrue("NavigationDrawerItem must set contentDescription = label", content.contains("contentDescription = label"))
        assertTrue("TvMainScaffold.kt must hide glyph and visual text with clearAndSetSemantics {}", content.contains("clearAndSetSemantics {}"))
        assertFalse(
            "Navigation drawer icons must not use bare leadingContent = { Text(...) }",
            content.contains("leadingContent = { Text(")
        )
        assertTrue(
            "TvMainScaffold.kt must show UpdateAvailableDialog",
            content.contains("UpdateAvailableDialog(")
        )
        val dialogFile = java.io.File("src/main/kotlin/com/accessibleplex/tv/ui/screens/UpdateAvailableDialog.kt")
        assertTrue("UpdateAvailableDialog.kt must exist", dialogFile.exists())
        val dialogContent = dialogFile.readText()
        assertTrue("UpdateAvailableDialog must use Compose Dialog(", dialogContent.contains("Dialog("))
        assertTrue("UpdateAvailableDialog must set paneTitle", dialogContent.contains("paneTitle = \"Update Available\""))
        assertTrue("UpdateAvailableDialog must auto-focus Install Update button", dialogContent.contains("installFocus.requestFocus()"))
    }

    @Test
    fun updateAvailableEarcon_existsAndIsWiredToUpdateCheck() {
        val wav = java.io.File("src/main/res/raw/earcon_update_available.wav")
        assertTrue("earcon_update_available.wav must exist", wav.exists())
        val bytes = wav.readBytes()
        assertTrue("earcon_update_available.wav must be > 40,000 bytes", bytes.size > 40_000)

        val riff = String(bytes, 0, 4, Charsets.US_ASCII)
        val wave = String(bytes, 8, 4, Charsets.US_ASCII)
        val bb = java.nio.ByteBuffer.wrap(bytes).order(java.nio.ByteOrder.LITTLE_ENDIAN)
        val channels = bb.getShort(22).toInt()
        val sampleRate = bb.getInt(24)
        val bitsPerSample = bb.getShort(34).toInt()

        assertEquals("RIFF", riff)
        assertEquals("WAVE", wave)
        assertEquals(2, channels)
        assertEquals(44_100, sampleRate)
        assertEquals(16, bitsPerSample)

        val earconManager = java.io.File("src/main/kotlin/com/accessibleplex/tv/audio/EarconManager.kt").readText()
        assertTrue(
            "EarconManager.kt must define UPDATE_AVAILABLE(R.raw.earcon_update_available)",
            earconManager.contains("UPDATE_AVAILABLE(R.raw.earcon_update_available)")
        )

        val viewModel = java.io.File("src/main/kotlin/com/accessibleplex/tv/ui/TvAppViewModel.kt").readText()
        assertTrue(
            "TvAppViewModel.kt must use EarconCue.UPDATE_AVAILABLE",
            viewModel.contains("EarconCue.UPDATE_AVAILABLE")
        )
    }

    @Test
    fun detailScreenIsFullScreen_andPlayerFocusesPlayPause() {
        val scaffold = java.io.File("src/main/kotlin/com/accessibleplex/tv/ui/TvMainScaffold.kt").readText()
        val detailIdx = scaffold.indexOf("if (state.route == TvRoute.DETAIL)")
        val drawerIdx = scaffold.indexOf("NavigationDrawer(")
        assertTrue("TvMainScaffold.kt must render TvRoute.DETAIL full-screen before NavigationDrawer", detailIdx in 0 until drawerIdx)

        val detail = java.io.File("src/main/kotlin/com/accessibleplex/tv/ui/screens/DetailScreen.kt").readText()
        assertTrue("DetailScreen must set paneTitle", detail.contains("paneTitle"))
        assertTrue("DetailScreen must include Play From Start", detail.contains("Play From Start"))
        assertTrue("DetailScreen must wire onCycleAudio", detail.contains("onCycleAudio"))
        assertTrue("DetailScreen must wire onCycleSubtitle", detail.contains("onCycleSubtitle"))
        assertTrue("DetailScreen must expose fullInformationText", detail.contains("fullInformationText"))

        val player = java.io.File("src/main/kotlin/com/accessibleplex/tv/ui/screens/PlayerScreen.kt").readText()
        assertTrue("PlayerScreen must set paneTitle", player.contains("paneTitle"))
        assertTrue("PlayerScreen must request focus on Play/Pause", player.contains("pauseBtnFocus.requestFocus()"))
        assertTrue("PlayerScreen must label Resume playback", player.contains("Resume playback"))
        assertTrue("PlayerScreen must label Pause playback", player.contains("Pause playback"))
        assertTrue("PlayerScreen controls row must be horizontally scrollable", player.contains("horizontalScroll"))
        assertTrue("PlayerScreen must hide SurfaceView from accessibility", player.contains("IMPORTANT_FOR_ACCESSIBILITY_NO"))
        assertTrue("PlayerScreen root Box must be a traversal group", player.contains("isTraversalGroup = true"))
        assertTrue("PlayerScreen Play/Pause button must sort first in traversal", player.contains("traversalIndex = -10f"))
        assertFalse("PlayerScreen root Box must not call .focusable()", player.contains(".focusable()"))

        val engine = java.io.File("src/main/kotlin/com/accessibleplex/tv/playback/AccessiblePlayerEngine.kt").readText()
        assertTrue("AccessiblePlayerEngine.togglePause must check exo.playWhenReady", engine.contains("if (exo.playWhenReady)"))
        assertTrue("AccessiblePlayerEngine.onIsPlayingChanged must derive paused from !exo.playWhenReady", engine.contains("val paused = !exo.playWhenReady"))
        assertTrue("PlayerScreen must use AspectRatioFrameLayout", player.contains("AspectRatioFrameLayout"))
        assertTrue("PlayerScreen must use RESIZE_MODE_FIT", player.contains("RESIZE_MODE_FIT"))
        assertTrue("PlayerScreen must auto-hide controls after 5s while playing", player.contains("delay(5000L)"))
        assertTrue("AccessiblePlayerEngine must handle onVideoSizeChanged", engine.contains("onVideoSizeChanged"))
        assertTrue("AccessiblePlayerEngine must expose videoAspectRatio", engine.contains("videoAspectRatio"))
    }

    @Test
    fun serversTab_existsInDrawerAndHasAccessibleServersScreen() {
        val vm = java.io.File("src/main/kotlin/com/accessibleplex/tv/ui/TvAppViewModel.kt").readText()
        assertTrue("TvRoute must define SERVERS", vm.contains("SERVERS"))
        assertTrue("TvUiState must define selectedServerId", vm.contains("selectedServerId"))

        val scaffold = java.io.File("src/main/kotlin/com/accessibleplex/tv/ui/TvMainScaffold.kt").readText()
        assertTrue("TvMainScaffold must render ServersScreen", scaffold.contains("ServersScreen("))
        assertTrue("TvMainScaffold must include Servers drawer item", scaffold.contains("serversLabel") && scaffold.contains("TvRoute.SERVERS"))

        val serversScreen = java.io.File("src/main/kotlin/com/accessibleplex/tv/ui/screens/ServersScreen.kt")
        assertTrue("ServersScreen.kt must exist", serversScreen.exists())
        val content = serversScreen.readText()
        assertTrue("ServersScreen must set paneTitle = \"Plex Servers\"", content.contains("paneTitle = \"Plex Servers\""))
        assertTrue("ServersScreen must include All Servers action", content.contains("All Servers"))
        assertTrue("ServersScreen must include Refresh Servers action", content.contains("Refresh Servers"))
    }
}
