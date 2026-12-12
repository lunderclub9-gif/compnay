package com.companyguard.app.data.api

import retrofit2.Response
import retrofit2.http.Body
import retrofit2.http.GET
import retrofit2.http.Header
import retrofit2.http.POST

interface ApiService {
    @POST("api/v1/auth/login")
    suspend fun login(@Body request: LoginRequest): Response<LoginResponse>

    @GET("api/v1/reminders")
    suspend fun reminders(@Header("Authorization") authorization: String): Response<List<ReminderDto>>

    @POST("api/v1/reminders")
    suspend fun createReminder(
        @Header("Authorization") authorization: String,
        @Body request: ReminderCreateRequest
    ): Response<ReminderDto>
}