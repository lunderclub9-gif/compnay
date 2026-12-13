package com.companyguard.app.data.repository

import android.content.Context
import androidx.security.crypto.EncryptedSharedPreferences
import androidx.security.crypto.MasterKey
import com.companyguard.app.data.api.ApiService
import com.companyguard.app.data.api.LoginRequest
import com.companyguard.app.data.api.LogoutRequest
import com.companyguard.app.data.api.RefreshRequest
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import retrofit2.Response
import java.io.IOException

/** Authentication error with a message that is safe to display to the user. */
class AuthException(message: String) : Exception(message)

/** Network or server unreachable. The session is kept: the device may be offline. */
class AuthNetworkException(message: String) : Exception(message)

/**
 * Session owner for the Android app.
 *
 * Tokens are stored in Keystore-backed EncryptedSharedPreferences and mirrored in StateFlows.
 * Login updates both access and refresh state (the previous implementation persisted the refresh
 * token but left the in-memory value stale). Refresh rotates the pair under a mutex, a rejected
 * refresh clears the session, and logout clears local state first so it works offline. No token
 * or password is ever logged.
 */
class AuthRepository(
    context: Context,
    private val apiProvider: () -> ApiService?
) {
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

    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val refreshMutex = Mutex()

    private val _token = MutableStateFlow(prefs.getString(KEY_ACCESS, null))
    val token: StateFlow<String?> = _token

    private val _refreshToken = MutableStateFlow(prefs.getString(KEY_REFRESH, null))
    val refreshToken: StateFlow<String?> = _refreshToken

    private val _deviceId = MutableStateFlow(prefs.getString(KEY_DEVICE, null))
    val deviceId: StateFlow<String?> = _deviceId

    private val _userName = MutableStateFlow(prefs.getString(KEY_USER, null))
    val userName: StateFlow<String?> = _userName

    private val _sessionExpired = MutableStateFlow(false)
    val sessionExpired: StateFlow<Boolean> = _sessionExpired

    val isLoggedIn: Boolean get() = _token.value != null

    suspend fun login(userName: String, password: String): Result<String> {
        if (userName.isBlank() || password.isBlank()) {
            return Result.failure(AuthException("Identifiant et mot de passe obligatoires."))
        }
        // A previous offline logout may still have a refresh token awaiting remote revocation.
        // This is best effort and must never block a legitimate new login.
        flushPendingRevocation()
        val api = apiProvider()
            ?: return Result.failure(AuthException("Adresse du serveur non configurée. Saisissez l'adresse du serveur puis réessayez."))
        return try {
            val response = api.login(LoginRequest(userName.trim(), password))
            val body = response.body()
            if (response.isSuccessful && body != null) {
                persistSession(body.accessToken, body.refreshToken, body.deviceId, body.userName)
                Result.success(body.accessToken)
            } else {
                Result.failure(AuthException(loginErrorMessage(response.code())))
            }
        } catch (e: IOException) {
            Result.failure(AuthNetworkException("Serveur injoignable. Vérifiez l'adresse du serveur et votre réseau."))
        } catch (e: Exception) {
            Result.failure(AuthNetworkException("Connexion impossible. Vérifiez le serveur et réessayez."))
        }
    }

    /**
     * Rotates the refresh token. A rejected token clears the session; a network failure keeps it,
     * because the device may simply be offline.
     */
    suspend fun refresh(): Result<String> = refreshMutex.withLock {
        val refreshToken = _refreshToken.value
            ?: return@withLock Result.failure(AuthException("Session expirée. Veuillez vous reconnecter."))
        val api = apiProvider()
            ?: return@withLock Result.failure(AuthException("Adresse du serveur non configurée."))

        try {
            val response = api.refresh(RefreshRequest(refreshToken))
            val body = response.body()
            if (response.isSuccessful && body != null) {
                persistSession(body.accessToken, body.refreshToken, _deviceId.value, _userName.value)
                Result.success(body.accessToken)
            } else if (response.code() == 401 || response.code() == 403) {
                clearSession("Session refusée par le serveur.")
                Result.failure(AuthException("Session expirée. Veuillez vous reconnecter."))
            } else {
                Result.failure(AuthException("Le serveur a refusé le renouvellement de session (${response.code()})."))
            }
        } catch (e: IOException) {
            Result.failure(AuthNetworkException("Serveur injoignable. La session reste ouverte hors ligne."))
        } catch (e: Exception) {
            Result.failure(AuthNetworkException("Renouvellement de session impossible hors ligne."))
        }
    }

    /**
     * Runs one authenticated call and retries it once after a successful refresh when the server
     * answers 401. The session is cleared only when the refresh is definitively rejected.
     */
    suspend fun <T> authorized(block: suspend (String) -> Response<T>): Result<Response<T>> {
        val token = _token.value
            ?: return Result.failure(AuthException("Non authentifié."))

        val first = try {
            block(bearer(token))
        } catch (e: IOException) {
            return Result.failure(AuthNetworkException("Serveur injoignable. La synchronisation reprendra plus tard."))
        } catch (e: Exception) {
            return Result.failure(AuthNetworkException("Communication avec le serveur impossible."))
        }
        if (first.code() != 401) return Result.success(first)

        val refreshed = refresh()
        if (refreshed.isFailure) {
            return Result.failure(refreshed.exceptionOrNull() ?: AuthException("Session expirée."))
        }
        return try {
            val retried = block(bearer(refreshed.getOrThrow()))
            if (retried.code() == 401) {
                clearSession("Session refusée par le serveur.")
                Result.failure(AuthException("Session expirée. Veuillez vous reconnecter."))
            } else {
                Result.success(retried)
            }
        } catch (e: IOException) {
            Result.failure(AuthNetworkException("Serveur injoignable. La synchronisation reprendra plus tard."))
        } catch (e: Exception) {
            Result.failure(AuthNetworkException("Communication avec le serveur impossible."))
        }
    }

    /**
     * Local logout is immediate and works offline. The remote revocation is best effort and is
     * sent from a structured application scope, never from GlobalScope.
     */
    fun logout() {
        val refreshToken = _refreshToken.value
        val api = runCatching { apiProvider() }.getOrNull()
        if (!refreshToken.isNullOrBlank()) {
            // Keep only the encrypted refresh token needed for server-side revocation. Local
            // access, refresh, device and user session state is still cleared immediately.
            prefs.edit().putString(KEY_PENDING_REVOKE, refreshToken).apply()
        }
        clearSession("Déconnexion locale.")
        if (api != null) {
            scope.launch {
                flushPendingRevocation(api)
            }
        }
    }

    /**
     * Retries a logout revocation saved during an offline logout. The token remains encrypted and
     * is removed only after a successful or already-idempotent server response.
     */
    suspend fun flushPendingRevocation(): Boolean {
        val api = runCatching { apiProvider() }.getOrNull() ?: return false
        return flushPendingRevocation(api)
    }

    /** Clears every local session value and flags the UI so it can return to the login screen. */
    fun clearSession(reason: String) {
        prefs.edit().remove(KEY_ACCESS).remove(KEY_REFRESH).remove(KEY_DEVICE).remove(KEY_USER).apply()
        _token.value = null
        _refreshToken.value = null
        _deviceId.value = null
        _userName.value = null
        _sessionExpired.value = true
    }

    private fun persistSession(accessToken: String, refreshToken: String, deviceId: String?, userName: String?) {
        prefs.edit()
            .putString(KEY_ACCESS, accessToken)
            .putString(KEY_REFRESH, refreshToken)
            .putString(KEY_DEVICE, deviceId)
            .putString(KEY_USER, userName)
            .apply()
        _token.value = accessToken
        _refreshToken.value = refreshToken
        _deviceId.value = deviceId
        _userName.value = userName
        _sessionExpired.value = false
    }

    private suspend fun flushPendingRevocation(api: ApiService): Boolean {
        val pending = prefs.getString(KEY_PENDING_REVOKE, null) ?: return true
        return try {
            val response = api.logout(LogoutRequest(pending))
            if (response.isSuccessful) {
                prefs.edit().remove(KEY_PENDING_REVOKE).apply()
                true
            } else {
                false
            }
        } catch (_: IOException) {
            false
        } catch (_: Exception) {
            false
        }
    }

    private fun bearer(token: String) = "Bearer $token"

    private fun loginErrorMessage(code: Int): String = when (code) {
        400 -> "Identifiant et mot de passe obligatoires."
        401 -> "Identifiant ou mot de passe incorrect."
        423 -> "Compte verrouillé. Contactez votre administrateur."
        403 -> "Accès refusé."
        in 500..599 -> "Le serveur rencontre une erreur. Réessayez plus tard."
        else -> "Connexion refusée par le serveur ($code)."
    }

    private companion object {
        const val KEY_ACCESS = "token"
        const val KEY_REFRESH = "refreshToken"
        const val KEY_DEVICE = "deviceId"
        const val KEY_USER = "userName"
        const val KEY_PENDING_REVOKE = "pendingRefreshRevocation"
    }
}
