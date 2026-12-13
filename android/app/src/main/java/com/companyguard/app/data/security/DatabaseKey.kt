package com.companyguard.app.data.security

import android.content.Context
import androidx.security.crypto.EncryptedSharedPreferences
import androidx.security.crypto.MasterKey
import java.security.SecureRandom

/**
 * Owns the passphrase of the encrypted local database.
 *
 * The passphrase is 32 random bytes written as 64 hexadecimal characters. It is kept only in
 * Keystore-backed EncryptedSharedPreferences, so the database file cannot be decrypted without
 * the Android Keystore key of this device. Every other copy (backup, extracted file) stays
 * unreadable.
 */
class DatabaseKeyStore(context: Context) {
    private val masterKey: MasterKey by lazy {
        MasterKey.Builder(context).setKeyScheme(MasterKey.KeyScheme.AES256_GCM).build()
    }

    private val prefs: android.content.SharedPreferences by lazy {
        EncryptedSharedPreferences.create(
            context,
            "companyguard_database_key",
            masterKey,
            EncryptedSharedPreferences.PrefKeyEncryptionScheme.AES256_SIV,
            EncryptedSharedPreferences.PrefValueEncryptionScheme.AES256_GCM
        )
    }

    /** Returns the stored passphrase, and creates a new random one on first use. */
    fun passphrase(): String {
        prefs.getString(KEY_PASSPHRASE, null)?.let { if (DatabasePassphrase.isValid(it)) return it }
        val fresh = DatabasePassphrase.generate()
        prefs.edit().putString(KEY_PASSPHRASE, fresh).apply()
        return fresh
    }

    /** Removes the passphrase. Only used when the owner wipes the local data. */
    fun clear() {
        prefs.edit().remove(KEY_PASSPHRASE).apply()
    }

    private companion object {
        const val KEY_PASSPHRASE = "database_passphrase"
    }
}

/**
 * Hexadecimal encoding of the database passphrase. Pure JVM code, so the format is unit tested
 * without a device.
 */
object DatabasePassphrase {
    const val BYTES = 32
    const val HEX_LENGTH = BYTES * 2

    private const val HEX = "0123456789abcdef"

    fun generate(random: SecureRandom = SecureRandom()): String {
        val bytes = ByteArray(BYTES)
        random.nextBytes(bytes)
        return encode(bytes)
    }

    fun encode(bytes: ByteArray): String {
        val text = StringBuilder(bytes.size * 2)
        for (byte in bytes) {
            val value = byte.toInt() and 0xFF
            text.append(HEX[value shr 4]).append(HEX[value and 0x0F])
        }
        return text.toString()
    }

    fun decode(hex: String): ByteArray {
        require(hex.length % 2 == 0) { "Longueur hexadécimale invalide." }
        val bytes = ByteArray(hex.length / 2)
        for (index in bytes.indices) {
            val high = Character.digit(hex[index * 2], 16)
            val low = Character.digit(hex[index * 2 + 1], 16)
            require(high >= 0 && low >= 0) { "Caractère hexadécimal invalide." }
            bytes[index] = ((high shl 4) or low).toByte()
        }
        return bytes
    }

    fun isValid(hex: String?): Boolean =
        hex != null && hex.length == HEX_LENGTH && hex.all { it in '0'..'9' || it in 'a'..'f' }
}
