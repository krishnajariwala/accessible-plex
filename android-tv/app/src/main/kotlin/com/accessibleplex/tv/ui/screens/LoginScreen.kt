package com.accessibleplex.tv.ui.screens

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.tv.material3.Button
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.Text
import com.accessibleplex.tv.data.PlexPin
import com.accessibleplex.tv.ui.theme.PlexPalette

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun LoginScreen(
    pin: PlexPin?,
    statusMessage: String,
    isLoading: Boolean,
    onRequestNewCode: () -> Unit
) {
    val refreshFocus = remember { FocusRequester() }
    LaunchedEffect(Unit) { runCatching { refreshFocus.requestFocus() } }

    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(PlexPalette.BgPrimary)
            .padding(48.dp),
        contentAlignment = Alignment.Center
    ) {
        Column(
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.Center
        ) {
            Text(
                text = "Accessible Plex for Google TV",
                fontSize = 36.sp,
                fontWeight = FontWeight.Bold,
                color = PlexPalette.AccentAmber
            )
            Spacer(Modifier.height(14.dp))
            Text(
                text = "On your phone or computer, open plex.tv/link and enter this code:",
                fontSize = 20.sp,
                color = PlexPalette.TextSecondary
            )
            Spacer(Modifier.height(28.dp))

            Box(
                modifier = Modifier
                    .background(PlexPalette.BgCard, RoundedCornerShape(18.dp))
                    .padding(horizontal = 48.dp, vertical = 26.dp)
                    .semantics {
                        liveRegion = LiveRegionMode.Polite
                        contentDescription = if (pin != null) {
                            "Plex sign-in code: ${pin.code.toCharArray().joinToString(" ")}"
                        } else {
                            "Loading sign-in code"
                        }
                    }
            ) {
                Text(
                    text = pin?.code ?: if (isLoading) "..." else "----",
                    fontSize = 54.sp,
                    fontWeight = FontWeight.ExtraBold,
                    letterSpacing = 12.sp,
                    color = PlexPalette.FocusGold
                )
            }

            Spacer(Modifier.height(22.dp))
            Text(
                text = statusMessage,
                fontSize = 16.sp,
                color = PlexPalette.TextSecondary,
                modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite }
            )
            Spacer(Modifier.height(28.dp))
            Button(
                onClick = onRequestNewCode,
                modifier = Modifier.focusRequester(refreshFocus)
            ) {
                Text("Get New Code")
            }
        }
    }
}
