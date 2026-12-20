package com.companyguard.app.ui.screens

import androidx.compose.foundation.layout.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import com.companyguard.app.data.repository.PairingOnboardingRepository
import kotlinx.coroutines.launch

@Composable
fun PairingScreen(
    repository: PairingOnboardingRepository,
    onSuccess: () -> Unit,
    onBack: () -> Unit
) {
    var code by remember { mutableStateOf("") }
    var loading by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    val scope = rememberCoroutineScope()

    Column(
        modifier = Modifier
            .fillMaxSize()
            .padding(24.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.Center
    ) {
        Text(
            "Connexion du téléphone",
            style = MaterialTheme.typography.headlineSmall
        )
        Spacer(Modifier.height(16.dp))
        OutlinedTextField(
            value = code,
            onValueChange = { code = it },
            label = { Text("Clé de connexion") },
            singleLine = true,
            modifier = Modifier.fillMaxWidth()
        )
        if (error != null) {
            Spacer(Modifier.height(12.dp))
            Text(
                error!!,
                color = MaterialTheme.colorScheme.error,
                style = MaterialTheme.typography.bodySmall
            )
        }
        Spacer(Modifier.height(16.dp))
        Button(
            onClick = {
                loading = true
                error = null
                scope.launch {
                    try {
                        val result = repository.redeemKey(code)
                        result
                            .onSuccess { redeem ->
                                repository.persistCredentials(
                                    userId = redeem.accountUserId ?: "",
                                    accessToken = redeem.accessToken ?: "",
                                    refreshToken = redeem.refreshToken ?: "",
                                    deviceId = redeem.deviceId
                                )
                                onSuccess()
                            }
                            .onFailure {
                                error = it.localizedMessage ?: "Échec de la connexion."
                            }
                    } catch (e: Exception) {
                        error = e.localizedMessage ?: "Échec de la connexion."
                    }
                    loading = false
                }
            },
            modifier = Modifier.fillMaxWidth(),
            enabled = !loading && code.isNotBlank()
        ) {
            Text(if (loading) "Connexion..." else "Connecter mon téléphone")
        }
    }
}
