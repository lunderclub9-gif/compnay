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
    @SerializedName("role") val role: String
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