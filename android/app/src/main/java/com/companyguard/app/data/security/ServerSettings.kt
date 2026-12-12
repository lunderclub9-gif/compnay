package com.companyguard.app.data.security

import android.content.Context
import androidx.security.crypto.EncryptedSharedPreferences
import androidx.security.crypto.MasterKey
import java.net.URI

/** A configuration error that is safe to show to the user (French, no secret values). */
class ServerSettingsException(message: String) : Exception(message)

/**
 * Validates and normalises the base URL of the COMPANY GUARD service.
 *
 * Only HTTPS is accepted: the service always serves TLS, and cleartext is never allowed.
 * Hostnames, LAN IPv4/IPv6 addresses and an optional port are accepted. The result always ends
 * with "/" because Retrofit requires it.
 */
object ServerEndpoint {
    private val pinPattern = Regex("^[0-9a-fA-F]{64}$")

    fun normalize(input: String): Result<String> {
        val trimmed = input.trim()
        if (trimmed.isEmpty()) return Result.failure(ServerSettingsException("Adresse du serveur manquante."))
        if (!trimmed.startsWith("https://", ignoreCase = true)) {
            return Result.failure(ServerSettingsException("L'adresse doit commencer par https:// (connexion chiffrée obligatoire)."))
        }

        val withSlash = if (trimmed.endsWith("/")) trimmed else "$trimmed/"
        val uri = try {
            URI(withSlash)
        } catch (e: Exception) {
            return Result.failure(ServerSettingsException("Adresse du serveur invalide."))
        }

        if (!uri.scheme.equals("https", ignoreCase = true)) {
            return Result.failure(ServerSettingsException("Seule une connexion HTTPS est autorisée."))
        }
        if (!uri.userInfo.isNullOrEmpty()) {
            return Result.failure(ServerSettingsException("L'adresse ne doit pas contenir d'identifiant."))
        }
        if (uri.host.isNullOrBlank()) {
            return Result.failure(ServerSettingsException("Nom ou adresse IP du serveur manquant."))
        }
        if (uri.query != null || uri.fragment != null) {
            return Result.failure(ServerSettingsException("L'adresse ne doit pas contenir de paramètres."))
        }
        if (uri.port != -1 && (uri.port < 1 || uri.port > 65535)) {
            return Result.failure(ServerSettingsException("Port du serveur invalide."))
        }
        return Result.success(withSlash)
    }

    /** Optional SHA-256 certificate pin, exactly 64 hexadecimal characters. */
    fun validatePin(input: String?): Result<String?> {
        val value = input?.trim()?.replace(":", "")?.lowercase()
        if (value.isNullOrEmpty()) return Result.success(null)
        if (!pinPattern.matches(value)) {
            return Result.failure(ServerSettingsException("L'empreinte du certificat doit contenir 64 caractères hexadécimaux."))
        }
        return Result.success(value)
    }
}

/**
 * Encrypted, Keystore-backed storage for the server endpoint and its certificate pin.
 * Values live in their own EncryptedSharedPreferences file and never in plain SharedPreferences.
 */
class SecureSettingsStore(context: Context) {
    private val masterKey: MasterKey by lazy {
        MasterKey.Builder(context).setKeyScheme(MasterKey.KeyScheme.AES256_GCM).build()
    }

    private val prefs by lazy {
        EncryptedSharedPreferences.create(
            context,
            "companyguard_secure_settings",
            masterKey,
            EncryptedSharedPreferences.PrefKeyEncryptionScheme.AES256_SIV,
            EncryptedSharedPreferences.PrefValueEncryptionScheme.AES256_GCM
        )
    }

    val serverBaseUrl: String? get() = prefs.getString(KEY_BASE_URL, null)

    val certificatePin: String? get() = prefs.getString(KEY_PIN, null)

    fun saveServerEndpoint(baseUrl: String, pinSha256: String?) {
        prefs.edit()
            .putString(KEY_BASE_URL, baseUrl)
            .putString(KEY_PIN, pinSha256)
            .apply()
    }

    fun clearServerEndpoint() {
        prefs.edit().remove(KEY_BASE_URL).remove(KEY_PIN).apply()
    }

    private companion object {
        const val KEY_BASE_URL = "server_base_url"
        const val KEY_PIN = "server_certificate_pin"
    }
}
