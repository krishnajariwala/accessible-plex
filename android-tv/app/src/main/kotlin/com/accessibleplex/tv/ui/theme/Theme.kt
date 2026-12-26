package com.accessibleplex.tv.ui.theme

import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.MaterialTheme
import androidx.tv.material3.darkColorScheme

object PlexPalette {
    val BgPrimary = Color(0xFF0F1117)
    val BgSecondary = Color(0xFF161922)
    val BgCard = Color(0xFF1D2230)
    val BgCardHover = Color(0xFF262D40)
    val BgElevated = Color(0xFF222838)
    val AccentAmber = Color(0xFFE5A00D)
    val FocusGold = Color(0xFFFFD04D)
    val TextPrimary = Color(0xFFF4F6FA)
    val TextSecondary = Color(0xFFA9B4C7)
    val BorderSubtle = Color(0xFF2A3144)
    val SuccessGreen = Color(0xFF3ECF8E)
    val DangerRed = Color(0xFFF26D6D)
}

@OptIn(ExperimentalTvMaterial3Api::class)
private val TvDarkColorScheme = darkColorScheme(
    primary = PlexPalette.AccentAmber,
    onPrimary = Color(0xFF111318),
    secondary = PlexPalette.FocusGold,
    onSecondary = Color(0xFF111318),
    background = PlexPalette.BgPrimary,
    onBackground = PlexPalette.TextPrimary,
    surface = PlexPalette.BgSecondary,
    onSurface = PlexPalette.TextPrimary,
    surfaceVariant = PlexPalette.BgCard,
    onSurfaceVariant = PlexPalette.TextSecondary,
    border = PlexPalette.BorderSubtle,
    error = PlexPalette.DangerRed,
    onError = Color.White
)

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun AccessiblePlexTvTheme(content: @Composable () -> Unit) {
    MaterialTheme(
        colorScheme = TvDarkColorScheme,
        content = content
    )
}
