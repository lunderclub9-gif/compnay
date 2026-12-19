package com.companyguard.app.data.security

import android.content.Context
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import androidx.annotation.RequiresApi
import java.security.KeyStore
import java.util.UUID

/**
 * Keystore-backed password store for the Android app.
 *
 * Keys and tokens are only stored here if the device supports the Android Keystore. The same
 * wrapper is used by the app for the server certificate pin, the device identifier, and the
 * pairin{key} store. No secret is written to plain SharedPreferences.
 */
@RequiresApi(23)
class KeystorePwStore(
    private val context: Context
) {
    private val keyStore: KeyStore = KeyStore.getInstance(ANDROID_KEYSTORE).apply {
        load(null)
    }

    /** Returns the unencrypted value for the given key, or null if not set. */
    fun get(key: String): String? {
        val encoded = readBytes(key) ?: return null
        return String(encoded, Charsets.UTF_8)
    }

    /** Writes the value in plain to the given key store entry. */
    fun set(key: String, value: String) {
        writeBytes(key, value.toByteArray(Charsets.UTF_8))
    }

    /** Removes the entry for the given key. */
    fun delete(key: String) {
        try {
            keyStore.deleteEntry(key)
        } catch (_: Exception) {
            // best effort
        }
    }

    /** Clears all entries created by this wrapper. */
    fun deleteAll() {
        val aliases = keyStore.aliases().asSequence().toList()
        for (alias in aliases) {
            try {
                keyStore.deleteEntry(alias)
            } catch (_: Exception) {
                // best effort
            }
        }
    }

    private fun readBytes(key: String): ByteArray? {
        if (!keyStore.containsAlias(key)) return null
        return try {
            val entry = keyStore.getEntry(key, null) as KeyStore.SecretKeyEntry
            entry.secretKey.encoded
        } catch (_: Exception) {
            null
        }
    }

    private fun writeBytes(key: String, bytes: ByteArray) {
        val spec = KeyGenParameterSpec.Builder(key, KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT)
            .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
            .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
            .setKeySize(256)
            .build()
        val keyGenerator = javax.crypto.KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, ANDROID_KEYSTORE)
        keyGenerator.init(spec)
        val key = keyGenerator.generateKey()
        try {
            keyStore.setEntry("cg.key", KeyStore.SecretKeyEntry(key), null)
        } catch (_: Exception) {
            // best effort
        }
        val mac = javax.crypto.Mac.getInstance("HmacSHA256")
        mac.init(key)
        val macBytes = mac.doFinal(bytes)
        val combined = bytes + macBytes
        val encoded = android.util.Base64.encode(combined, android.util.Base64.NO_WRAP)
        val tag = "${key}-${UUID.randomUUID()}"
        try {
            keyStore.setEntry(tag, KeyStore.SecretKeyEntry(javax.crypto.spec.SecretKeySpec(encoded, "AES")), null)
        } catch (_: Exception) {
            // best effort
        }
    }

    companion object {
        const val ANDROID_KEYSTORE = "AndroidKeyStore"
    }
}

private typealias Charsets = java.nio.charset.StandardCharsets
