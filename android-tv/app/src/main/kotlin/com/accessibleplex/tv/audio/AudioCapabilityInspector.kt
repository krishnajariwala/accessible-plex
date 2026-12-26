package com.accessibleplex.tv.audio

import android.content.Context
import android.media.AudioFormat
import androidx.annotation.OptIn
import androidx.media3.common.util.UnstableApi
import androidx.media3.exoplayer.audio.AudioCapabilities

data class PassthroughStatus(
    val supportedFormats: List<String>,
    val supportsTrueHdAtmos: Boolean,
    val supportsEac3Atmos: Boolean,
    val supportsDtsHdOrX: Boolean,
    val maxChannels: Int
) {
    val summaryText: String
        get() = if (supportedFormats.isEmpty()) {
            "Multi-channel PCM only (no HDMI bitstream detected)"
        } else {
            supportedFormats.joinToString(" · ")
        }
}

@OptIn(UnstableApi::class)
object AudioCapabilityInspector {
    @Suppress("DEPRECATION")
    fun inspect(context: Context): PassthroughStatus {
        val caps = AudioCapabilities.getCapabilities(context)
        val formats = mutableListOf<String>()

        val trueHd = caps.supportsEncoding(AudioFormat.ENCODING_DOLBY_TRUEHD)
        val eac3Joc = caps.supportsEncoding(AudioFormat.ENCODING_E_AC3_JOC)
        val eac3 = caps.supportsEncoding(AudioFormat.ENCODING_E_AC3)
        val dtsHd = caps.supportsEncoding(AudioFormat.ENCODING_DTS_HD)
        val dts = caps.supportsEncoding(AudioFormat.ENCODING_DTS)
        val ac3 = caps.supportsEncoding(AudioFormat.ENCODING_AC3)
        val dtsUhd = try {
            caps.supportsEncoding(AudioFormat.ENCODING_DTS_UHD_P1)
        } catch (_: Throwable) {
            false
        }

        if (trueHd) formats += "Dolby TrueHD Atmos"
        if (eac3Joc) formats += "DD+ Atmos"
        else if (eac3) formats += "Dolby Digital+"
        if (dtsUhd) formats += "DTS:X"
        if (dtsHd) formats += "DTS-HD MA"
        if (dts) formats += "DTS"
        if (ac3) formats += "Dolby Digital AC-3"

        return PassthroughStatus(
            supportedFormats = formats,
            supportsTrueHdAtmos = trueHd,
            supportsEac3Atmos = eac3Joc,
            supportsDtsHdOrX = dtsHd || dtsUhd,
            maxChannels = caps.maxChannelCount
        )
    }
}
