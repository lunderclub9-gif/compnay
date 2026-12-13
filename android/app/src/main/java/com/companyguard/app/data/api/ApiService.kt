package com.companyguard.app.data.api

import retrofit2.Response
import retrofit2.http.Body
import retrofit2.http.GET
import retrofit2.http.Header
import retrofit2.http.POST
import retrofit2.http.Path
import retrofit2.http.Query

interface ApiService {
    @GET("api/v1/health")
    suspend fun health(): Response<Map<String, Any>>

    @POST("api/v1/auth/login")
    suspend fun login(@Body request: LoginRequest): Response<LoginResponse>

    @POST("api/v1/auth/refresh")
    suspend fun refresh(@Body request: RefreshRequest): Response<RefreshResponse>

    @POST("api/v1/auth/logout")
    suspend fun logout(@Body request: LogoutRequest): Response<Unit>

    @GET("api/v1/reminders")
    suspend fun reminders(@Header("Authorization") authorization: String): Response<List<ReminderDto>>

    @POST("api/v1/reminders")
    suspend fun createReminder(
        @Header("Authorization") authorization: String,
        @Body request: ReminderCreateRequest
    ): Response<ReminderDto>

    @GET("api/v1/calendar")
    suspend fun calendar(@Header("Authorization") authorization: String, @Query("from") from: String, @Query("to") to: String): Response<List<CalendarOccurrenceDto>>

    @GET("api/v1/tasks")
    suspend fun tasks(@Header("Authorization") authorization: String): Response<List<TaskDto>>

    @POST("api/v1/tasks")
    suspend fun createTask(@Header("Authorization") authorization: String, @Body request: TaskCreateRequest): Response<TaskDto>

    @GET("api/v1/contracts")
    suspend fun contracts(@Header("Authorization") authorization: String): Response<List<ContractDto>>

    @POST("api/v1/contracts")
    suspend fun createContract(@Header("Authorization") authorization: String, @Body request: ContractCreateRequest): Response<ContractDto>

    @GET("api/v1/documents")
    suspend fun documents(@Header("Authorization") authorization: String): Response<List<DocumentDto>>

    @POST("api/v1/documents")
    suspend fun createDocument(@Header("Authorization") authorization: String, @Body request: DocumentCreateRequest): Response<DocumentDto>

    @GET("api/v1/documents/{id}/versions")
    suspend fun documentVersions(@Header("Authorization") authorization: String, @Path("id") documentId: String): Response<List<DocumentVersionDto>>

    @GET("api/v1/assets")
    suspend fun assets(@Header("Authorization") authorization: String): Response<List<AssetDto>>

    @POST("api/v1/assets")
    suspend fun createAsset(@Header("Authorization") authorization: String, @Body request: AssetCreateRequest): Response<AssetDto>

    @GET("api/v1/assets/{id}/maintenance")
    suspend fun maintenance(@Header("Authorization") authorization: String, @Path("id") assetId: String): Response<List<MaintenanceDto>>

    @POST("api/v1/assets/{id}/maintenance")
    suspend fun createMaintenance(@Header("Authorization") authorization: String, @Path("id") assetId: String, @Body request: MaintenanceCreateRequest): Response<MaintenanceDto>

    @GET("api/v1/sync/pull")
    suspend fun pull(
        @Header("Authorization") authorization: String,
        @Query("since") since: Long,
        @Query("deviceId") deviceId: String?
    ): Response<SyncPullResponse>

    @POST("api/v1/sync/push")
    suspend fun push(
        @Header("Authorization") authorization: String,
        @Query("deviceId") deviceId: String?,
        @Body request: SyncPushRequest
    ): Response<SyncPushResponse>
}
