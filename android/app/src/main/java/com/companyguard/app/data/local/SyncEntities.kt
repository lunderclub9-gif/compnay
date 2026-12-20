package com.companyguard.app.data.local

import androidx.room.Entity
import androidx.room.Index
import androidx.room.PrimaryKey

/**
 * Pending local change. An operation stays here until the server accepts it or a conflict is
 * recorded, so a phone without network keeps every change made offline.
 */
@Entity(tableName = "outbox", indices = [Index(value = ["idempotencyKey"], unique = true)])
data class OutboxEntity(
    @PrimaryKey val id: String,
    val entityType: String,
    val entityId: String,
    val operation: String,
    val payloadJson: String?,
    val baseRevision: Long,
    val idempotencyKey: String,
    val createdAtUtc: String,
    val attemptCount: Int = 0,
    val lastError: String? = null
)

/** Small key/value store for the pull watermark and last successful sync time. */
@Entity(tableName = "sync_state")
data class SyncStateEntity(
    @PrimaryKey val key: String,
    val value: String
)

/**
 * Recorded conflict. The server state wins locally (no field-level merge in V1.0), and the
 * local payload is kept so the user can see what the other device changed.
 */
@Entity(tableName = "sync_conflict")
data class SyncConflictEntity(
    @PrimaryKey val id: String,
    val entityType: String,
    val entityId: String,
    val localPayloadJson: String?,
    val serverPayloadJson: String?,
    val detectedAtUtc: String,
    val reason: String? = null
)
