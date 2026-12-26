package com.accessibleplex.tv.ui.screens

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.tv.material3.Border
import androidx.tv.material3.Button
import androidx.tv.material3.Card
import androidx.tv.material3.CardDefaults
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.Text
import com.accessibleplex.tv.data.PlexPin
import com.accessibleplex.tv.data.TvUpdateInfo
import com.accessibleplex.tv.plex.PhoneticCodeFormatter
import com.accessibleplex.tv.ui.theme.PlexPalette

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun LoginScreen(
    pin: PlexPin?,
    statusMessage: String,
    isLoading: Boolean,
    availableUpdate: TvUpdateInfo? = null,
    onInstallUpdate: () -> Unit = {},
    onDismissUpdate: () -> Unit = {},
    onReadCodeSlowly: () -> Unit = {},
    onSpeakCharacter: (Int, Char) -> Unit = { _, _ -> },
    onRequestNewCode: () -> Unit
) {
    val readBtnFocus = remember { FocusRequester() }
    LaunchedEffect(pin?.code) {
        runCatching { readBtnFocus.requestFocus() }
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(PlexPalette.BgPrimary)
    ) {
        availableUpdate?.let { upd ->
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .background(PlexPalette.BgElevated)
                    .padding(horizontal = 24.dp, vertical = 10.dp),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    "Update available: Accessible Plex TV v${upd.version}",
                    fontSize = 15.sp,
                    fontWeight = FontWeight.SemiBold,
                    color = PlexPalette.FocusGold
                )
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Button(onClick = onInstallUpdate) { Text("Install Update") }
                    Button(onClick = onDismissUpdate) { Text("Later") }
                }
            }
        }

        Box(
            modifier = Modifier
                .weight(1f)
                .fillMaxWidth()
                .padding(horizontal = 48.dp, vertical = 28.dp),
            contentAlignment = Alignment.Center
        ) {
            Column(
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.Center
            ) {
                Text(
                    text = "Accessible Plex for Google TV",
                    fontSize = 34.sp,
                    fontWeight = FontWeight.Bold,
                    color = PlexPalette.AccentAmber
                )
                Spacer(Modifier.height(10.dp))
                Text(
                    text = "On your phone or computer, go to plex.tv/link and enter this 4-character code:",
                    fontSize = 19.sp,
                    color = PlexPalette.TextSecondary
                )
                Spacer(Modifier.height(26.dp))

                if (pin != null && pin.code.isNotBlank()) {
                    val code = pin.code.trim().uppercase()
                    Row(
                        horizontalArrangement = Arrangement.spacedBy(18.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        code.forEachIndexed { index, ch ->
                            val phonetic = PhoneticCodeFormatter.phoneticWord(ch)
                            val spokenDesc = PhoneticCodeFormatter.formatCharacterSpoken(index, code.length, ch)
                            Card(
                                onClick = { onSpeakCharacter(index, ch) },
                                border = CardDefaults.border(
                                    focusedBorder = Border(
                                        border = BorderStroke(3.dp, PlexPalette.FocusGold),
                                        shape = RoundedCornerShape(16.dp)
                                    )
                                ),
                                colors = CardDefaults.colors(containerColor = PlexPalette.BgCard),
                                modifier = Modifier
                                    .width(126.dp)
                                    .clearAndSetSemantics {
                                        role = Role.Button
                                        contentDescription = "$spokenDesc. Press Select to hear again."
                                    }
                            ) {
                                Column(
                                    horizontalAlignment = Alignment.CenterHorizontally,
                                    modifier = Modifier
                                        .fillMaxWidth()
                                        .padding(vertical = 18.dp, horizontal = 8.dp)
                                ) {
                                    Text(
                                        text = ch.toString(),
                                        fontSize = 52.sp,
                                        fontWeight = FontWeight.ExtraBold,
                                        color = PlexPalette.FocusGold
                                    )
                                    Spacer(Modifier.height(4.dp))
                                    Text(
                                        text = phonetic,
                                        fontSize = 15.sp,
                                        fontWeight = FontWeight.SemiBold,
                                        color = PlexPalette.TextSecondary
                                    )
                                }
                            }
                        }
                    }

                    Spacer(Modifier.height(14.dp))
                    Text(
                        text = PhoneticCodeFormatter.formatInlinePhoneticLabel(code),
                        fontSize = 16.sp,
                        color = PlexPalette.TextPrimary
                    )
                    Spacer(Modifier.height(6.dp))
                    Text(
                        text = "Tip: Use Left and Right arrows above to hear one character at a time.",
                        fontSize = 14.sp,
                        color = PlexPalette.TextSecondary
                    )
                } else {
                    Box(
                        modifier = Modifier
                            .background(PlexPalette.BgCard, RoundedCornerShape(18.dp))
                            .padding(horizontal = 48.dp, vertical = 26.dp)
                    ) {
                        Text(
                            text = if (isLoading) "Loading..." else "----",
                            fontSize = 44.sp,
                            fontWeight = FontWeight.ExtraBold,
                            color = PlexPalette.FocusGold
                        )
                    }
                }

                Spacer(Modifier.height(22.dp))
                Text(
                    text = statusMessage,
                    fontSize = 15.sp,
                    color = PlexPalette.TextSecondary,
                    modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite }
                )
                Spacer(Modifier.height(24.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(16.dp)) {
                    Button(
                        onClick = onReadCodeSlowly,
                        enabled = pin != null && pin.code.isNotBlank(),
                        modifier = Modifier.focusRequester(readBtnFocus)
                    ) {
                        Text("Read Code Slowly (Phonetic)")
                    }
                    Button(onClick = onRequestNewCode) {
                        Text("Get New Code")
                    }
                }
            }
        }
    }
}
