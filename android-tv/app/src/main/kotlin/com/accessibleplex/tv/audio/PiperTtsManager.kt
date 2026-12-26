package com.accessibleplex.tv.audio

import android.content.Context
import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioTrack
import android.speech.tts.TextToSpeech
import android.speech.tts.UtteranceProgressListener
import com.k2fsa.sherpa.onnx.OfflineTts
import com.k2fsa.sherpa.onnx.OfflineTtsConfig
import com.k2fsa.sherpa.onnx.OfflineTtsModelConfig
import com.k2fsa.sherpa.onnx.OfflineTtsVitsModelConfig
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull
import java.io.File
import java.util.Locale
import java.util.UUID
import kotlin.coroutines.resume

class PiperTtsManager(private val context: Context) {
    private val initMutex = Mutex()
    private val androidTtsMutex = Mutex()
    private var offlineTts: OfflineTts? = null
    private var androidTts: TextToSpeech? = null
    private var androidTtsReady: Boolean = false
    private var activeTrack: AudioTrack? = null

    val isPiperLoaded: Boolean get() = offlineTts != null

    suspend fun ensureInitialized(): Boolean = initMutex.withLock {
        if (offlineTts != null) return@withLock true
        withContext(Dispatchers.IO) {
            try {
                // Remove legacy unpatched v1.0.2/v1.0.3 model directory if present
                val legacyDir = File(context.filesDir, "piper")
                if (legacyDir.exists()) {
                    runCatching { legacyDir.deleteRecursively() }
                }

                val baseDir = File(context.filesDir, "piper_v2")
                val marker = File(baseDir, ".ready_v2")
                val modelFile = File(baseDir, "en_US-lessac-medium.onnx")
                val tokensFile = File(baseDir, "tokens.txt")
                val espeakDir = File(baseDir, "espeak-ng-data")

                if (!marker.exists() || !modelFile.exists() || !tokensFile.exists() || !espeakDir.exists()) {
                    if (baseDir.exists()) baseDir.deleteRecursively()
                    copyAssetTree("piper", baseDir)
                    marker.writeText("ok")
                }

                val vits = OfflineTtsVitsModelConfig().apply {
                    model = modelFile.absolutePath
                    tokens = tokensFile.absolutePath
                    lexicon = ""
                    dataDir = espeakDir.absolutePath
                    noiseScale = 0.667f
                    noiseScaleW = 0.8f
                    lengthScale = 1.0f
                }
                val modelCfg = OfflineTtsModelConfig().apply {
                    this.vits = vits
                    numThreads = 2
                    debug = false
                    provider = "cpu"
                }
                val ttsCfg = OfflineTtsConfig().apply {
                    model = modelCfg
                    maxNumSentences = 1
                }
                offlineTts = OfflineTts(assetManager = null, config = ttsCfg)
                true
            } catch (_: Throwable) {
                false
            }
        }
    }

    suspend fun speak(text: String, preferPiper: Boolean = true, speed: Float = 1.0f) {
        if (text.isBlank()) return
        if (preferPiper && ensureInitialized()) {
            val played = withContext(Dispatchers.IO) {
                try {
                    val engine = offlineTts ?: return@withContext false
                    val audio = engine.generate(text = text, sid = 0, speed = speed.coerceIn(0.6f, 1.8f))
                    if (audio.samples.isEmpty()) return@withContext false
                    playFloatPcmBlocking(audio.samples, audio.sampleRate)
                    true
                } catch (_: Throwable) {
                    false
                }
            }
            if (played) return
        }
        speakAndroidFallback(text, speed)
    }

    fun stop() {
        runCatching {
            activeTrack?.stop()
            activeTrack?.release()
            activeTrack = null
        }
        runCatching { androidTts?.stop() }
    }

    fun release() {
        stop()
        runCatching { offlineTts?.release() }
        offlineTts = null
        runCatching { androidTts?.shutdown() }
        androidTts = null
        androidTtsReady = false
    }

    private fun playFloatPcmBlocking(samples: FloatArray, sampleRate: Int) {
        val pcm = ShortArray(samples.size) { i ->
            (samples[i] * 32767f).toInt().coerceIn(-32768, 32767).toShort()
        }
        val minBuf = AudioTrack.getMinBufferSize(
            sampleRate,
            AudioFormat.CHANNEL_OUT_MONO,
            AudioFormat.ENCODING_PCM_16BIT
        )
        val bufferBytes = maxOf(minBuf, pcm.size * 2)
        val track = AudioTrack.Builder()
            .setAudioAttributes(
                AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_ASSISTANCE_ACCESSIBILITY)
                    .setContentType(AudioAttributes.CONTENT_TYPE_SPEECH)
                    .build()
            )
            .setAudioFormat(
                AudioFormat.Builder()
                    .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                    .setSampleRate(sampleRate)
                    .setChannelMask(AudioFormat.CHANNEL_OUT_MONO)
                    .build()
            )
            .setBufferSizeInBytes(bufferBytes)
            .setTransferMode(AudioTrack.MODE_STATIC)
            .build()

        activeTrack = track
        try {
            track.write(pcm, 0, pcm.size)
            track.play()
            val durationMs = ((pcm.size.toDouble() / sampleRate) * 1000.0).toLong() + 120L
            Thread.sleep(durationMs.coerceAtLeast(150L))
        } finally {
            runCatching {
                track.stop()
                track.release()
            }
            if (activeTrack === track) activeTrack = null
        }
    }

    private suspend fun ensureAndroidTtsReady(): Boolean = androidTtsMutex.withLock {
        if (androidTtsReady && androidTts != null) return@withLock true
        withContext(Dispatchers.Main) {
            val deferred = CompletableDeferred<Boolean>()
            runCatching {
                androidTts?.shutdown()
                androidTts = TextToSpeech(context.applicationContext) { status ->
                    val ok = status == TextToSpeech.SUCCESS
                    androidTtsReady = ok
                    if (ok) {
                        runCatching { androidTts?.language = Locale.US }
                    }
                    if (!deferred.isCompleted) deferred.complete(ok)
                }
            }.onFailure {
                androidTtsReady = false
                if (!deferred.isCompleted) deferred.complete(false)
            }
            withTimeoutOrNull(4_000L) { deferred.await() } ?: false
        }
    }

    private suspend fun speakAndroidFallback(text: String, speed: Float = 1.0f) {
        if (!ensureAndroidTtsReady()) return
        withContext(Dispatchers.Main) {
            suspendCancellableCoroutine { cont ->
                val id = UUID.randomUUID().toString()
                val engine = androidTts ?: run {
                    if (cont.isActive) cont.resume(Unit)
                    return@suspendCancellableCoroutine
                }
                engine.setSpeechRate(speed.coerceIn(0.6f, 1.8f))
                engine.setOnUtteranceProgressListener(object : UtteranceProgressListener() {
                    override fun onStart(utteranceId: String?) {}
                    override fun onDone(utteranceId: String?) {
                        if (utteranceId == id && cont.isActive) cont.resume(Unit)
                    }
                    @Deprecated("Deprecated in Java")
                    override fun onError(utteranceId: String?) {
                        if (utteranceId == id && cont.isActive) cont.resume(Unit)
                    }
                })
                engine.speak(text, TextToSpeech.QUEUE_FLUSH, null, id)
                cont.invokeOnCancellation { runCatching { engine.stop() } }
            }
        }
    }

    private fun copyAssetTree(assetPath: String, targetDir: File) {
        val list = context.assets.list(assetPath).orEmpty()
        if (list.isEmpty()) {
            targetDir.parentFile?.mkdirs()
            context.assets.open(assetPath).use { input ->
                targetDir.outputStream().use { output -> input.copyTo(output) }
            }
        } else {
            targetDir.mkdirs()
            for (child in list) {
                copyAssetTree("$assetPath/$child", File(targetDir, child))
            }
        }
    }
}
