package com.companyguard.app.data.security

import java.security.GeneralSecurityException
import java.security.SecureRandom
import javax.crypto.Cipher
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

/** The stored data cannot be decrypted: the key is absent, or the file was altered. */
class DecryptionFailedException(message: String, cause: Throwable? = null) : Exception(message, cause)

/**
 * Authenticated encryption for files written by the app.
 *
 * Layout: "CGF1" | 12-byte IV | ciphertext with a 128-bit GCM tag. A wrong key or a modified
 * byte makes [open] fail instead of returning wrong data. Pure JVM code: the same routine runs
 * on the device with an Android Keystore key and in the unit tests with a test key.
 */
object AesGcmBox {
    private val MAGIC = "CGF1".toByteArray(Charsets.US_ASCII)
    private const val IV_BYTES = 12
    private const val TAG_BITS = 128
    private const val TAG_BYTES = TAG_BITS / 8
    private const val TRANSFORMATION = "AES/GCM/NoPadding"

    private fun headerSize(): Int = MAGIC.size + IV_BYTES

    fun seal(key: SecretKey, plaintext: ByteArray, random: SecureRandom = SecureRandom()): ByteArray {
        val iv = ByteArray(IV_BYTES)
        random.nextBytes(iv)
        val cipher = Cipher.getInstance(TRANSFORMATION)
        cipher.init(Cipher.ENCRYPT_MODE, key, GCMParameterSpec(TAG_BITS, iv))
        return MAGIC + iv + cipher.doFinal(plaintext)
    }

    fun open(key: SecretKey, payload: ByteArray): ByteArray {
        if (payload.size < headerSize() + TAG_BYTES) {
            throw DecryptionFailedException("Fichier chiffré incomplet.")
        }
        if (!payload.copyOfRange(0, MAGIC.size).contentEquals(MAGIC)) {
            throw DecryptionFailedException("Format de fichier chiffré inconnu.")
        }
        val iv = payload.copyOfRange(MAGIC.size, headerSize())
        val body = payload.copyOfRange(headerSize(), payload.size)
        return try {
            val cipher = Cipher.getInstance(TRANSFORMATION)
            cipher.init(Cipher.DECRYPT_MODE, key, GCMParameterSpec(TAG_BITS, iv))
            cipher.doFinal(body)
        } catch (e: GeneralSecurityException) {
            throw DecryptionFailedException("Déchiffrement impossible : clé absente ou fichier altéré.", e)
        }
    }
}
