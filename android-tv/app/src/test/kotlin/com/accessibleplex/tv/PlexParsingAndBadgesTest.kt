package com.accessibleplex.tv

import com.accessibleplex.tv.data.PlexConnection
import com.accessibleplex.tv.data.PlexMediaItem
import com.accessibleplex.tv.data.PlexServer
import com.accessibleplex.tv.plex.PhoneticCodeFormatter
import com.accessibleplex.tv.plex.PlexInviteService
import com.accessibleplex.tv.plex.PlexLibraryService
import com.accessibleplex.tv.plex.PlexServerService
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class PlexParsingAndBadgesTest {

    @Test
    fun parseResourcesJson_extractsOwnedAndInvitedServersWithScopedTokens() {
        val svc = PlexServerService("cid-test")
        val json = """
            [
              {
                "name": "Friend Shield",
                "clientIdentifier": "srv-1",
                "provides": "server",
                "owned": false,
                "accessToken": "scoped-tok-123",
                "sourceTitle": "Krosan606",
                "lastSeenAt": 1735000000,
                "connections": [
                  { "protocol": "http", "address": "192.168.1.20", "port": 32400, "uri": "http://192.168.1.20:32400", "local": true, "relay": false },
                  { "protocol": "https", "address": "plex.example.com", "port": 32400, "uri": "https://plex.example.com:32400", "local": false, "relay": false }
                ]
              }
            ]
        """.trimIndent()

        val servers = svc.parseResourcesJson(json, "fallback-tok")
        assertEquals(1, servers.size)
        assertEquals("Friend Shield", servers[0].name)
        assertFalse(servers[0].owned)
        assertEquals("scoped-tok-123", servers[0].accessToken)
        assertEquals("Krosan606", servers[0].sourceTitle)

        val prioritized = svc.prioritizeConnections(servers[0].connections, allowInsecureLanHttp = false)
        assertEquals(1, prioritized.size)
        assertEquals("https://plex.example.com:32400", prioritized[0].uri)
    }

    @Test
    fun parseMetadataList_detectsTrueHdAtmosHdrAndAudioDescription() {
        val server = PlexServer("LivingRoom", "srv-1", true, "tok")
        val svc = PlexLibraryService("cid-test")
        val json = """
            {
              "MediaContainer": {
                "Metadata": [
                  {
                    "ratingKey": "42",
                    "key": "/library/metadata/42",
                    "title": "Dune: Part Two",
                    "type": "movie",
                    "year": 2024,
                    "duration": 9960000,
                    "viewOffset": 2490000,
                    "Media": [
                      {
                        "id": 1,
                        "width": 3840,
                        "height": 2160,
                        "bitrate": 65000,
                        "videoCodec": "hevc",
                        "audioCodec": "truehd",
                        "audioChannels": 8,
                        "container": "mkv",
                        "Part": [
                          {
                            "id": 9,
                            "key": "/library/parts/9/file.mkv",
                            "duration": 9960000,
                            "size": 50000000000,
                            "container": "mkv",
                            "Stream": [
                              { "id": 1, "streamType": 1, "codec": "hevc", "height": 2160, "videoRange": "HDR", "DOVIProfile": 8 },
                              { "id": 2, "streamType": 2, "index": 1, "codec": "truehd", "channels": 8, "displayTitle": "English (TrueHD 7.1 Atmos)", "selected": true },
                              { "id": 3, "streamType": 2, "index": 2, "codec": "ac3", "channels": 6, "displayTitle": "English (Audio Description)", "visualImpaired": true }
                            ]
                          }
                        ]
                      }
                    ]
                  }
                ]
              }
            }
        """.trimIndent()

        val items = svc.parseMetadataList(json, server)
        assertEquals(1, items.size)
        val movie = items[0]
        assertEquals("4K DV", movie.resolutionBadge)
        assertEquals("TrueHD Atmos", movie.audioBadge)
        assertTrue(movie.hasAudioDescription)
        assertEquals(25, movie.progressPercent)

        val spoken = movie.accessibleSummary(announceAd = true)
        assertTrue(spoken.contains("Dune: Part Two"))
        assertTrue(spoken.contains("TrueHD Atmos"))
        assertTrue(spoken.contains("Audio Description available"))
    }

    @Test
    fun parsePendingInvitesJson_parsesIncomingInvite() {
        val svc = PlexInviteService("cid-test")
        val json = """
            [
              {
                "id": "inv-7",
                "machineName": "PlexKrosan606",
                "machineIdentifier": "abc",
                "owner": { "username": "Krosan606", "email": "friend@example.com" }
              }
            ]
        """.trimIndent()

        val invites = svc.parsePendingInvitesJson(json)
        assertEquals(1, invites.size)
        assertEquals("PlexKrosan606", invites[0].serverName)
        assertEquals("Krosan606", invites[0].ownerName)
    }

    @Test
    fun buildTimelineUrl_omitsToken() {
        val url = PlexLibraryService.buildTimelineUrl("https://plex.test:32400", "42", "/library/metadata/42", "playing", 12000, 99000)
        assertFalse(url.contains("Token", ignoreCase = true))
        assertTrue(url.contains("ratingKey=42"))
        assertTrue(url.contains("time=12000"))
    }

    @Test
    fun phoneticCodeFormatter_spellsLettersAndDigitsClearly() {
        assertEquals("Character 1 of 4: Q, as in Quebec", PhoneticCodeFormatter.formatCharacterSpoken(0, 4, 'q'))
        assertEquals("Character 4 of 4: digit Seven", PhoneticCodeFormatter.formatCharacterSpoken(3, 4, '7'))
        assertEquals(
            "Your 4-character Plex code is: Q, Quebec. G, Golf. R, Romeo. digit Seven.",
            PhoneticCodeFormatter.formatFullPhoneticSpoken("QGR7")
        )
        assertEquals("Quebec · Golf · Romeo · Seven", PhoneticCodeFormatter.formatInlinePhoneticLabel("qgr7"))
    }
}
