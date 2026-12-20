package com.companyguard.app.ui.screens

import androidx.compose.foundation.layout.*
import androidx.compose.material3.*
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp

@Composable
fun DashboardScreen(
    onReminders: () -> Unit,
    onV1Records: () -> Unit,
    onVehicles: () -> Unit,
    onEmployees: () -> Unit,
    onLogout: () -> Unit
) {
    Column(modifier = Modifier.fillMaxSize().padding(24.dp)) {
        Text("Tableau de bord", style = MaterialTheme.typography.headlineMedium)
        Spacer(Modifier.height(24.dp))
        Button(onClick = onReminders) { Text("Rappels") }
        Spacer(Modifier.height(12.dp))
        Button(onClick = onV1Records) { Text("Tâches, calendrier, contrats, documents, actifs") }
        Spacer(Modifier.height(12.dp))
        Button(onClick = onVehicles) { Text("Véhicules / équipements") }
        Spacer(Modifier.height(12.dp))
        Button(onClick = onEmployees) { Text("Employés") }
        Spacer(Modifier.height(12.dp))
        TextButton(onClick = onLogout) { Text("Déconnexion") }
    }
}
