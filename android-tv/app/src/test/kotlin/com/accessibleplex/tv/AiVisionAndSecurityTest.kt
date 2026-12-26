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
}
