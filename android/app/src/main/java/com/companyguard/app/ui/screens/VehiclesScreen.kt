package com.companyguard.app.ui.screens

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.ArrowBack
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import com.companyguard.app.data.api.MaintenanceDto
import com.companyguard.app.data.api.VehicleDto
import com.companyguard.app.data.repository.VehicleRepository
import kotlinx.coroutines.launch

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun VehiclesScreen(repository: VehicleRepository, onBack: () -> Unit) {
    var vehicles by remember { mutableStateOf<List<VehicleDto>>(emptyList()) }
    var loading by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    var selectedVehicle by remember { mutableStateOf<VehicleDto?>(null) }
    var maintenance by remember { mutableStateOf<List<MaintenanceDto>>(emptyList()) }
    var maintenanceLoading by remember { mutableStateOf(false) }
    val scope = rememberCoroutineScope()

    LaunchedEffect(Unit) {
        loading = true
        error = null
        repository.vehicles().onSuccess { vehicles = it }
            .onFailure { error = it.message ?: "Chargement impossible." }
        loading = false
    }

    if (selectedVehicle != null) {
        val vehicle = selectedVehicle!!
        Column(Modifier.fillMaxSize().padding(16.dp)) {
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                Button(onClick = { selectedVehicle = null }) { Text("Retour") }
                Text("Maintenance", style = MaterialTheme.typography.titleMedium)
            }
            Spacer(Modifier.height(8.dp))
            Button(onClick = { scope.launch { repository.generateMaintenanceReminders(vehicle.id) } }) { Text("Générer rappels") }
            Spacer(Modifier.height(8.dp))
            Card(modifier = Modifier.fillMaxWidth()) {
                Column(modifier = Modifier.padding(12.dp)) {
                    Text(vehicle.name, style = MaterialTheme.typography.titleLarge)
                    Text(vehicle.vehicleType, style = MaterialTheme.typography.bodyMedium)
                    if (!vehicle.registration.isNullOrBlank()) {
                        Text("Immatriculation : ${vehicle.registration}", style = MaterialTheme.typography.bodySmall)
                    }
                    if (!vehicle.insurancePolicy.isNullOrBlank()) {
                        Text("Assurance : ${vehicle.insurancePolicy}", style = MaterialTheme.typography.bodySmall)
                    }
                                        if (!vehicle.insuranceExpiryUtc.isNullOrBlank()) { Text("Assurance jusqu'au : ${vehicle.insuranceExpiryUtc}", style = MaterialTheme.typography.bodySmall) }
                                        if (!vehicle.technicalInspectionExpiryUtc.isNullOrBlank()) { Text("Contrôle technique jusqu'au : ${vehicle.technicalInspectionExpiryUtc}", style = MaterialTheme.typography.bodySmall) }
                    Text("Kilométrage : ${vehicle.mileage}", style = MaterialTheme.typography.bodySmall)
                }
            }
            Spacer(Modifier.height(12.dp))
            Text("Historique de maintenance", style = MaterialTheme.typography.titleSmall)
            Spacer(Modifier.height(8.dp))
            scope.launch {
                maintenanceLoading = true
                repository.maintenance(vehicle.id).onSuccess { maintenance = it }
                    .onFailure { error = it.message }
                maintenanceLoading = false
            }
            if (maintenanceLoading) {
                Box(Modifier.fillMaxWidth(), contentAlignment = androidx.compose.ui.Alignment.Center) {
                    CircularProgressIndicator()
                }
            } else if (maintenance.isEmpty()) {
                Text("Aucune maintenance enregistrée.", style = MaterialTheme.typography.bodySmall)
            } else {
                LazyColumn(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    items(maintenance) { item ->
                        Card(modifier = Modifier.fillMaxWidth()) {
                            Column(modifier = Modifier.padding(12.dp)) {
                                Text(item.description, style = MaterialTheme.typography.bodyMedium)
                                Text("Effectué le : ${item.performedAtUtc}", style = MaterialTheme.typography.bodySmall)
                                if (item.nextDueUtc != null) {
                                    Text("Prochaine échéance : ${item.nextDueUtc}", style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.primary)
                                }
                            }
                        }
                    }
                }
            }
        }
    } else {
        Column(Modifier.fillMaxSize().padding(16.dp)) {
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                Text("Véhicules / équipements", style = MaterialTheme.typography.headlineSmall)
                OutlinedButton(onClick = onBack) { Text("Retour") }
            }
            Spacer(Modifier.height(12.dp))
            if (loading) {
                Box(Modifier.fillMaxWidth(), contentAlignment = androidx.compose.ui.Alignment.Center) {
                    CircularProgressIndicator()
                }
            } else if (error != null) {
                Text(error!!, color = MaterialTheme.colorScheme.error)
            } else if (vehicles.isEmpty()) {
                Text("Aucun véhicule ou équipement trouvé.", style = MaterialTheme.typography.bodyMedium)
            } else {
                LazyColumn(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    items(vehicles) { vehicle ->
                        Card(modifier = Modifier.fillMaxWidth()) {
                            Column(modifier = Modifier.padding(12.dp)) {
                                Text(vehicle.name, style = MaterialTheme.typography.titleMedium)
                                Text(vehicle.vehicleType, style = MaterialTheme.typography.bodySmall)
                                if (!vehicle.registration.isNullOrBlank()) {
                                    Text("Immatriculation : ${vehicle.registration}", style = MaterialTheme.typography.bodySmall)
                                }
                                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                                    Text("Kilométrage : ${vehicle.mileage}", style = MaterialTheme.typography.bodySmall)
                                    OutlinedButton(onClick = { selectedVehicle = vehicle }) { Text("Maintenance") }
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}
