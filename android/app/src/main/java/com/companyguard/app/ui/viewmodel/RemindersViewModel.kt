package com.companyguard.app.ui.viewmodel

import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import com.companyguard.app.ServiceLocator
import com.companyguard.app.data.local.ReminderEntity
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

class RemindersViewModel : ViewModel() {
    private val repo = ServiceLocator.reminderRepository

    val reminders: StateFlow<List<ReminderEntity>> = repo.reminders()
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5000), emptyList())

    private val _error = MutableStateFlow<String?>(null)
    val error: StateFlow<String?> = _error

    fun refresh() {
        viewModelScope.launch {
            repo.refresh().onFailure { _error.value = it.message }
        }
    }

    fun add(title: String, dueAtUtc: String) {
        viewModelScope.launch {
            repo.create(title, dueAtUtc).onFailure { _error.value = it.message }
        }
    }
}