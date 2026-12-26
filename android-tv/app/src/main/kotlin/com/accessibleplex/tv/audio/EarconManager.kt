package com.accessibleplex.tv.audio

import android.content.Context
import android.media.AudioAttributes
import android.media.MediaPlayer
import android.media.SoundPool
import com.accessibleplex.tv.R
import java.util.Collections

enum class EarconCue(val resId: Int) {
    APP_STARTUP(R.raw.earcon_app_startup),
    SIGNED_IN(R.raw.earcon_signed_in),
    CONNECTED(R.raw.earcon_connected),
    TOGGLE_ON(R.raw.earcon_toggle_on),
    TOGGLE_OFF(R.raw.earcon_toggle_off),
    OPTION_CHANGED(R.raw.earcon_option_changed),
    PANE_SWITCH(R.raw.earcon_pane_switch),
    NAVIGATE_OPEN(R.raw.earcon_navigate_open),
    NAVIGATE_BACK(R.raw.earcon_navigate_back),
    PLAYBACK_START(R.raw.earcon_playback_start),
    PLAYBACK_PAUSE(R.raw.earcon_playback_pause),
    PLAYBACK_STOP(R.raw.earcon_playback_stop),
    SKIP_MARKER_AVAILABLE(R.raw.earcon_skip_marker_available),
    UPDATE_AVAILABLE(R.raw.earcon_update_available),
    SEARCH_COMPLETE(R.raw.earcon_search_complete),
    ERROR(R.raw.earcon_error)
}

class EarconManager(private val context: Context) {
    private val soundPool: SoundPool
    private val loadedIds = mutableMapOf<EarconCue, Int>()
    private val loadedSampleIds = Collections.synchronizedSet(mutableSetOf<Int>())
    private val pendingPlays = Collections.synchronizedMap(mutableMapOf<Int, Float>())
    private var startupPlayer: MediaPlayer? = null

    @Volatile var enabled: Boolean = true
    @Volatile var volume: Float = 0.8f

    init {
        val attrs = AudioAttributes.Builder()
            .setUsage(AudioAttributes.USAGE_ASSISTANCE_SONIFICATION)
            .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION)
            .build()
        soundPool = SoundPool.Builder()
            .setMaxStreams(4)
            .setAudioAttributes(attrs)
            .build()

        soundPool.setOnLoadCompleteListener { pool, sampleId, status ->
            if (status == 0) {
                loadedSampleIds.add(sampleId)
                pendingPlays.remove(sampleId)?.let { v ->
                    runCatching { pool.play(sampleId, v, v, 1, 0, 1.0f) }
                }
            }
        }

        EarconCue.entries.forEach { cue ->
            if (cue != EarconCue.APP_STARTUP) {
                loadedIds[cue] = soundPool.load(context, cue.resId, 1)
            }
        }
    }

    fun play(cue: EarconCue, forcePlay: Boolean = false) {
        if (!forcePlay && !enabled) return
        val vol = volume.coerceIn(0f, 1f)
        if (vol <= 0.001f) return

        if (cue == EarconCue.APP_STARTUP) {
            runCatching {
                startupPlayer?.release()
                val mp = MediaPlayer.create(context, cue.resId) ?: return
                mp.setVolume(vol, vol)
                mp.setOnCompletionListener {
                    it.release()
                    if (startupPlayer === it) startupPlayer = null
                }
                startupPlayer = mp
                mp.start()
            }
            return
        }

        val id = loadedIds[cue] ?: return
        if (loadedSampleIds.contains(id)) {
            runCatching {
                soundPool.play(id, vol, vol, 1, 0, 1.0f)
            }
        } else {
            pendingPlays[id] = vol
        }
    }

    fun release() {
        runCatching { startupPlayer?.release() }
        startupPlayer = null
        soundPool.release()
    }
}
