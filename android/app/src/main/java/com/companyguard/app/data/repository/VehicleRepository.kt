package com.companyguard.app.data.repository

import com.companyguard.app.data.api.ApiService
import com.companyguard.app.data.api.MaintenanceDto
import com.companyguard.app.data.api.MaintenanceCreateRequest
import com.companyguard.app.data.api.MaintenanceReminderResponse
import com.companyguard.app.data.api.VehicleCreateRequest
import com.companyguard.app.data.api.VehicleDto
import com.companyguard.app.data.api.VehicleUpdateRequest
import com.companyguard.app.data.local.OutboxDao
import com.companyguard.app.data.local.V1RecordDao
import com.google.gson.Gson
import java.util.UUID

class VehicleRepository(
    private val auth: AuthRepository,
    private val apiProvider: () -> ApiService?,
    private val local: V1RecordDao,
    private val outbox: OutboxDao
) {
    private val gson = Gson()

    suspend fun generateMaintenanceReminders(vehicleId: String): Result<MaintenanceReminderResponse> {
        val api = apiProvider() ?: return Result.failure(AuthNetworkException("Serveur non configuré."))
        val response = auth.authorized { api.generateVehicleMaintenanceReminders(it, vehicleId) }.getOrNull()
        return if (response != null && response.isSuccessful && response.body() != null) {
            Result.success(response.body()!!)
        } else {
            Result.failure(AuthNetworkException("Impossible de générer les rappels de maintenance."))
        }
    }

    suspend fun vehicles(): Result<List<VehicleDto>> {
        val api = apiProvider() ?: return Result.failure(AuthNetworkException("Serveur non configuré."))
        val response = auth.authorized { api.vehicles(it) }.getOrNull()
        return if (response != null && response.isSuccessful && response.body() != null) {
            Result.success(response.body()!!)
        } else {
            Result.failure(AuthNetworkException("Impossible de charger les véhicules."))
        }
    }

    suspend fun localUniqueVehicleCount(): Int = 0

    suspend fun maintenance(vehicleId: String): Result<List<MaintenanceDto>> {
        val api = apiProvider() ?: return Result.failure(AuthNetworkException("Serveur non configuré."))
        val response = auth.authorized { api.vehicleMaintenance(it, vehicleId) }.getOrNull()
        return if (response != null && response.isSuccessful && response.body() != null) {
            Result.success(response.body()!!)
        } else {
            Result.failure(AuthNetworkException("Impossible de charger l'historique de maintenance."))
        }
    }

    suspend fun createVehicle(
        userId: String,
        name: String,
        description: String?,
        vehicleType: String,
        registration: String?,
        insurancePolicy: String?,
        insuranceExpiryUtc: String?,
        technicalInspectionExpiryUtc: String?,
        mileage: Long,
        identifier: String?,
        responsibleUserId: String?
    ): Result<String> {
        if (userId.isBlank()) return Result.failure(IllegalArgumentException("Utilisateur obligatoire."))
        if (name.isBlank()) return Result.failure(IllegalArgumentException("Nom obligatoire."))
        if (vehicleType.isBlank()) return Result.failure(IllegalArgumentException("Type de bien obligatoire."))

        val request = VehicleCreateRequest(
            userId.trim(),
            name.trim(),
            description?.trim()?.ifBlank { null },
            vehicleType.trim(),
            registration?.trim()?.ifBlank { null },
            insurancePolicy?.trim()?.ifBlank { null },
            insuranceExpiryUtc?.ifBlank { null },
            technicalInspectionExpiryUtc?.ifBlank { null },
            mileage,
            identifier?.trim()?.ifBlank { null },
            responsibleUserId?.trim()?.ifBlank { null }
        )
        val api = apiProvider() ?: return Result.failure(AuthNetworkException("Serveur non configuré."))
        val response = auth.authorized { api.createVehicle(it, request) }.getOrNull()
        return if (response != null && response.isSuccessful && response.body() != null) {
            Result.success(response.body()!!.id)
        } else {
            Result.failure(AuthNetworkException("Impossible de créer le véhicule."))
        }
    }

    suspend fun updateVehicle(id: String, request: VehicleUpdateRequest): Result<VehicleDto> {
        val api = apiProvider() ?: return Result.failure(AuthNetworkException("Serveur non configuré."))
        val response = auth.authorized { api.updateVehicle(it, id, request) }.getOrNull()
        return if (response != null && response.isSuccessful && response.body() != null) {
            Result.success(response.body()!!)
        } else {
            Result.failure(AuthNetworkException("Impossible de mettre à jour le véhicule."))
        }
    }

    suspend fun deleteVehicle(id: String): Result<Unit> {
        val api = apiProvider() ?: return Result.failure(AuthNetworkException("Serveur non configuré."))
        val response = auth.authorized { api.deleteVehicle(it, id) }.getOrNull()
        return if (response != null && response.isSuccessful) {
            Result.success(Unit)
        } else {
            Result.failure(AuthNetworkException("Impossible de supprimer le véhicule."))
        }
    }
}
