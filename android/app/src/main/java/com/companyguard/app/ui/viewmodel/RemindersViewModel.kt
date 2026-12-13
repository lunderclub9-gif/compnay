package com.companyguard.app.ui.viewmodel

import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import com.companyguard.app.ServiceLocator
import com.companyguard.app.data.local.ReminderEntity
import com.companyguard.app.data.repository.SyncOutcome
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

class RemindersViewModel : ViewModel() {
    private val repo = ServiceLocator.reminderRepository
    private val sync = ServiceLocator.syncRepository

    val reminders: StateFlow<List<ReminderEntity>> = repo.reminders()
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5000), emptyList())

    private val _error = MutableStateFlow<String?>(null)
    val error: StateFlow<String?> = _error

    private val _syncing = MutableStateFlow(false)
    val syncing: StateFlow<Boolean> = _syncing

    fun refresh() {
        viewModelScope.launch {
            _syncing.value = true
            when (val outcome = sync.sync()) {
                is SyncOutcome.Success -> _error.value = if (outcome.conflicts > 0) {
                    "${outcome.conflicts} modification(s) n'ont pas été synchronisées (conflit ou opération non prise en charge). Ouvrez le journal des conflits."
                } else null
                is SyncOutcome.Offline -> _error.value = outcome.message
                is SyncOutcome.Failed -> _error.value = outcome.message
                SyncOutcome.NoServer -> _error.value = "Adresse du serveur non configurée."
                SyncOutcome.NotAuthenticated -> _error.value = "Session expirée. Reconnectez-vous."
            }
            _syncing.value = false
        }
    }

    fun add(title: String, dueAtUtc: String) {
        viewModelScope.launch {
            repo.create(title, dueAtUtc)
                .onFailure { _error.value = it.message ?: "Création impossible." }
                .onSuccess {
                    // The reminder is already saved locally; push it when the network allows.
                    _error.value = null
                    refresh()
                }
        }
    }
}
