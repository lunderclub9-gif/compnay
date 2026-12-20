package com.companyguard.app.ui.screens

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Search
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import com.companyguard.app.data.api.EmployeeDto
import com.companyguard.app.data.repository.EmployeeRepository
import kotlinx.coroutines.launch

@Composable
fun EmployeesScreen(repository: EmployeeRepository, onBack: () -> Unit) {
    var query by remember { mutableStateOf("") }
    var employees by remember { mutableStateOf<List<EmployeeDto>>(emptyList()) }
    var loading by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    val scope = rememberCoroutineScope()

    LaunchedEffect(query) {
        loading = true
        error = null
        val result = if (query.isBlank()) repository.list() else repository.search(query)
        result.onSuccess { employees = it }
            .onFailure { error = it.message ?: "Chargement impossible." }
        loading = false
    }

    Column(Modifier.fillMaxSize().padding(16.dp)) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Text("Employés", style = MaterialTheme.typography.headlineSmall)
            OutlinedButton(onClick = onBack) { Text("Retour") }
        }
        Spacer(Modifier.height(12.dp))
        OutlinedTextField(
            value = query,
            onValueChange = { query = it },
            label = { Text("Rechercher") },
            leadingIcon = { Icon(Icons.Default.Search, contentDescription = null) },
            singleLine = true,
            modifier = Modifier.fillMaxWidth()
        )
        Spacer(Modifier.height(12.dp))
        if (loading) {
            Box(Modifier.fillMaxWidth(), contentAlignment = Alignment.Center) {
                CircularProgressIndicator()
            }
        } else if (error != null) {
            Text(error!!, color = MaterialTheme.colorScheme.error)
        } else if (employees.isEmpty()) {
            Text("Aucun employé trouvé.", style = MaterialTheme.typography.bodyMedium)
        } else {
            LazyColumn(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                items(employees) { employee ->
                    Card(modifier = Modifier.fillMaxWidth()) {
                        Column(modifier = Modifier.padding(12.dp)) {
                            Text(employee.firstName + " " + employee.lastName, style = MaterialTheme.typography.titleMedium)
                            Text(employee.email, style = MaterialTheme.typography.bodySmall)
                            if (!employee.jobTitle.isNullOrBlank()) {
                                Text(employee.jobTitle!!, style = MaterialTheme.typography.bodySmall)
                            }
                            Text(
                                if (employee.isActive) "Actif" else "Inactif",
                                style = MaterialTheme.typography.labelSmall,
                                color = if (employee.isActive) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.error
                            )
                        }
                    }
                }
            }
        }
    }
}
