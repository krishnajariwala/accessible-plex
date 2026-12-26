package com.accessibleplex.tv

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.lifecycle.viewmodel.compose.viewModel
import com.accessibleplex.tv.ui.TvAppViewModel
import com.accessibleplex.tv.ui.TvMainScaffold
import com.accessibleplex.tv.ui.TvRoute
import com.accessibleplex.tv.ui.theme.AccessiblePlexTvTheme

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContent {
            AccessiblePlexTvTheme {
                val vm: TvAppViewModel = viewModel()
                val uiState by vm.uiState.collectAsState()
                val playerState by vm.playerState.collectAsState()
                val continuousAiAd by vm.continuousAiAdActive.collectAsState()

                BackHandler(enabled = uiState.route != TvRoute.HOME && uiState.route != TvRoute.LOGIN) {
                    vm.navigateBack()
                }

                TvMainScaffold(
                    vm = vm,
                    state = uiState,
                    playerState = playerState,
                    continuousAiAdActive = continuousAiAd
                )
            }
        }
    }
}
