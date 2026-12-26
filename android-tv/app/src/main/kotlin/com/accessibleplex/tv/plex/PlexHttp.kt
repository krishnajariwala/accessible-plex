package com.accessibleplex.tv.plex

import android.os.Build
import okhttp3.OkHttpClient
import okhttp3.Request
import java.util.concurrent.TimeUnit

object PlexHttp {
    val client: OkHttpClient = OkHttpClient.Builder()
        .connectTimeout(10, TimeUnit.SECONDS)
        .readTimeout(25, TimeUnit.SECONDS)
        .writeTimeout(15, TimeUnit.SECONDS)
        .build()

    val probeClient: OkHttpClient = client.newBuilder()
        .connectTimeout(8, TimeUnit.SECONDS)
        .readTimeout(8, TimeUnit.SECONDS)
        .build()

    fun Request.Builder.withPlexHeaders(clientId: String, token: String? = null): Request.Builder {
        header("Accept", "application/json")
        header("X-Plex-Product", "Accessible Plex TV")
        header("X-Plex-Version", "1.0.2")
        header("X-Plex-Client-Identifier", clientId)
        header("X-Plex-Platform", "Android TV")
        header("X-Plex-Platform-Version", Build.VERSION.RELEASE ?: "14")
        header("X-Plex-Device", Build.MODEL ?: "Google TV")
        header("X-Plex-Device-Name", "Accessible Plex (${Build.MODEL ?: "TV"})")
        if (!token.isNullOrBlank()) {
            header("X-Plex-Token", token)
        }
        return this
    }
}
