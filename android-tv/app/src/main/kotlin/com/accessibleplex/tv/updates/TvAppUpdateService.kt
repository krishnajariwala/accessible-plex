package com.accessibleplex.tv.updates

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.provider.Settings
import androidx.core.content.FileProvider
import com.accessibleplex.tv.BuildConfig
import com.accessibleplex.tv.data.TvUpdateInfo
import com.accessibleplex.tv.plex.PlexHttp
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import okhttp3.Request
import java.io.File
import java.security.MessageDigest

class TvAppUpdateService(private val context: Context) {

    suspend fun checkForUpdate(repo: String, currentVersion: String = BuildConfig.VERSION_NAME): TvUpdateInfo? =
        withContext(Dispatchers.IO) {
            val cleanRepo = repo.trim().trim('/')
            if (cleanRepo.isBlank() || !cleanRepo.contains('/')) return@withContext null
            val req = Request.Builder()
                .url("https://api.github.com/repos/$cleanRepo/releases/latest")
                .header("Accept", "application/vnd.github+json")
                .header("User-Agent", "AccessiblePlexTV/$currentVersion")
                .get()
                .build()
            PlexHttp.client.newCall(req).execute().use { resp ->
                if (!resp.isSuccessful) return@withContext null
                parseLatestReleaseJson(resp.body?.string().orEmpty(), currentVersion)
            }
        }

    suspend fun downloadVerifyAndPromptInstall(
        update: TvUpdateInfo,
        onProgress: (Int) -> Unit
    ): Boolean = withContext(Dispatchers.IO) {
        if (!context.packageManager.canRequestPackageInstalls()) {
            withContext(Dispatchers.Main) {
                val intent = Intent(
                    Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
                    Uri.parse("package:${context.packageName}")
                ).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                context.startActivity(intent)
            }
            return@withContext false
        }

        val sumsText = PlexHttp.client.newCall(Request.Builder().url(update.sumsUrl).build()).execute().use { resp ->
            check(resp.isSuccessful) { "Could not download SHA256SUMS.txt (HTTP ${resp.code})." }
            resp.body?.string().orEmpty()
        }
        val expectedHash = parseSha256Sums(sumsText)[update.assetName]
            ?: error("Missing SHA-256 entry for ${update.assetName}.")

        val updatesDir = File(context.cacheDir, "updates").apply { mkdirs() }
        val apkFile = File(updatesDir, update.assetName)
        if (apkFile.exists()) apkFile.delete()

        PlexHttp.client.newCall(Request.Builder().url(update.downloadUrl).build()).execute().use { resp ->
            check(resp.isSuccessful) { "Failed to download APK (HTTP ${resp.code})." }
            val body = resp.body ?: error("Empty APK response body.")
            val total = body.contentLength()
            var readTotal = 0L
            body.byteStream().use { input ->
                apkFile.outputStream().use { output ->
                    val buf = ByteArray(64 * 1024)
                    while (true) {
                        val n = input.read(buf)
                        if (n <= 0) break
                        output.write(buf, 0, n)
                        readTotal += n
                        if (total > 0) {
                            onProgress(((readTotal * 100) / total).toInt().coerceIn(0, 100))
                        }
                    }
                }
            }
        }

        val actualHash = sha256Hex(apkFile)
        if (!actualHash.equals(expectedHash, ignoreCase = true)) {
            apkFile.delete()
            error("SHA-256 verification failed! Update discarded for safety.")
        }

        val contentUri = FileProvider.getUriForFile(context, "${context.packageName}.fileprovider", apkFile)
        withContext(Dispatchers.Main) {
            val installIntent = Intent(Intent.ACTION_VIEW).apply {
                setDataAndType(contentUri, "application/vnd.android.package-archive")
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)
            }
            context.startActivity(installIntent)
        }
        true
    }

    companion object {
        private val json = Json { ignoreUnknownKeys = true }

        fun parseLatestReleaseJson(body: String, currentVersion: String): TvUpdateInfo? {
            val obj = runCatching { json.parseToJsonElement(body).jsonObject }.getOrNull() ?: return null
            val tag = obj["tag_name"]?.jsonPrimitive?.content?.trimStart('v', 'V') ?: return null
            if (!isNewerVersion(tag, currentVersion)) return null

            val assets = obj["assets"]?.jsonArray ?: return null
            var apkName = ""
            var apkUrl = ""
            var sumsUrl = ""
            for (elem in assets) {
                val a = elem.jsonObject
                val name = a["name"]?.jsonPrimitive?.content ?: continue
                val url = a["browser_download_url"]?.jsonPrimitive?.content ?: continue
                if (name.endsWith(".apk", ignoreCase = true) && name.contains("AccessiblePlexTV", ignoreCase = true)) {
                    apkName = name
                    apkUrl = url
                } else if (name.equals("SHA256SUMS.txt", ignoreCase = true)) {
                    sumsUrl = url
                }
            }
            if (apkUrl.isBlank() || sumsUrl.isBlank()) return null

            return TvUpdateInfo(
                version = tag,
                assetName = apkName,
                downloadUrl = apkUrl,
                sumsUrl = sumsUrl,
                releaseNotes = obj["body"]?.jsonPrimitive?.content ?: "",
                releasePageUrl = obj["html_url"]?.jsonPrimitive?.content ?: ""
            )
        }

        fun isNewerVersion(candidate: String, current: String): Boolean {
            val cParts = candidate.split('.').map { it.filter(Char::isDigit).toIntOrNull() ?: 0 }
            val curParts = current.split('.').map { it.filter(Char::isDigit).toIntOrNull() ?: 0 }
            val maxLen = maxOf(cParts.size, curParts.size)
            for (i in 0 until maxLen) {
                val a = cParts.getOrElse(i) { 0 }
                val b = curParts.getOrElse(i) { 0 }
                if (a != b) return a > b
            }
            return false
        }

        fun parseSha256Sums(text: String): Map<String, String> {
            val map = mutableMapOf<String, String>()
            text.lineSequence().forEach { line ->
                val trimmed = line.trim()
                if (trimmed.isBlank()) return@forEach
                val parts = trimmed.split(Regex("""\s+"""), limit = 2)
                if (parts.size == 2 && parts[0].length == 64) {
                    map[parts[1].trimStart('*')] = parts[0].lowercase()
                }
            }
            return map
        }

        fun sha256Hex(file: File): String {
            val md = MessageDigest.getInstance("SHA-256")
            file.inputStream().use { input ->
                val buf = ByteArray(64 * 1024)
                while (true) {
                    val n = input.read(buf)
                    if (n <= 0) break
                    md.update(buf, 0, n)
                }
            }
            return md.digest().joinToString("") { "%02x".format(it) }
        }
    }
}
