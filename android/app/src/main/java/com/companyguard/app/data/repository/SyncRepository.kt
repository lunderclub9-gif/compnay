package com.companyguard.app.data.repository

import com.companyguard.app.data.api.ApiService
import com.companyguard.app.data.api.SyncChangeDto
import com.companyguard.app.data.api.SyncPushOperation
import com.companyguard.app.data.api.SyncPushRequest
import com.companyguard.app.data.local.AppDatabase
import com.companyguard.app.data.local.OutboxEntity
import com.companyguard.app.data.local.ReminderEntity
import com.companyguard.app.data.local.SyncConflictEntity
import com.companyguard.app.data.local.SyncStateEntity
import com.companyguard.app.data.security.Uuid7
import com.google.gson.Gson
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import java.time.Instant

/** Result of one synchronisation run, with French messages ready for the UI. */
sealed class SyncOutcome {
    data class Success(val pulled: Int, val pushed: Int, val conflicts: Int) : SyncOutcome()
    data object NoServer : SyncOutcome()
    data object NotAuthenticated : SyncOutcome()
    data class Offline(val message: String) : SyncOutcome()
    data class Failed(val message: String) : SyncOutcome()
}

/**
 * Baseline offline synchronisation.
 *
 * The engine always pulls before it pushes, keeps a pull watermark, drains the durable outbox
 * with idempotency keys, applies tombstones, and never overwrites a local entity that still has
 * a pending outbox entry. A rejected revision is recorded as a conflict; the server state wins
 * locally (no field-level merge in V1.0).
 */
class SyncRepository(
    private val database: AppDatabase,
    private val auth: AuthRepository,
    private val apiProvider: () -> ApiService?
) {
    private val gson = Gson()
    private val mutex = Mutex()

    suspend fun sync(): SyncOutcome = mutex.withLock {
        val api = apiProvider() ?: return@withLock SyncOutcome.NoServer
        if (!auth.isLoggedIn) return@withLock SyncOutcome.NotAuthenticated

        val pulled = when (val result = pull(api)) {
            is PullResult.Ok -> result.count
            is PullResult.Stop -> return@withLock result.outcome
        }

        val push = push(api)
        if (push is PushResult.Stop) return@withLock push.outcome

        database.syncStateDao().put(SyncStateEntity(KEY_LAST_SYNC, Instant.now().toString()))
        SyncOutcome.Success(pulled, (push as PushResult.Ok).pushed, push.conflicts)
    }

    /** Number of local changes still waiting for the server. */
    suspend fun pendingCount(): Int = database.outboxDao().count()

    suspend fun conflicts(): List<SyncConflictEntity> = database.syncConflictDao().all()

    private sealed class PullResult {
        data class Ok(val count: Int) : PullResult()
        data class Stop(val outcome: SyncOutcome) : PullResult()
    }

    private suspend fun pull(api: ApiService): PullResult {
        var since = database.syncStateDao().get(KEY_LAST_PULL_SEQ)?.toLongOrNull() ?: 0L
        var applied = 0
        var pages = 0
        while (pages < 20) {
            pages++
            val call = auth.authorized { header -> api.pull(header, since, auth.deviceId.value) }
            if (call.isFailure) return PullResult.Stop(failureOutcome(call.exceptionOrNull()))
            val response = call.getOrThrow()
            if (response.code() == 403) {
                auth.clearSession("Appareil révoqué par le serveur.")
                return PullResult.Stop(SyncOutcome.Failed("Cet appareil a été révoqué. Reconnexion nécessaire."))
            }
            if (!response.isSuccessful) {
                return PullResult.Stop(SyncOutcome.Failed("Le serveur a refusé la synchronisation (${response.code()})."))
            }
            val body = response.body()
                ?: return PullResult.Stop(SyncOutcome.Failed("Réponse de synchronisation invalide."))

            for (change in body.changes) {
                if (!applyChange(change)) {
                    return PullResult.Stop(
                        SyncOutcome.Failed("Une modification distante est invalide; le curseur n'a pas avancé.")
                    )
                }
                applied++
            }
            database.syncStateDao().put(SyncStateEntity(KEY_LAST_PULL_SEQ, body.nextSeq.toString()))
            since = body.nextSeq
            if (body.changes.size < PULL_PAGE_SIZE) break
        }
        return PullResult.Ok(applied)
    }

    private sealed class PushResult {
        data class Ok(val pushed: Int, val conflicts: Int) : PushResult()
        data class Stop(val outcome: SyncOutcome) : PushResult()
    }

    private suspend fun push(api: ApiService): PushResult {
        val outbox = database.outboxDao()
        val pending = outbox.pending(PUSH_BATCH_SIZE)
        if (pending.isEmpty()) return PushResult.Ok(0, 0)

        // An operation the engine does not understand must not vanish. Move it to the visible
        // conflict/dead-letter store immediately, with a reason.
        var unsupported = 0
        val sendable = pending.filter { item ->
            val reason = OutboxPolicy.rejectionReason(item.entityType, item.operation)
            if (reason == null) {
                true
            } else {
                recordConflict(item, null, reason)
                outbox.delete(item.id)
                unsupported++
                false
            }
        }
        if (sendable.isEmpty()) return PushResult.Ok(0, unsupported)

        val call = auth.authorized { header ->
            api.push(
                header,
                auth.deviceId.value,
                SyncPushRequest(
                    sendable.map {
                        SyncPushOperation(
                            entityType = it.entityType,
                            entityId = it.entityId,
                            operation = it.operation,
                            payloadJson = it.payloadJson,
                            baseRevision = it.baseRevision,
                            idempotencyKey = it.idempotencyKey
                        )
                    }
                )
            )
        }
        if (call.isFailure) return PushResult.Stop(failureOutcome(call.exceptionOrNull()))
        val response = call.getOrThrow()
        if (response.code() == 403) {
            auth.clearSession("Appareil révoqué par le serveur.")
            return PushResult.Stop(SyncOutcome.Failed("Cet appareil a été révoqué. Reconnexion nécessaire."))
        }
        if (!response.isSuccessful) {
            return PushResult.Stop(SyncOutcome.Failed("Le serveur a refusé l'envoi (${response.code()})."))
        }
        val results = response.body()?.results
            ?: return PushResult.Stop(SyncOutcome.Failed("Réponse d'envoi invalide."))

        var pushed = 0
        var conflicts = unsupported
        results.forEachIndexed { index, result ->
            val item = sendable.getOrNull(index) ?: return@forEachIndexed
            when {
                result.accepted -> {
                    updateLocalRevision(item, result.revision ?: item.baseRevision + 1)
                    outbox.delete(item.id)
                    pushed++
                }
                !result.conflictPayloadJson.isNullOrBlank() -> {
                    recordConflict(item, result.conflictPayloadJson, "Conflit de révision : la version du serveur est conservée.")
                    if (item.entityType.equals("reminder", ignoreCase = true)) {
                        applyServerState(item.entityId, result.conflictPayloadJson, result.revision ?: 0)
                    } else {
                        applyV1Record(item.entityType.lowercase(), item.entityId, result.conflictPayloadJson, result.revision ?: 0)
                    }
                    outbox.delete(item.id)
                    conflicts++
                }
                else -> {
                    val attempts = item.attemptCount + 1
                    outbox.markAttempt(item.id, result.error)
                    if (attempts >= MAX_ATTEMPTS) {
                        // Keep the local change visible for the user instead of retrying forever.
                        recordConflict(item, null, result.error ?: "Refus du serveur après $MAX_ATTEMPTS tentatives.")
                        outbox.delete(item.id)
                        conflicts++
                    }
                }
            }
        }
        return PushResult.Ok(pushed, conflicts)
    }

    private suspend fun applyChange(change: SyncChangeDto): Boolean {
        val type = change.entityType.lowercase()
        // A local change that is still pending must not be overwritten by a pull. Preserve both
        // payloads as a visible conflict before advancing the cursor, otherwise a later failed
        // push/dead-letter could make the server version unreachable from the device.
        val pending = database.outboxDao().firstForEntity(type, change.entityId)
        if (pending != null) {
            recordConflict(
                pending,
                change.payloadJson,
                "Modification distante reçue pendant une modification locale hors ligne."
            )
            return true
        }
        if (change.operation.equals("delete", ignoreCase = true)) {
            if (type == "reminder") database.reminderDao().deleteById(change.entityId)
            else database.v1RecordDao().delete(type, change.entityId)
            return true
        }
        if (type == "reminder") return applyServerState(change.entityId, change.payloadJson, change.revision)
        return applyV1Record(type, change.entityId, change.payloadJson, change.revision)
    }

    private suspend fun applyServerState(entityId: String, payloadJson: String?, revision: Long): Boolean {
        val dao = database.reminderDao()
        if (payloadJson.isNullOrBlank()) return false
        val map = runCatching { gson.fromJson(payloadJson, Map::class.java) }.getOrNull() ?: return false
        val title = (map["title"] ?: map["Title"])?.toString() ?: return false
        val due = (map["dueAtUtc"] ?: map["due_at_utc"])?.toString() ?: return false
        val description = (map["description"] ?: map["Description"])?.toString()
        val priority = (map["priority"] ?: map["Priority"])?.toString()?.toDoubleOrNull()?.toInt() ?: 0
        val completed = when (val value = map["completed"]) {
            is Boolean -> value
            else -> map["completed_at_utc"] != null || map["completedAtUtc"] != null
        }
        dao.insert(
            ReminderEntity(
                id = entityId,
                title = title,
                description = description,
                dueAtUtc = due,
                priority = priority,
                completed = completed,
                revision = revision
            )
        )
        return true
    }

    private suspend fun applyV1Record(type: String, entityId: String, payloadJson: String?, revision: Long): Boolean {
        if (type !in setOf("task", "contract", "document", "asset") || payloadJson.isNullOrBlank()) return false
        val map = runCatching { gson.fromJson(payloadJson, Map::class.java) }.getOrNull() ?: return false
        fun value(vararg keys: String): String? = keys.firstNotNullOfOrNull { key -> map[key]?.toString() }
        val title = when (type) {
            "asset" -> value("name", "Name")
            "contract" -> value("title", "Title")
            "document" -> value("title", "Title")
            else -> value("title", "Title")
        }?.takeIf { it.isNotBlank() } ?: return false
        val summary = when (type) {
            "task" -> value("description", "Description")
            "contract" -> value("reference", "Reference")
            "document" -> value("description", "Description")
            "asset" -> value("assetType", "asset_type", "AssetType")
            else -> null
        }
        val now = Instant.now().toString()
        database.v1RecordDao().upsertAll(listOf(
            com.companyguard.app.data.local.V1RecordEntity(type, entityId, title, summary, payloadJson, revision, now)
        ))
        return true
    }

    private suspend fun updateLocalRevision(item: OutboxEntity, revision: Long) {
        if (item.entityType.equals("reminder", ignoreCase = true)) {
            val dao = database.reminderDao()
            val current = dao.getAllOnce().firstOrNull { it.id == item.entityId } ?: return
            dao.insert(current.copy(revision = revision))
            return
        }
        val type = item.entityType.lowercase()
        val current = database.v1RecordDao().get(type, item.entityId) ?: return
        database.v1RecordDao().upsertAll(listOf(current.copy(revision = revision)))
    }

    private suspend fun recordConflict(item: OutboxEntity, serverPayloadJson: String?, reason: String?) {
        database.syncConflictDao().insert(
            SyncConflictEntity(
                id = Uuid7.generate(),
                entityType = item.entityType,
                entityId = item.entityId,
                localPayloadJson = item.payloadJson,
                serverPayloadJson = serverPayloadJson,
                detectedAtUtc = Instant.now().toString(),
                reason = reason
            )
        )
    }

    private fun failureOutcome(error: Throwable?): SyncOutcome = when (error) {
        is AuthNetworkException -> SyncOutcome.Offline(error.message ?: "Serveur injoignable.")
        is AuthException -> SyncOutcome.NotAuthenticated
        null -> SyncOutcome.Failed("Synchronisation impossible.")
        else -> SyncOutcome.Failed("Synchronisation impossible. ${error.message ?: ""}".trim())
    }

    private companion object {
        const val KEY_LAST_PULL_SEQ = "last_pulled_seq"
        const val KEY_LAST_SYNC = "last_sync_utc"
        const val PULL_PAGE_SIZE = 500
        const val PUSH_BATCH_SIZE = 100
        const val MAX_ATTEMPTS = 5
    }
}
