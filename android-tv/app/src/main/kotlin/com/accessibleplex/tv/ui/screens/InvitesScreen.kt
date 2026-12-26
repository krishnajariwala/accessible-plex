package com.accessibleplex.tv.ui.screens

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
import androidx.compose.foundation.lazy.items
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.tv.material3.Button
import androidx.tv.material3.Card
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.Text
import com.accessibleplex.tv.data.AcceptedShare
import com.accessibleplex.tv.data.PendingServerInvite
import com.accessibleplex.tv.ui.theme.PlexPalette

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun InvitesScreen(
    pendingInvites: List<PendingServerInvite>,
    acceptedShares: List<AcceptedShare>,
    onAccept: (PendingServerInvite) -> Unit,
    onDecline: (PendingServerInvite) -> Unit,
    onRefresh: () -> Unit
) {
    LazyColumn(
        modifier = Modifier.fillMaxSize(),
        contentPadding = PaddingValues(horizontal = 36.dp, vertical = 24.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp)
    ) {
        item {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    "Server Invites & Sharing",
                    fontSize = 28.sp,
                    fontWeight = FontWeight.Bold,
                    color = PlexPalette.AccentAmber
                )
                Button(onClick = onRefresh) { Text("Refresh Invites") }
            }
            Spacer(Modifier.height(8.dp))
            Text("Pending Incoming Invites", fontSize = 20.sp, fontWeight = FontWeight.SemiBold, color = PlexPalette.TextPrimary)
        }

        if (pendingInvites.isEmpty()) {
            item {
                Text("No pending incoming server invites right now.", fontSize = 15.sp, color = PlexPalette.TextSecondary)
            }
        } else {
            items(pendingInvites, key = { it.id }) { inv ->
                Card(
                    onClick = { onAccept(inv) },
                    modifier = Modifier
                        .fillMaxWidth()
                        .semantics(mergeDescendants = true) { contentDescription = inv.accessibleLabel }
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth().padding(16.dp),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text(inv.serverName, fontSize = 18.sp, fontWeight = FontWeight.Bold, color = PlexPalette.TextPrimary)
                            Text("Invited by ${inv.ownerName}", fontSize = 14.sp, color = PlexPalette.TextSecondary)
                        }
                        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                            Button(onClick = { onAccept(inv) }) { Text("Accept") }
                            Button(onClick = { onDecline(inv) }) { Text("Decline") }
                        }
                    }
                }
            }
        }

        item {
            Spacer(Modifier.height(12.dp))
            Text("Active Shared Servers", fontSize = 20.sp, fontWeight = FontWeight.SemiBold, color = PlexPalette.TextPrimary)
        }

        if (acceptedShares.isEmpty()) {
            item {
                Text("No active shares found.", fontSize = 15.sp, color = PlexPalette.TextSecondary)
            }
        } else {
            items(acceptedShares, key = { it.id }) { share ->
                Text(share.displayLabel, fontSize = 15.sp, color = PlexPalette.TextPrimary, modifier = Modifier.padding(vertical = 4.dp))
            }
        }
    }
}
