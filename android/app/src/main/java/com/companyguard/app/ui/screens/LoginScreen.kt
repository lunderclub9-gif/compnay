package com.companyguard.app.ui.screens

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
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
    val serverAddress by viewModel.serverAddress.collectAsState()
    val serverPin by viewModel.serverPin.collectAsState()
    val error by viewModel.error.collectAsState()
    val info by viewModel.info.collectAsState()
    val loading by viewModel.loading.collectAsState()

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(24.dp),
        verticalArrangement = Arrangement.Center,
        horizontalAlignment = Alignment.CenterHorizontally
    ) {
        Text("COMPANY GUARD", style = MaterialTheme.typography.headlineMedium)
        Spacer(Modifier.height(16.dp))

        Text("Connexion au serveur", style = MaterialTheme.typography.titleSmall)
        OutlinedTextField(
            value = serverAddress,
            onValueChange = viewModel::setServerAddress,
            label = { Text("Adresse du serveur (https://...)") },
            singleLine = true,
            modifier = Modifier.fillMaxWidth()
        )
        Spacer(Modifier.height(8.dp))
        OutlinedTextField(
            value = serverPin,
            onValueChange = viewModel::setServerPin,
            label = { Text("Empreinte du certificat (optionnel)") },
            supportingText = { Text("64 caractères hexadécimaux, fournis par l'application Windows.") },
            singleLine = true,
            modifier = Modifier.fillMaxWidth()
        )
        Spacer(Modifier.height(8.dp))
        OutlinedButton(onClick = viewModel::testConnection, enabled = !loading) {
            Text("Tester la connexion")
        }
        if (info != null) {
            Spacer(Modifier.height(8.dp))
            Text(info!!, style = MaterialTheme.typography.bodySmall)
        }

        Spacer(Modifier.height(20.dp))
        Text("Identifiants", style = MaterialTheme.typography.titleSmall)
        OutlinedTextField(
            value = userName,
            onValueChange = viewModel::setUserName,
            label = { Text("Identifiant") },
            singleLine = true,
            modifier = Modifier.fillMaxWidth()
        )
        Spacer(Modifier.height(12.dp))
        OutlinedTextField(
            value = password,
            onValueChange = viewModel::setPassword,
            label = { Text("Mot de passe") },
            visualTransformation = PasswordVisualTransformation(),
            singleLine = true,
            modifier = Modifier.fillMaxWidth()
        )
        Spacer(Modifier.height(12.dp))
        if (error != null) Text(error!!, color = MaterialTheme.colorScheme.error)
        Spacer(Modifier.height(12.dp))
        Button(onClick = { viewModel.login(onSuccess) }, enabled = !loading) {
            Text(if (loading) "Connexion..." else "Se connecter")
        }
    }
}
