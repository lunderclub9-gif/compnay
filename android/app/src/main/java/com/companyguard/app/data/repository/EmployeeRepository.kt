package com.companyguard.app.data.repository

import com.companyguard.app.data.api.ApiService
import com.companyguard.app.data.api.EmployeeDto
import com.companyguard.app.data.api.EmployeeCreateRequest
import com.companyguard.app.data.api.EmployeeUpdateRequest
import com.companyguard.app.data.local.OutboxDao

class EmployeeRepository(
    private val auth: AuthRepository,
    private val apiProvider: () -> ApiService?,
    private val outbox: OutboxDao
) {
    suspend fun list(): Result<List<EmployeeDto>> {
        val api = apiProvider() ?: return Result.failure(AuthNetworkException("Serveur non configuré."))
        val response = auth.authorized { api.employees(it) }.getOrNull()
        return if (response != null && response.isSuccessful && response.body() != null) {
            Result.success(response.body()!!)
        } else {
            Result.failure(AuthNetworkException("Impossible de charger les employés."))
        }
    }

    suspend fun search(q: String): Result<List<EmployeeDto>> {
        val api = apiProvider() ?: return Result.failure(AuthNetworkException("Serveur non configuré."))
        val response = auth.authorized { api.searchEmployees(it, q) }.getOrNull()
        return if (response != null && response.isSuccessful && response.body() != null) {
            Result.success(response.body()!!)
        } else {
            Result.failure(AuthNetworkException("Impossible de rechercher les employés."))
        }
    }

    suspend fun create(userId: String, firstName: String, lastName: String, email: String, jobTitle: String?, department: String?): Result<String> {
        if (userId.isBlank()) return Result.failure(IllegalArgumentException("Utilisateur obligatoire."))
        if (firstName.isBlank()) return Result.failure(IllegalArgumentException("Prénom obligatoire."))
        if (lastName.isBlank()) return Result.failure(IllegalArgumentException("Nom obligatoire."))
        if (email.isBlank()) return Result.failure(IllegalArgumentException("Email obligatoire."))

        val request = EmployeeCreateRequest(userId.trim(), firstName.trim(), lastName.trim(), email.trim(), jobTitle?.trim(), department?.trim())
        val api = apiProvider() ?: return Result.failure(AuthNetworkException("Serveur non configuré."))
        val response = auth.authorized { api.createEmployee(it, request) }.getOrNull()
        return if (response != null && response.isSuccessful && response.body() != null) {
            Result.success(response.body()!!.id)
        } else {
            Result.failure(AuthNetworkException("Impossible de créer l'employé."))
        }
    }

    suspend fun update(id: String, request: EmployeeUpdateRequest): Result<EmployeeDto> {
        val api = apiProvider() ?: return Result.failure(AuthNetworkException("Serveur non configuré."))
        val response = auth.authorized { api.updateEmployee(it, id, request) }.getOrNull()
        return if (response != null && response.isSuccessful && response.body() != null) {
            Result.success(response.body()!!)
        } else {
            Result.failure(AuthNetworkException("Impossible de mettre à jour l'employé."))
        }
    }

    suspend fun deactivate(id: String): Result<Unit> {
        val api = apiProvider() ?: return Result.failure(AuthNetworkException("Serveur non configuré."))
        val response = auth.authorized { api.deactivateEmployee(it, id) }.getOrNull()
        return if (response != null && response.isSuccessful) {
            Result.success(Unit)
        } else {
            Result.failure(AuthNetworkException("Impossible de désactiver l'employé."))
        }
    }

    suspend fun reactivate(id: String): Result<Unit> {
        val api = apiProvider() ?: return Result.failure(AuthNetworkException("Serveur non configuré."))
        val response = auth.authorized { api.reactivateEmployee(it, id) }.getOrNull()
        return if (response != null && response.isSuccessful) {
            Result.success(Unit)
        } else {
            Result.failure(AuthNetworkException("Impossible de réactiver l'employé."))
        }
    }

    suspend fun delete(id: String): Result<Unit> {
        val api = apiProvider() ?: return Result.failure(AuthNetworkException("Serveur non configuré."))
        val response = auth.authorized { api.deleteEmployee(it, id) }.getOrNull()
        return if (response != null && response.isSuccessful) {
            Result.success(Unit)
        } else {
            Result.failure(AuthNetworkException("Impossible de supprimer l'employé."))
        }
    }
}
