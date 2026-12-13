package com.companyguard.app.data.repository

import com.companyguard.app.data.api.ApiService
import com.companyguard.app.data.api.AssetDto
import com.companyguard.app.data.api.CalendarOccurrenceDto
import com.companyguard.app.data.api.ContractDto
import com.companyguard.app.data.api.DocumentDto
import com.companyguard.app.data.api.TaskDto
import com.companyguard.app.data.local.V1RecordDao
import com.companyguard.app.data.local.V1RecordEntity
import com.google.gson.Gson
import java.time.Instant
import java.time.temporal.ChronoUnit

/** Server-backed V1 queries with an encrypted Room projection for offline reads. */
class V1RecordsRepository(
    private val auth: AuthRepository,
    private val apiProvider: () -> ApiService?,
    private val local: V1RecordDao
) {
    private val gson = Gson()

    suspend fun tasks(): Result<List<TaskDto>> = cached("task", { it.tasks(authHeader()) }) { gson.fromJson(it, TaskDto::class.java) }
    suspend fun contracts(): Result<List<ContractDto>> = cached("contract", { it.contracts(authHeader()) }) { gson.fromJson(it, ContractDto::class.java) }
    suspend fun documents(): Result<List<DocumentDto>> = cached("document", { it.documents(authHeader()) }) { gson.fromJson(it, DocumentDto::class.java) }
    suspend fun assets(): Result<List<AssetDto>> = cached("asset", { it.assets(authHeader()) }) { gson.fromJson(it, AssetDto::class.java) }

    suspend fun calendar(): Result<List<CalendarOccurrenceDto>> {
        val from = Instant.now().minus(30, ChronoUnit.DAYS).toString()
        val to = Instant.now().plus(365, ChronoUnit.DAYS).toString()
        return cached("calendar", { it.calendar(authHeader(), from, to) }) { gson.fromJson(it, CalendarOccurrenceDto::class.java) }
    }

    private suspend fun authHeader(): String {
        val token = auth.token.value ?: throw AuthException("Non authentifié.")
        return "Bearer $token"
    }

    private suspend fun <T> cached(
        type: String,
        request: suspend (ApiService) -> retrofit2.Response<List<T>>,
        decode: (String) -> T
    ): Result<List<T>> {
        val api = apiProvider()
        if (api != null) {
            val result = auth.authorized { request(api) }
            if (result.isSuccess) {
                val response = result.getOrThrow()
                if (response.isSuccessful && response.body() != null) {
                    val values = response.body()!!
                    local.clearType(type)
                    local.upsertAll(values.map { value ->
                        V1RecordEntity(type, idOf(value), titleOf(value), summaryOf(value), gson.toJson(value), revisionOf(value), Instant.now().toString())
                    })
                    return Result.success(values)
                }
            }
        }

        val cached = local.list(type).mapNotNull { row -> runCatching { decode(row.payloadJson) }.getOrNull() }
        return if (cached.isNotEmpty()) Result.success(cached)
        else Result.failure(AuthNetworkException("Aucune donnée locale disponible et serveur injoignable."))
    }

    private fun <T> idOf(value: T): String = when (value) {
        is TaskDto -> value.id
        is ContractDto -> value.id
        is DocumentDto -> value.id
        is AssetDto -> value.id
        is CalendarOccurrenceDto -> value.id
        else -> error("Type V1 non supporté")
    }

    private fun <T> titleOf(value: T): String = when (value) {
        is TaskDto -> value.title
        is ContractDto -> value.title
        is DocumentDto -> value.title
        is AssetDto -> value.name
        is CalendarOccurrenceDto -> value.reminderId
        else -> ""
    }

    private fun <T> summaryOf(value: T): String? = when (value) {
        is TaskDto -> value.description
        is ContractDto -> value.reference
        is DocumentDto -> value.description
        is AssetDto -> value.assetType
        is CalendarOccurrenceDto -> value.dueAtUtc
        else -> null
    }

    private fun <T> revisionOf(value: T): Long = when (value) {
        is TaskDto -> value.revision
        is ContractDto -> value.revision
        is DocumentDto -> value.revision
        is AssetDto -> value.revision
        else -> 0
    }
}
