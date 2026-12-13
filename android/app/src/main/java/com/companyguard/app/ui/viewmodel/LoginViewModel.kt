package com.companyguard.app.ui.viewmodel

import android.app.Application
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import com.companyguard.app.ServiceLocator
import com.companyguard.app.data.security.ServerEndpoint
import com.companyguard.app.workers.SyncWorker
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.launch

/**
 * Login screen state. The server endpoint is part of the form: a real phone must know the LAN
 * address of the Windows host. The address is validated and stored encrypted before login.
 */
class LoginViewModel(application: Application) : AndroidViewModel(application) {
    private val auth = ServiceLocator.authRepository
    private val settings = ServiceLocator.settings
    private val diagnostics = ServiceLocator.connectionDiagnostics

    private val _userName = MutableStateFlow("")
    val userName: StateFlow<String> = _userName
    private val _password = MutableStateFlow("")
    val password: StateFlow<String> = _password
    private val _serverAddress = MutableStateFlow(settings.serverBaseUrl ?: "")
    val serverAddress: StateFlow<String> = _serverAddress
    private val _serverPin = MutableStateFlow(settings.certificatePin ?: "")
    val serverPin: StateFlow<String> = _serverPin
    private val _error = MutableStateFlow<String?>(null)
    val error: StateFlow<String?> = _error
    private val _info = MutableStateFlow<String?>(null)
    val info: StateFlow<String?> = _info
    private val _loading = MutableStateFlow(false)
    val loading: StateFlow<Boolean> = _loading

    fun setUserName(v: String) { _userName.value = v }
    fun setPassword(v: String) { _password.value = v }
    fun setServerAddress(v: String) { _serverAddress.value = v }
    fun setServerPin(v: String) { _serverPin.value = v }

    private fun persistServer(): Result<Unit> {
        val baseUrl = ServerEndpoint.normalize(_serverAddress.value).getOrElse {
            return Result.failure(it)
        }
        val pin = ServerEndpoint.validatePin(_serverPin.value).getOrElse {
            return Result.failure(it)
        }
        settings.saveServerEndpoint(baseUrl, pin)
        ServiceLocator.invalidateApiClient()
        _serverAddress.value = baseUrl
        return Result.success(Unit)
    }

    fun testConnection() {
        viewModelScope.launch {
            _error.value = null
            _info.value = null
            persistServer()
                .onFailure { _error.value = it.message }
                .onSuccess {
                    _loading.value = true
                    diagnostics.test()
                        .onSuccess { _info.value = it }
                        .onFailure { _error.value = it.message }
                    _loading.value = false
                }
        }
    }

    fun login(onSuccess: () -> Unit) {
        viewModelScope.launch {
            _error.value = null
            _info.value = null
            persistServer()
                .onFailure { _error.value = it.message }
                .onSuccess {
                    _loading.value = true
                    val result = auth.login(_userName.value, _password.value)
                    _loading.value = false
                    result.onSuccess {
                        _password.value = ""
                        SyncWorker.requestSync(getApplication())
                        onSuccess()
                    }.onFailure { _error.value = it.message ?: "Échec de la connexion." }
                }
        }
    }
}
