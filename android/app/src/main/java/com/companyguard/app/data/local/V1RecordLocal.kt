package com.companyguard.app.data.local

import androidx.room.Dao
import androidx.room.Entity
import androidx.room.Insert
import androidx.room.OnConflictStrategy
import androidx.room.Query

@Entity(tableName = "v1_record", primaryKeys = ["entityType", "id"])
data class V1RecordEntity(
    val entityType: String,
    val id: String,
    val title: String,
    val summary: String?,
    val payloadJson: String,
    val revision: Long,
    val updatedAtUtc: String,
    val deleted: Boolean = false
)

@Dao
interface V1RecordDao {
    @Query("SELECT * FROM v1_record WHERE entityType = :entityType AND deleted = 0 ORDER BY updatedAtUtc DESC")
    suspend fun list(entityType: String): List<V1RecordEntity>

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsertAll(items: List<V1RecordEntity>)

    @Query("DELETE FROM v1_record WHERE entityType = :entityType")
    suspend fun clearType(entityType: String)

    @Query("DELETE FROM v1_record WHERE entityType = :entityType AND id = :id")
    suspend fun delete(entityType: String, id: String)

    @Query("SELECT * FROM v1_record WHERE entityType = :entityType AND id = :id LIMIT 1")
    suspend fun get(entityType: String, id: String): V1RecordEntity?
}
