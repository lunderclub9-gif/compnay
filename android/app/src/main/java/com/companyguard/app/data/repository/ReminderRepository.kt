package com.companyguard.app.data.repository

import com.companyguard.app.data.local.OutboxDao
import com.companyguard.app.data.local.OutboxEntity
import com.companyguard.app.data.local.ReminderDao
import com.companyguard.app.data.local.ReminderEntity
import com.companyguard.app.data.security.Uuid7
import com.google.gson.Gson
import kotlinx.coroutines.flow.Flow
import java.time.Instant

/**
 * Local-first reminder store. Every write lands in Room first and then in the outbox, so the
 * screen works with no network. The sync engine drains the outbox later.
 */
class ReminderRepository(
    private val dao: ReminderDao,
    private val outboxDao: OutboxDao
) {
    private val gson = Gson()

    fun reminders(): Flow<List<ReminderEntity>> = dao.getAll()

    suspend fun create(title: String, dueAtUtc: String): Result<String> {
        val trimmed = title.trim()
        if (trimmed.isEmpty()) return Result.failure(Exception("Le titre du rappel est obligatoire."))
        if (dueAtUtc.isBlank()) return Result.failure(Exception("La date du rappel est obligatoire."))

        val id = Uuid7.generate()
        val now = Instant.now().toString()
        val entity = ReminderEntity(
            id = id,
            title = trimmed,
            description = null,
            dueAtUtc = dueAtUtc,
            priority = 0,
            completed = false,
            revision = 0
        )
        dao.insert(entity)
        enqueue(id, "create", 0, payloadFor(entity), now)
        return Result.success(id)
    }

    suspend fun complete(id: String): Result<Unit> {
        val current = dao.getAllOnce().firstOrNull { it.id == id }
            ?: return Result.failure(Exception("Rappel introuvable."))
        val updated = current.copy(completed = true)
        dao.insert(updated)
        enqueue(id, "update", current.revision, payloadFor(updated), Instant.now().toString())
        return Result.success(Unit)
    }

    suspend fun delete(id: String): Result<Unit> {
        val current = dao.getAllOnce().firstOrNull { it.id == id }
            ?: return Result.failure(Exception("Rappel introuvable."))
        dao.deleteById(id)
        enqueue(id, "delete", current.revision, null, Instant.now().toString())
        return Result.success(Unit)
    }

    fun payloadFor(entity: ReminderEntity): String = gson.toJson(
        mapOf(
            "title" to entity.title,
            "description" to entity.description,
            "dueAtUtc" to entity.dueAtUtc,
            "priority" to entity.priority,
            "completed" to entity.completed
        )
    )

    private suspend fun enqueue(entityId: String, operation: String, baseRevision: Long, payloadJson: String?, now: String) {
        outboxDao.insert(
            OutboxEntity(
                id = Uuid7.generate(),
                entityType = "reminder",
                entityId = entityId,
                operation = operation,
                payloadJson = payloadJson,
                baseRevision = baseRevision,
                idempotencyKey = Uuid7.generate(),
                createdAtUtc = now
            )
        )
    }
}
