package com.companyguard.app.data.api

import retrofit2.Response
import retrofit2.http.Body
import retrofit2.http.Header
import retrofit2.http.POST

interface PairingApi {
    @POST("api/v1/pairing/redeem")
    suspend fun redeemPairingKey(
        @Body request: PairingRedeemRequest
    ): Response<PairingRedeemResponse>

    @POST("api/v1/devices/register")
    suspend fun deviceRegister(
        @Header("Authorization") authorization: String,
        @Body request: DeviceRegisterRequest
    ): Response<DeviceRegistrationResponse>
}

data class PairingRedeemRequest(
    val code: String,
    val deviceName: String,
    val platform: String,
    val publicKey: String?
)

data class PairingRedeemResponse(
    val deviceId: String,
    val accessToken: String,
    val refreshToken: String,
    val accessTokenExpiresAtUtc: String,
    val refreshTokenExpiresAtUtc: String
)

data class DeviceRegisterRequest(
    val pairingKey: String,
    val deviceName: String
)

data class DeviceRegistrationResponse(
    val deviceId: String
)
