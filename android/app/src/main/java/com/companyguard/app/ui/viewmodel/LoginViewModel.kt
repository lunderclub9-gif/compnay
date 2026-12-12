package com.companyguard.app.ui.viewmodel

import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import com.companyguard.app.ServiceLocator
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.launch

class LoginViewModel : ViewModel() {
    private val auth = ServiceLocator.authRepository

    private val _userName = MutableStateFlow("")
    val userName: StateFlow<String> = _userName
    private val _password = MutableStateFlow("")
    val password: StateFlow<String> = _password
    private val _error = MutableStateFlow<String?>(null)
    val error: StateFlow<String?> = _error
    private val _loading = MutableStateFlow(false)
    val loading: StateFlow<Boolean> = _loading

    fun setUserName(v: String) { _userName.value = v }
    fun setPassword(v: String) { _password.value = v }

    fun login(onSuccess: () -> Unit) {
        viewModelScope.launch {
            _loading.value = true
            _error.value = null
            val result = auth.login(_userName.value, _password.value)
            _loading.value = false
            result.onSuccess { onSuccess() }
                .onFailure { _error.value = it.message ?: "Échec de la connexion" }
        }
    }
}