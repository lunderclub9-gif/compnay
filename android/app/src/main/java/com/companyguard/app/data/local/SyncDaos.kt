package com.companyguard.app.data.local

import androidx.room.Dao
import androidx.room.Insert
import androidx.room.OnConflictStrategy
import androidx.room.Query

@Dao
interface OutboxDao {
    @Query("SELECT * FROM outbox ORDER BY createdAtUtc ASC LIMIT :limit")
    suspend fun pending(limit: Int): List<OutboxEntity>

    @Query("SELECT COUNT(*) FROM outbox")
    suspend fun count(): Int

    @Query("SELECT COUNT(*) FROM outbox WHERE entityType = :type AND entityId = :entityId")
    suspend fun countForEntity(type: String, entityId: String): Int

    @Query("SELECT DISTINCT entityId FROM outbox WHERE entityType = :type")
    suspend fun pendingEntityIds(type: String): List<String>

    @Query("SELECT * FROM outbox WHERE entityType = :type AND entityId = :entityId ORDER BY createdAtUtc ASC LIMIT 1")
    suspend fun firstForEntity(type: String, entityId: String): OutboxEntity?

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun insert(item: OutboxEntity)

    @Query("UPDATE outbox SET attemptCount = attemptCount + 1, lastError = :error WHERE id = :id")
    suspend fun markAttempt(id: String, error: String?)

    @Query("DELETE FROM outbox WHERE id = :id")
    suspend fun delete(id: String)

    @Query("DELETE FROM outbox WHERE entityType = :type AND entityId = :entityId")
    suspend fun deleteForEntity(type: String, entityId: String)
}

@Dao
interface SyncStateDao {
    @Query("SELECT value FROM sync_state WHERE key = :key")
    suspend fun get(key: String): String?

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun put(item: SyncStateEntity)
}

@Dao
interface SyncConflictDao {
    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun insert(item: SyncConflictEntity)

    @Query("SELECT * FROM sync_conflict ORDER BY detectedAtUtc DESC")
    suspend fun all(): List<SyncConflictEntity>

    @Query("SELECT COUNT(*) FROM sync_conflict")
    suspend fun count(): Int
}
