package com.companyguard.app.data.repository

import com.companyguard.app.data.api.ApiService
import com.companyguard.app.data.api.AssetDto
import com.companyguard.app.data.api.CalendarOccurrenceDto
import com.companyguard.app.data.api.ContractDto
import com.companyguard.app.data.api.DocumentDto
import com.companyguard.app.data.api.TaskDto
import java.time.Instant
import java.time.temporal.ChronoUnit

/** Real server-backed V1 queries. No mock or placeholder data is returned. */
class V1RecordsRepository(
    private val auth: AuthRepository,
    private val apiProvider: () -> ApiService?
) {
    suspend fun tasks(): Result<List<TaskDto>> = call { it.tasks(authHeader()) }
    suspend fun contracts(): Result<List<ContractDto>> = call { it.contracts(authHeader()) }
    suspend fun documents(): Result<List<DocumentDto>> = call { it.documents(authHeader()) }
    suspend fun assets(): Result<List<AssetDto>> = call { it.assets(authHeader()) }

    suspend fun calendar(): Result<List<CalendarOccurrenceDto>> {
        val from = Instant.now().minus(30, ChronoUnit.DAYS).toString()
        val to = Instant.now().plus(365, ChronoUnit.DAYS).toString()
        return call { it.calendar(authHeader(), from, to) }
    }

    private suspend fun authHeader(): String {
        val token = auth.token.value ?: throw AuthException("Non authentifié.")
        return "Bearer $token"
    }

    private suspend fun <T> call(block: suspend (ApiService) -> retrofit2.Response<List<T>>): Result<List<T>> {
        val api = apiProvider() ?: return Result.failure(AuthException("Adresse du serveur non configurée."))
        val result = auth.authorized { block(api) }
        if (result.isFailure) return Result.failure(result.exceptionOrNull()!!)
        val response = result.getOrThrow()
        if (!response.isSuccessful) return Result.failure(Exception("Le serveur a refusé la demande (${response.code()})."))
        return response.body()?.let { Result.success(it) }
            ?: Result.failure(Exception("Réponse serveur vide."))
    }
}
