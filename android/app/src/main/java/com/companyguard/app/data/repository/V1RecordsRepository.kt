package com.companyguard.app.data.repository

import com.companyguard.app.data.api.ApiService
import com.companyguard.app.data.api.AssetDto
import com.companyguard.app.data.api.CalendarOccurrenceDto
import com.companyguard.app.data.api.ContractDto
import com.companyguard.app.data.api.DocumentDto
import com.companyguard.app.data.api.TaskDto
import com.companyguard.app.data.local.V1RecordDao
import com.companyguard.app.data.local.V1RecordEntity
import com.companyguard.app.data.local.OutboxDao
import com.companyguard.app.data.local.OutboxEntity
import com.companyguard.app.data.security.Uuid7
import com.google.gson.Gson
import java.time.Instant
import java.time.temporal.ChronoUnit

/** Server-backed V1 queries with an encrypted Room projection for offline reads. */
class V1RecordsRepository(
    private val auth: AuthRepository,
    private val apiProvider: () -> ApiService?,
    private val local: V1RecordDao,
    private val outbox: OutboxDao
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

    /**
     * Local-first creation for records that can be synchronized by the Windows service.
     * The encrypted Room projection and durable outbox are written before any network attempt.
     */
    suspend fun createTask(title: String, description: String?, dueAtUtc: String?, priority: Int): Result<String> =
        createLocal("task", title, description, mapOf(
            "title" to title.trim(), "description" to description?.trim()?.ifBlank { null },
            "assigneeUserId" to null, "dueAtUtc" to dueAtUtc?.ifBlank { null },
            "priority" to priority.coerceIn(0, 2), "status" to "todo"
        ))

    suspend fun createContract(reference: String, title: String, parties: String?, startDateUtc: String?, endDateUtc: String?): Result<String> {
        if (reference.isBlank()) return Result.failure(IllegalArgumentException("La référence du contrat est obligatoire."))
        return createLocal("contract", title, reference, mapOf(
            "reference" to reference.trim(), "title" to title.trim(),
            "parties" to parties?.trim()?.ifBlank { null }, "contactInfo" to null,
            "startDateUtc" to startDateUtc?.ifBlank { null }, "endDateUtc" to endDateUtc?.ifBlank { null },
            "status" to "draft"
        ))
    }

    suspend fun createDocument(title: String, description: String?, mimeType: String?, tags: String?): Result<String> =
        createLocal("document", title, description, mapOf(
            "title" to title.trim(), "description" to description?.trim()?.ifBlank { null },
            "mimeType" to mimeType?.trim()?.ifBlank { null }, "tags" to tags?.trim()?.ifBlank { null },
            "trashed" to false
        ))

    suspend fun createAsset(name: String, description: String?, assetType: String, identifier: String?): Result<String> {
        if (assetType.isBlank()) return Result.failure(IllegalArgumentException("Le type de bien est obligatoire."))
        return createLocal("asset", name, assetType, mapOf(
            "name" to name.trim(), "description" to description?.trim()?.ifBlank { null },
            "assetType" to assetType.trim(), "identifier" to identifier?.trim()?.ifBlank { null },
            "purchaseDateUtc" to null, "registrationInfo" to null, "responsibleUserId" to null,
            "status" to "active"
        ))
    }

    suspend fun deleteLocal(type: String, id: String): Result<Unit> {
        val normalized = type.lowercase()
        val current = local.get(normalized, id)
            ?: return Result.failure(IllegalStateException("Enregistrement introuvable."))
        return runCatching {
            val now = Instant.now().toString()
            val pending = outbox.firstForEntity(normalized, id)
            outbox.deleteForEntity(normalized, id)
            if (pending?.operation != "create") {
                outbox.insert(OutboxEntity(
                    id = Uuid7.generate(), entityType = normalized, entityId = id, operation = "delete",
                    payloadJson = null, baseRevision = current.revision, idempotencyKey = Uuid7.generate(),
                    createdAtUtc = now
                ))
            }
            local.delete(normalized, id)
        }
    }

    suspend fun completeTask(task: TaskDto): Result<Unit> {
        if (task.status.equals("done", ignoreCase = true)) return Result.success(Unit)
        return runCatching {
            val now = Instant.now().toString()
            val payload = mapOf(
                "title" to task.title, "description" to task.description,
                "assigneeUserId" to task.assigneeUserId, "dueAtUtc" to task.dueAtUtc,
                "priority" to task.priority, "status" to "done"
            )
            val json = gson.toJson(payload)
            val pending = outbox.firstForEntity("task", task.id)
            outbox.deleteForEntity("task", task.id)
            outbox.insert(OutboxEntity(
                id = Uuid7.generate(), entityType = "task", entityId = task.id,
                operation = if (pending?.operation == "create") "create" else "update",
                payloadJson = json, baseRevision = pending?.baseRevision ?: task.revision,
                idempotencyKey = Uuid7.generate(), createdAtUtc = now
            ))
            local.upsertAll(listOf(V1RecordEntity(
                "task", task.id, task.title, task.description, json, task.revision, now
            )))
        }
    }

    private suspend fun createLocal(type: String, title: String, summary: String?, payload: Map<String, Any?>): Result<String> {
        val trimmed = title.trim()
        if (trimmed.isEmpty()) return Result.failure(IllegalArgumentException("Le titre est obligatoire."))
        return runCatching {
            val id = Uuid7.generate()
            val now = Instant.now().toString()
            val json = gson.toJson(payload)
            local.upsertAll(listOf(V1RecordEntity(type, id, trimmed, summary, json, 0, now)))
            outbox.insert(OutboxEntity(
                id = Uuid7.generate(), entityType = type, entityId = id, operation = "create",
                payloadJson = json, baseRevision = 0, idempotencyKey = Uuid7.generate(), createdAtUtc = now
            ))
            id
        }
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
                    local.upsertAll(values.map { value ->
                        V1RecordEntity(type, idOf(value), titleOf(value), summaryOf(value), gson.toJson(value), revisionOf(value), Instant.now().toString())
                    })
                    val serverIds = values.map { idOf(it) }.toSet()
                    val pendingIds = outbox.pendingEntityIds(type).toSet() - serverIds
                    val pendingLocal = local.list(type)
                        .filter { it.id in pendingIds }
                        .mapNotNull { row -> runCatching { decode(row.payloadJson) }.getOrNull() }
                    return Result.success(values + pendingLocal)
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
