package com.accessibleplex.tv

import com.accessibleplex.tv.updates.TvAppUpdateService
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

class TvUpdateServiceTest {

    @Test
    fun isNewerVersion_comparesSemanticVersions() {
        assertTrue(TvAppUpdateService.isNewerVersion("1.0.3", "1.0.2"))
        assertTrue(TvAppUpdateService.isNewerVersion("1.1.0", "1.0.9"))
        assertFalse(TvAppUpdateService.isNewerVersion("1.0.2", "1.0.2"))
        assertFalse(TvAppUpdateService.isNewerVersion("1.0.1", "1.0.2"))
    }

    @Test
    fun parseLatestReleaseJson_findsTvApkAndSha256Sums() {
        val json = """
            {
              "tag_name": "v1.0.3",
              "html_url": "https://github.com/krishnajariwala/accessible-plex/releases/tag/v1.0.3",
              "body": "Google TV update",
              "assets": [
                { "name": "AccessiblePlex-Setup-1.0.3.exe", "browser_download_url": "https://example.com/win.exe" },
                { "name": "AccessiblePlexTV-1.0.3.apk", "browser_download_url": "https://example.com/tv.apk" },
                { "name": "SHA256SUMS.txt", "browser_download_url": "https://example.com/SHA256SUMS.txt" }
              ]
            }
        """.trimIndent()
        val info = TvAppUpdateService.parseLatestReleaseJson(json, "1.0.2")
        assertNotNull(info)
        assertEquals("1.0.3", info!!.version)
        assertEquals("AccessiblePlexTV-1.0.3.apk", info.assetName)
        assertEquals("https://example.com/tv.apk", info.downloadUrl)
    }

    @Test
    fun parseSha256Sums_andSha256Hex_verifyIntegrity() {
        val tmp = File.createTempFile("aplex-tv-", ".bin")
        try {
            tmp.writeText("accessible-plex-tv")
            val hash = TvAppUpdateService.sha256Hex(tmp)
            val sums = TvAppUpdateService.parseSha256Sums("$hash  AccessiblePlexTV-1.0.3.apk\n")
            assertEquals(hash, sums["AccessiblePlexTV-1.0.3.apk"])
        } finally {
            tmp.delete()
        }
    }
}
