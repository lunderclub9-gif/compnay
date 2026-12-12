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
