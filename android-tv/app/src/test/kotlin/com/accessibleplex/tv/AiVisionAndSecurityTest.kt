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
}
