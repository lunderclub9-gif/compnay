package com.companyguard.app.ui.screens

import androidx.compose.foundation.layout.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.unit.dp
import com.companyguard.app.ui.viewmodel.LoginViewModel

@Composable
fun LoginScreen(viewModel: LoginViewModel, onSuccess: () -> Unit) {
    val userName by viewModel.userName.collectAsState()
    val password by viewModel.password.collectAsState()
    val error by viewModel.error.collectAsState()
    val loading by viewModel.loading.collectAsState()

    Column(
        modifier = Modifier.fillMaxSize().padding(24.dp),
        verticalArrangement = Arrangement.Center,
        horizontalAlignment = Alignment.CenterHorizontally
    ) {
        Text("COMPANY GUARD", style = MaterialTheme.typography.headlineMedium)
        Spacer(Modifier.height(24.dp))
        OutlinedTextField(value = userName, onValueChange = viewModel::setUserName, label = { Text("Identifiant") })
        Spacer(Modifier.height(12.dp))
        OutlinedTextField(value = password, onValueChange = viewModel::setPassword, label = { Text("Mot de passe") }, visualTransformation = PasswordVisualTransformation())
        Spacer(Modifier.height(12.dp))
        if (error != null) Text(error!!, color = MaterialTheme.colorScheme.error)
        Spacer(Modifier.height(12.dp))
        Button(onClick = { viewModel.login(onSuccess) }, enabled = !loading) {
            Text(if (loading) "Connexion..." else "Se connecter")
        }
    }
}