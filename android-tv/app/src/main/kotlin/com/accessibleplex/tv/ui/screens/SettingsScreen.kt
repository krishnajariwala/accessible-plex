package com.accessibleplex.tv.ui.screens

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.OutlinedTextField
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.toggleableState
import androidx.compose.ui.state.ToggleableState
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.tv.material3.Button
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.Text
import com.accessibleplex.tv.BuildConfig
import com.accessibleplex.tv.audio.PassthroughStatus
import com.accessibleplex.tv.data.AdVoiceEngine
import com.accessibleplex.tv.data.AiProvider
import com.accessibleplex.tv.data.TvAppSettings
import com.accessibleplex.tv.ui.theme.PlexPalette

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun SettingsScreen(
    settings: TvAppSettings,
    passthroughStatus: PassthroughStatus,
    username: String,
    geminiKeySet: Boolean,
    claudeKeySet: Boolean,
    openAiKeySet: Boolean,
    updateStatusText: String,
    hasUpdateAvailable: Boolean,
    onUpdateSettings: ((TvAppSettings) -> TvAppSettings, String?) -> Unit,
    onSaveApiKey: (AiProvider, String) -> Unit,
    onClearApiKeys: () -> Unit,
    onTestEarconAndVoice: () -> Unit,
    onCheckForUpdates: () -> Unit,
    onInstallUpdate: () -> Unit,
    onRefreshServers: () -> Unit,
    onSignOut: () -> Unit
) {
    var companionUrlDraft by remember(settings.companionEndpointUrl) { mutableStateOf(settings.companionEndpointUrl) }
    var geminiDraft by remember { mutableStateOf("") }
    var claudeDraft by remember { mutableStateOf("") }
    var openAiDraft by remember { mutableStateOf("") }

    LazyColumn(
        modifier = Modifier.fillMaxSize(),
        contentPadding = PaddingValues(horizontal = 36.dp, vertical = 24.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp)
    ) {
        item {
            Text("Settings", fontSize = 30.sp, fontWeight = FontWeight.Bold, color = PlexPalette.AccentAmber)
        }

        // Section 1: Audio & HDMI Passthrough (Nvidia Shield / AVR)
        item {
            SettingsSectionCard("Audio & HDMI Bitstream Passthrough") {
                Text(
                    text = "Detected HDMI Capabilities: ${passthroughStatus.summaryText} (up to ${passthroughStatus.maxChannels}ch)",
                    fontSize = 14.sp,
                    color = PlexPalette.FocusGold
                )
                Spacer(Modifier.height(10.dp))
                SettingToggleButton(
                    label = "HDMI Bitstream Passthrough (TrueHD Atmos, DD+ Atmos, DTS-HD MA, DTS:X)",
                    enabled = settings.enablePassthrough
                ) {
                    val next = !settings.enablePassthrough
                    onUpdateSettings({ it.copy(enablePassthrough = next) }, "HDMI passthrough ${if (next) "enabled" else "disabled"}")
                }
                Spacer(Modifier.height(8.dp))
                SettingToggleButton(
                    label = "Release Passthrough on Pause (lets TalkBack speak over HDMI)",
                    enabled = settings.releasePassthroughOnPause
                ) {
                    val next = !settings.releasePassthroughOnPause
                    onUpdateSettings({ it.copy(releasePassthroughOnPause = next) }, "Release on pause ${if (next) "enabled" else "disabled"}")
                }
                Spacer(Modifier.height(8.dp))
                SettingToggleButton(
                    label = "Earcons (Startup sound logo, update chime & navigation cues)",
                    enabled = settings.enableEarcons
                ) {
                    val next = !settings.enableEarcons
                    onUpdateSettings({ it.copy(enableEarcons = next) }, "Earcons ${if (next) "enabled" else "disabled"}")
                }
                Spacer(Modifier.height(10.dp))
                Button(onClick = onTestEarconAndVoice) {
                    Text("Test Earcon & Neural AD Voice")
                }
            }
        }

        // Section 2: Audio Description & AI
        item {
            SettingsSectionCard("Audio Description & AI") {
                SettingToggleButton(
                    label = "Prefer Embedded Audio Description Track by Default",
                    enabled = settings.preferAudioDescriptionByDefault
                ) {
                    val next = !settings.preferAudioDescriptionByDefault
                    onUpdateSettings({ it.copy(preferAudioDescriptionByDefault = next) }, "Prefer embedded AD ${if (next) "on" else "off"}")
                }
                Spacer(Modifier.height(8.dp))
                SettingToggleButton(
                    label = "Announce \"Audio Description available\" While Browsing",
                    enabled = settings.announceAdWhileBrowsing
                ) {
                    val next = !settings.announceAdWhileBrowsing
                    onUpdateSettings({ it.copy(announceAdWhileBrowsing = next) }, "AD browse announcements ${if (next) "on" else "off"}")
                }
                Spacer(Modifier.height(8.dp))
                SettingToggleButton(
                    label = "Auto-Enable Continuous AI AD When No Embedded AD Exists",
                    enabled = settings.enableContinuousAiAd
                ) {
                    val next = !settings.enableContinuousAiAd
                    onUpdateSettings({ it.copy(enableContinuousAiAd = next) }, "Continuous AI AD auto-enable ${if (next) "on" else "off"}")
                }
                Spacer(Modifier.height(10.dp))
                val currentVoice = runCatching { AdVoiceEngine.valueOf(settings.voiceEngine) }.getOrDefault(AdVoiceEngine.PIPER_NEURAL)
                Button(onClick = {
                    val next = if (currentVoice == AdVoiceEngine.PIPER_NEURAL) AdVoiceEngine.ANDROID_TTS else AdVoiceEngine.PIPER_NEURAL
                    onUpdateSettings({ it.copy(voiceEngine = next.name) }, "Narrator voice: ${next.label}")
                }) {
                    Text("Narrator Voice: ${currentVoice.label}")
                }
                Spacer(Modifier.height(8.dp))
                val currentProvider = runCatching { AiProvider.valueOf(settings.aiProvider) }.getOrDefault(AiProvider.GOOGLE_GEMINI)
                Button(onClick = {
                    val entries = AiProvider.entries
                    val next = entries[(entries.indexOf(currentProvider) + 1) % entries.size]
                    onUpdateSettings({ it.copy(aiProvider = next.name) }, "AI Vision Provider: ${next.label}")
                }) {
                    Text("AI Provider: ${currentProvider.label}")
                }

                Spacer(Modifier.height(12.dp))
                Text("Windows PC Companion Endpoint (Free Local AI on Home Wi-Fi):", fontSize = 14.sp, color = PlexPalette.TextSecondary)
                Row(
                    horizontalArrangement = Arrangement.spacedBy(10.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier.fillMaxWidth()
                ) {
                    OutlinedTextField(
                        value = companionUrlDraft,
                        onValueChange = { companionUrlDraft = it },
                        singleLine = true,
                        modifier = Modifier.weight(1f)
                    )
                    Button(onClick = {
                        onUpdateSettings({ it.copy(companionEndpointUrl = companionUrlDraft.trim()) }, "Saved Windows PC Companion URL")
                    }) { Text("Save URL") }
                }

                Spacer(Modifier.height(12.dp))
                Text("Optional Cloud AI Keys (Encrypted with Android Keystore):", fontSize = 14.sp, color = PlexPalette.TextSecondary)
                ApiKeyRow(
                    label = "Gemini (${if (geminiKeySet) "Saved" else "Not set"})",
                    value = geminiDraft,
                    onValueChange = { geminiDraft = it },
                    onSave = { onSaveApiKey(AiProvider.GOOGLE_GEMINI, geminiDraft); geminiDraft = "" }
                )
                ApiKeyRow(
                    label = "Claude (${if (claudeKeySet) "Saved" else "Not set"})",
                    value = claudeDraft,
                    onValueChange = { claudeDraft = it },
                    onSave = { onSaveApiKey(AiProvider.ANTHROPIC_CLAUDE, claudeDraft); claudeDraft = "" }
                )
                ApiKeyRow(
                    label = "OpenAI GPT (${if (openAiKeySet) "Saved" else "Not set"})",
                    value = openAiDraft,
                    onValueChange = { openAiDraft = it },
                    onSave = { onSaveApiKey(AiProvider.OPENAI_GPT, openAiDraft); openAiDraft = "" }
                )
                Spacer(Modifier.height(8.dp))
                Button(onClick = onClearApiKeys) { Text("Clear Saved AI Keys") }
            }
        }

        // Section 3: Playback
        item {
            SettingsSectionCard("Playback & Security") {
                SettingToggleButton("Auto-Play Next Episode", settings.autoPlayNextEpisode) {
                    val next = !settings.autoPlayNextEpisode
                    onUpdateSettings({ it.copy(autoPlayNextEpisode = next) }, "Auto-play next episode ${if (next) "on" else "off"}")
                }
                Spacer(Modifier.height(8.dp))
                SettingToggleButton("Auto-Skip TV Intros", settings.autoSkipIntro) {
                    val next = !settings.autoSkipIntro
                    onUpdateSettings({ it.copy(autoSkipIntro = next) }, "Auto-skip intros ${if (next) "on" else "off"}")
                }
                Spacer(Modifier.height(8.dp))
                SettingToggleButton("Allow Unencrypted Local LAN HTTP Fallback", settings.allowInsecureLanHttp) {
                    val next = !settings.allowInsecureLanHttp
                    onUpdateSettings({ it.copy(allowInsecureLanHttp = next) }, "LAN HTTP fallback ${if (next) "enabled" else "disabled"}")
                }
            }
        }

        // Section 4: Account & SHA-256 Verified Auto-Updates
        item {
            SettingsSectionCard("Account & GitHub Releases Auto-Updates") {
                Text("Signed in as: ${username.ifBlank { "Unknown" }}  ·  Version ${BuildConfig.VERSION_NAME}", fontSize = 15.sp, color = PlexPalette.TextPrimary)
                if (updateStatusText.isNotBlank()) {
                    Spacer(Modifier.height(4.dp))
                    Text(updateStatusText, fontSize = 14.sp, color = PlexPalette.FocusGold)
                }
                Spacer(Modifier.height(10.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    Button(onClick = onCheckForUpdates) { Text("Check for Updates") }
                    if (hasUpdateAvailable) {
                        Button(onClick = onInstallUpdate) { Text("Download & Install Update") }
                    }
                    Button(onClick = onRefreshServers) { Text("Refresh Servers") }
                    Button(onClick = onSignOut) { Text("Sign Out") }
                }
            }
        }
    }
}

@Composable
private fun SettingsSectionCard(title: String, content: @Composable () -> Unit) {
    Column(
        modifier = Modifier
            .fillMaxWidth()
            .background(PlexPalette.BgSecondary, RoundedCornerShape(14.dp))
            .padding(20.dp)
    ) {
        Text(title, fontSize = 20.sp, fontWeight = FontWeight.SemiBold, color = PlexPalette.TextPrimary)
        Spacer(Modifier.height(12.dp))
        content()
    }
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
private fun SettingToggleButton(label: String, enabled: Boolean, onClick: () -> Unit) {
    val stateWord = if (enabled) "On" else "Off"
    Button(
        onClick = onClick,
        modifier = Modifier.semantics(mergeDescendants = true) {
            role = Role.Switch
            toggleableState = ToggleableState(enabled)
            contentDescription = label
        }
    ) {
        Text("$label: $stateWord", modifier = Modifier.clearAndSetSemantics {})
    }
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
private fun ApiKeyRow(label: String, value: String, onValueChange: (String) -> Unit, onSave: () -> Unit) {
    Row(
        horizontalArrangement = Arrangement.spacedBy(10.dp),
        verticalAlignment = Alignment.CenterVertically,
        modifier = Modifier.fillMaxWidth().padding(top = 6.dp)
    ) {
        OutlinedTextField(
            value = value,
            onValueChange = onValueChange,
            label = { Text(label) },
            singleLine = true,
            visualTransformation = PasswordVisualTransformation(),
            modifier = Modifier.weight(1f)
        )
        Button(onClick = onSave) { Text("Save") }
    }
}
