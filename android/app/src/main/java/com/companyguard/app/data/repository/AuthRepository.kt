package com.companyguard.app.data.repository

import android.content.Context
import androidx.security.crypto.EncryptedSharedPreferences
import androidx.security.crypto.MasterKey
import com.companyguard.app.data.api.ApiService
import com.companyguard.app.data.api.LoginRequest
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow

class AuthRepository(private val context: Context, private val api: ApiService) {
    private val masterKey: MasterKey by lazy {
        MasterKey.Builder(context).setKeyScheme(MasterKey.KeyScheme.AES256_GCM).build()
    }

    private val prefs: android.content.SharedPreferences by lazy {
        EncryptedSharedPreferences.create(
            context,
            "auth_secure",
            masterKey,
            EncryptedSharedPreferences.PrefKeyEncryptionScheme.AES256_SIV,
            EncryptedSharedPreferences.PrefValueEncryptionScheme.AES256_GCM
        )
    }

    private val _token = MutableStateFlow(prefs.getString("token", null))
    val token: StateFlow<String?> = _token

    val isLoggedIn: Boolean get() = _token.value != null

    suspend fun login(userName: String, password: String): Result<String> {
        return try {
            val response = api.login(LoginRequest(userName, password))
            if (response.isSuccessful) {
                val body = response.body()
                if (body != null) {
                    prefs.edit().putString("token", body.accessToken).putString("userId", body.userId).apply()
                    _token.value = body.accessToken
                    Result.success(body.accessToken)
                } else Result.failure(Exception("Empty response"))
            } else Result.failure(Exception("Login failed: ${response.code()}"))
        } catch (e: Exception) {
            Result.failure(e)
        }
    }

    fun logout() {
        prefs.edit().clear().apply()
        _token.value = null
    }

    fun authHeader(): String? = _token.value?.let { "Bearer $it" }
}