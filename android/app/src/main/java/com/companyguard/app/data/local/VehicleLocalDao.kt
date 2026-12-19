package com.companyguard.app.data.local

import androidx.room.Dao
import androidx.room.Insert
import androidx.room.OnConflictStrategy
import androidx.room.Query

@Dao
interface VehicleLocalDao {
    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsertAll(vehicles: List<VehicleLocalEntity>)

    @Query("SELECT COUNT(*) FROM vehicle_unique")
    suspend fun uniqueVehicleCount(): Int

    @Query("DELETE FROM vehicle_unique")
    suspend fun deleteAllUnique()

    @Insert(onConflict = OnConflictStrategy.IGNORE)
    suspend fun insertUnique(vehicle: VehicleLocalUniqueEntity)

    @Query("DELETE FROM vehicle_local")
    suspend fun deleteAllLocal()
}

data class VehicleLocalEntity(
    val entityType: String,
    val id: String,
    val title: String,
    val summary: String,
    val payloadJson: String,
    val revision: Long,
    val updatedAtUtc: String,
    val deleted: Boolean
)

data class VehicleLocalUniqueEntity(
    val id: String,
    val userId: String,
    val name: String,
    val vehicleType: String,
    val registration: String?,
    val mileage: Long,
    val updatedAtUtc: String
)
