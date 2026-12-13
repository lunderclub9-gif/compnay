package com.companyguard.app.ui.screens

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.*
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import com.companyguard.app.data.local.ReminderEntity
import com.companyguard.app.ui.viewmodel.RemindersViewModel

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun RemindersScreen(viewModel: RemindersViewModel, onBack: () -> Unit) {
    val reminders by viewModel.reminders.collectAsState()
    val error by viewModel.error.collectAsState()
    var showDialog by remember { mutableStateOf(false) }
    var title by remember { mutableStateOf("") }

    LaunchedEffect(Unit) { viewModel.refresh() }

    Scaffold(
        topBar = {
            TopAppBar(title = { Text("Rappels") }, navigationIcon = { TextButton(onClick = onBack) { Text("Retour") } })
        },
        floatingActionButton = {
            FloatingActionButton(onClick = { showDialog = true }) { Text("+") }
        }
    ) { padding ->
        Column(modifier = Modifier.padding(padding).fillMaxSize()) {
            if (error != null) Text(error!!, color = MaterialTheme.colorScheme.error, modifier = Modifier.padding(16.dp))
            LazyColumn(modifier = Modifier.fillMaxSize()) {
                items(reminders.size) { index ->
                    val item = reminders[index]
                    ReminderRow(item)
                }
            }
        }
    }

    if (showDialog) {
        AlertDialog(
            onDismissRequest = { showDialog = false },
            title = { Text("Nouveau rappel") },
            text = {
                OutlinedTextField(value = title, onValueChange = { title = it }, label = { Text("Titre") })
            },
            confirmButton = {
                TextButton(onClick = {
                    if (title.isNotBlank()) {
                        viewModel.add(title, java.time.OffsetDateTime.now().toString())
                        title = ""
                        showDialog = false
                    }
                }) { Text("Créer") }
            },
            dismissButton = { TextButton(onClick = { showDialog = false }) { Text("Annuler") } }
        )
    }
}

@Composable
private fun ReminderRow(item: ReminderEntity) {
    Card(modifier = Modifier.fillMaxWidth().padding(8.dp)) {
        Column(modifier = Modifier.padding(12.dp)) {
            Text(item.title, style = MaterialTheme.typography.titleMedium)
            Text(item.dueAtUtc, style = MaterialTheme.typography.bodySmall)
            if (item.completed) Text("Terminé", style = MaterialTheme.typography.bodySmall)
        }
    }
}