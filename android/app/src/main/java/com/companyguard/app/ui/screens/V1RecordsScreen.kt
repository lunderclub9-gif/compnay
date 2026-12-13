package com.companyguard.app.ui.screens

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.TextButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import com.companyguard.app.data.api.AssetDto
import com.companyguard.app.data.api.CalendarOccurrenceDto
import com.companyguard.app.data.api.ContractDto
import com.companyguard.app.data.api.DocumentDto
import com.companyguard.app.data.api.TaskDto
import com.companyguard.app.data.repository.V1RecordsRepository
import kotlinx.coroutines.launch

private enum class RecordTab(val label: String) { TASKS("Tâches"), CALENDAR("Calendrier"), CONTRACTS("Contrats"), DOCUMENTS("Documents"), ASSETS("Véhicules / équipements") }

@Composable
fun V1RecordsScreen(repository: V1RecordsRepository, onBack: () -> Unit) {
    var selected by remember { mutableStateOf(RecordTab.TASKS) }
    var loading by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    var tasks by remember { mutableStateOf<List<TaskDto>>(emptyList()) }
    var calendar by remember { mutableStateOf<List<CalendarOccurrenceDto>>(emptyList()) }
    var contracts by remember { mutableStateOf<List<ContractDto>>(emptyList()) }
    var documents by remember { mutableStateOf<List<DocumentDto>>(emptyList()) }
    var assets by remember { mutableStateOf<List<AssetDto>>(emptyList()) }
    var showCreate by remember { mutableStateOf(false) }
    var draftTitle by remember { mutableStateOf("") }
    var draftDetails by remember { mutableStateOf("") }
    var draftExtra by remember { mutableStateOf("") }
    val scope = rememberCoroutineScope()

    suspend fun reload() {
        loading = true
        error = null
        val result = when (selected) {
            RecordTab.TASKS -> repository.tasks().also { if (it.isSuccess) tasks = it.getOrThrow() }
            RecordTab.CALENDAR -> repository.calendar().also { if (it.isSuccess) calendar = it.getOrThrow() }
            RecordTab.CONTRACTS -> repository.contracts().also { if (it.isSuccess) contracts = it.getOrThrow() }
            RecordTab.DOCUMENTS -> repository.documents().also { if (it.isSuccess) documents = it.getOrThrow() }
            RecordTab.ASSETS -> repository.assets().also { if (it.isSuccess) assets = it.getOrThrow() }
        }
        if (result.isFailure) error = result.exceptionOrNull()?.message ?: "Chargement impossible."
        loading = false
    }

    LaunchedEffect(selected) { reload() }

    Column(Modifier.fillMaxSize().padding(16.dp)) {
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
            Text("Données V1", style = MaterialTheme.typography.headlineSmall)
            OutlinedButton(onClick = onBack) { Text("Retour") }
        }
        Spacer(Modifier.height(12.dp))
        if (selected != RecordTab.CALENDAR) {
            Button(onClick = {
                draftTitle = ""
                draftDetails = ""
                draftExtra = ""
                showCreate = true
            }) { Text("Nouveau") }
        }
        LazyColumn(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            item {
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    RecordTab.values().forEach { tab ->
                        OutlinedButton(onClick = { selected = tab }) { Text(tab.label) }
                    }
                }
            }
            item { Spacer(Modifier.height(8.dp)) }
            if (loading) item { CircularProgressIndicator() }
            error?.let { message -> item { Text(message, color = MaterialTheme.colorScheme.error) } }
            when (selected) {
                RecordTab.TASKS -> items(tasks) { Text("${it.title} — ${it.status}", modifier = Modifier.padding(8.dp)) }
                RecordTab.CALENDAR -> items(calendar) { Text("${it.reminderId} — ${it.dueAtUtc}", modifier = Modifier.padding(8.dp)) }
                RecordTab.CONTRACTS -> items(contracts) { Text("${it.reference} — ${it.title} (${it.status})", modifier = Modifier.padding(8.dp)) }
                RecordTab.DOCUMENTS -> items(documents) { Text("${it.title}${it.mimeType?.let { type -> " — $type" } ?: ""}", modifier = Modifier.padding(8.dp)) }
                RecordTab.ASSETS -> items(assets) { Text("${it.name} — ${it.assetType} (${it.status})", modifier = Modifier.padding(8.dp)) }
            }
            item {
                Spacer(Modifier.height(8.dp))
                Button(onClick = { scope.launch { reload() } }) { Text("Actualiser") }
            }
        }
    }

    if (showCreate) {
        val detailsLabel = when (selected) {
            RecordTab.TASKS -> "Description (facultatif)"
            RecordTab.CONTRACTS -> "Référence du contrat"
            RecordTab.DOCUMENTS -> "Description (facultatif)"
            RecordTab.ASSETS -> "Type (véhicule, machine...)"
            RecordTab.CALENDAR -> ""
        }
        AlertDialog(
            onDismissRequest = { showCreate = false },
            title = { Text("Créer un enregistrement") },
            text = {
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    OutlinedTextField(value = draftTitle, onValueChange = { draftTitle = it }, label = {
                        Text(if (selected == RecordTab.ASSETS) "Nom" else "Titre")
                    }, singleLine = true)
                    OutlinedTextField(value = draftDetails, onValueChange = { draftDetails = it }, label = { Text(detailsLabel) }, singleLine = true)
                    if (selected == RecordTab.TASKS) {
                        OutlinedTextField(value = draftExtra, onValueChange = { draftExtra = it }, label = { Text("Échéance ISO (facultatif)") }, singleLine = true)
                    } else if (selected == RecordTab.ASSETS) {
                        OutlinedTextField(value = draftExtra, onValueChange = { draftExtra = it }, label = { Text("Immatriculation / identifiant (facultatif)") }, singleLine = true)
                    }
                }
            },
            confirmButton = {
                TextButton(onClick = {
                    scope.launch {
                        val result = when (selected) {
                            RecordTab.TASKS -> repository.createTask(draftTitle, draftDetails, draftExtra, 0)
                            RecordTab.CONTRACTS -> repository.createContract(draftDetails, draftTitle, null, null, null)
                            RecordTab.DOCUMENTS -> repository.createDocument(draftTitle, draftDetails, null, null)
                            RecordTab.ASSETS -> repository.createAsset(draftTitle, null, draftDetails, draftExtra)
                            RecordTab.CALENDAR -> Result.failure(IllegalStateException("Utilisez les rappels pour créer un événement."))
                        }
                        if (result.isSuccess) {
                            showCreate = false
                            error = null
                            reload()
                        } else {
                            error = result.exceptionOrNull()?.message ?: "Création impossible."
                        }
                    }
                }) { Text("Enregistrer hors ligne") }
            },
            dismissButton = { TextButton(onClick = { showCreate = false }) { Text("Annuler") } }
        )
    }
}
