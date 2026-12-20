package com.companyguard.app.data.api

import com.google.gson.annotations.SerializedName

data class LoginRequest(
    val userName: String,
    val password: String
)

data class LoginResponse(
    @SerializedName("accessToken") val accessToken: String,
    @SerializedName("refreshToken") val refreshToken: String,
    @SerializedName("userId") val userId: String,
    @SerializedName("userName") val userName: String,
    @SerializedName("displayName") val displayName: String,
    @SerializedName("role") val role: String,
    @SerializedName("deviceId") val deviceId: String? = null
)

data class RefreshRequest(val refreshToken: String)

data class RefreshResponse(
    @SerializedName("accessToken") val accessToken: String,
    @SerializedName("refreshToken") val refreshToken: String
)

data class LogoutRequest(val refreshToken: String)

data class ReminderDto(
    val id: String,
    val title: String,
    val description: String?,
    val category: String?,
    val priority: Int,
    val dueAtUtc: String,
    val recurrenceRule: String?,
    val assignedUserId: String?,
    val completedAtUtc: String?
)

data class ReminderCreateRequest(
    val title: String,
    val description: String?,
    val category: String?,
    val priority: Int,
    val dueAtUtc: String,
    val recurrenceRule: String?,
    val assignedUserId: String?
)

data class CalendarOccurrenceDto(val id: String, val reminderId: String, val dueAtUtc: String, val completedAtUtc: String?, val snoozedUntilUtc: String?)
data class TaskDto(val id: String, val userId: String, val title: String, val description: String?, val assigneeUserId: String?, val dueAtUtc: String?, val priority: Int, val status: String, val completedAtUtc: String?, val createdAtUtc: String, val updatedAtUtc: String, val revision: Long = 0)
data class TaskCreateRequest(val title: String, val description: String?, val assigneeUserId: String?, val dueAtUtc: String?, val priority: Int)
data class ContractDto(val id: String, val userId: String, val reference: String, val title: String, val parties: String?, val contactInfo: String?, val startDateUtc: String?, val endDateUtc: String?, val status: String, val createdAtUtc: String, val updatedAtUtc: String, val revision: Long = 0)
data class ContractCreateRequest(val reference: String, val title: String, val parties: String?, val contactInfo: String?, val startDateUtc: String?, val endDateUtc: String?, val status: Int?)
data class DocumentDto(val id: String, val userId: String, val title: String, val description: String?, val mimeType: String?, val tags: String?, val currentVersionId: String?, val createdAtUtc: String, val updatedAtUtc: String, val isArchived: Boolean, val isTrashed: Boolean, val revision: Long = 0)
data class DocumentCreateRequest(val title: String, val description: String?, val mimeType: String?, val tags: String?)
data class DocumentVersionDto(val id: String, val documentId: String, val versionNumber: Int, val blobId: String, val keyVersion: Int, val sizeBytes: Long, val sha256: String, val mimeType: String?, val createdAtUtc: String)
data class AssetDto(val id: String, val userId: String, val name: String, val description: String?, val assetType: String, val identifier: String?, val purchaseDateUtc: String?, val registrationInfo: String?, val responsibleUserId: String?, val status: String, val createdAtUtc: String, val updatedAtUtc: String, val revision: Long = 0)
data class AssetCreateRequest(val name: String, val description: String?, val assetType: String, val identifier: String?, val purchaseDateUtc: String?, val registrationInfo: String?, val responsibleUserId: String?)
data class MaintenanceDto(val id: String, val assetId: String, val performedAtUtc: String, val description: String, val performedByUserId: String?, val nextDueUtc: String?)
data class MaintenanceCreateRequest(val performedAtUtc: String, val description: String, val performedByUserId: String?, val nextDueUtc: String?)
data class MaintenanceReminderResponse(val created: Int, val reminderIds: List<String>)

data class VehicleDto(
    val id: String,
    val userId: String,
    val name: String,
    val description: String?,
    val vehicleType: String,
    val registration: String?,
    val insurancePolicy: String?,
    val insuranceExpiryUtc: String?,
    val technicalInspectionExpiryUtc: String?,
    val mileage: Long,
    val identifier: String?,
    val responsibleUserId: String?,
    val status: String,
    val createdAtUtc: String,
    val updatedAtUtc: String,
    val revision: Long = 0
)

data class VehicleCreateRequest(
    val userId: String,
    val name: String,
    val description: String?,
    val vehicleType: String,
    val registration: String?,
    val insurancePolicy: String?,
    val insuranceExpiryUtc: String?,
    val technicalInspectionExpiryUtc: String?,
    val mileage: Long,
    val identifier: String?,
    val responsibleUserId: String?
)

data class VehicleUpdateRequest(
    val name: String,
    val description: String?,
    val vehicleType: String,
    val registration: String?,
    val insurancePolicy: String?,
    val insuranceExpiryUtc: String?,
    val technicalInspectionExpiryUtc: String?,
    val mileage: Long,
    val identifier: String?,
    val responsibleUserId: String?,
    val status: String
)

data class EmployeeDto(
    val id: String,
    val userId: String,
    val firstName: String,
    val lastName: String,
    val email: String,
    val jobTitle: String?,
    val department: String?,
    val isActive: Boolean,
    val createdAtUtc: String,
    val updatedAtUtc: String,
    val revision: Long = 0
)

data class EmployeeCreateRequest(
    val userId: String,
    val firstName: String,
    val lastName: String,
    val email: String,
    val jobTitle: String?,
    val department: String?
)

data class EmployeeUpdateRequest(
    val firstName: String,
    val lastName: String,
    val email: String,
    val jobTitle: String?,
    val department: String?,
    val isActive: Boolean
)

// ---------- Sync (baseline V1.0) ----------

data class SyncPullResponse(
    val since: Long,
    val nextSeq: Long,
    val changes: List<SyncChangeDto>
)

data class SyncChangeDto(
    val entityType: String,
    val entityId: String,
    val operation: String,
    val changeSeq: Long,
    val payloadJson: String?,
    val revision: Long = 0
)

data class SyncPushRequest(
    val operations: List<SyncPushOperation>
)

data class SyncPushOperation(
    val entityType: String,
    val entityId: String,
    val operation: String,
    val payloadJson: String?,
    val baseRevision: Long,
    val idempotencyKey: String
)

data class SyncPushResponse(
    val results: List<SyncPushResult>
)

data class SyncPushResult(
    val entityId: String,
    val accepted: Boolean,
    val revision: Long?,
    val changeSeq: Long?,
    val conflictPayloadJson: String?,
    val error: String?
)
