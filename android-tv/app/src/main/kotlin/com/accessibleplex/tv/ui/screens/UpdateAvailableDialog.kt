package com.accessibleplex.tv.ui.screens

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.paneTitle
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.tv.material3.Button
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.Text
import com.accessibleplex.tv.BuildConfig
import com.accessibleplex.tv.data.TvUpdateInfo
import com.accessibleplex.tv.ui.theme.PlexPalette
import kotlinx.coroutines.delay

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun UpdateAvailableDialog(
    update: TvUpdateInfo,
    updateProgress: Int,
    statusText: String,
    onInstall: () -> Unit,
    onDismiss: () -> Unit
) {
    val isDownloading = updateProgress >= 0
    val installFocus = remember { FocusRequester() }

    LaunchedEffect(update.version) {
        delay(120L)
        runCatching { installFocus.requestFocus() }
    }

    Dialog(
        onDismissRequest = { if (!isDownloading) onDismiss() },
        properties = DialogProperties(
            dismissOnBackPress = !isDownloading,
            dismissOnClickOutside = false,
            usePlatformDefaultWidth = false
        )
    ) {
        Column(
            modifier = Modifier
                .widthIn(min = 520.dp, max = 680.dp)
                .background(PlexPalette.BgElevated, RoundedCornerShape(18.dp))
                .border(2.dp, PlexPalette.FocusGold, RoundedCornerShape(18.dp))
                .padding(28.dp)
                .semantics { paneTitle = "Update Available" },
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            Text(
                text = "Update Available: Accessible Plex TV v${update.version}",
                fontSize = 26.sp,
                fontWeight = FontWeight.Bold,
                color = PlexPalette.FocusGold,
                modifier = Modifier.semantics { heading() }
            )

            Text(
                text = "You are on version ${BuildConfig.VERSION_NAME}. Updates are verified with SHA-256 before installing.",
                fontSize = 15.sp,
                color = PlexPalette.TextPrimary
            )

            if (update.releaseNotes.isNotBlank()) {
                Text(
                    text = update.releaseNotes.trim(),
                    fontSize = 14.sp,
                    color = PlexPalette.TextSecondary,
                    maxLines = 4,
                    overflow = TextOverflow.Ellipsis
                )
            }

            Text(
                text = if (isDownloading) {
                    "Downloading and verifying update: $updateProgress%"
                } else {
                    statusText.ifBlank { "Press Select to install version ${update.version}, or Right for Later." }
                },
                fontSize = 14.sp,
                color = PlexPalette.FocusGold,
                modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite }
            )

            Spacer(Modifier.height(6.dp))

            Row(
                horizontalArrangement = Arrangement.spacedBy(14.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Button(
                    onClick = onInstall,
                    enabled = !isDownloading,
                    modifier = Modifier
                        .focusRequester(installFocus)
                        .semantics(mergeDescendants = true) {
                            contentDescription = if (isDownloading) {
                                "Downloading update $updateProgress percent"
                            } else {
                                "Install Update version ${update.version}"
                            }
                        }
                ) {
                    Text(
                        if (isDownloading) "Downloading $updateProgress%" else "Install Update v${update.version}",
                        modifier = Modifier.clearAndSetSemantics {}
                    )
                }

                Button(
                    onClick = onDismiss,
                    enabled = !isDownloading,
                    modifier = Modifier.semantics(mergeDescendants = true) {
                        contentDescription = "Later, dismiss update dialog"
                    }
                ) {
                    Text("Later", modifier = Modifier.clearAndSetSemantics {})
                }
            }
        }
    }
}
