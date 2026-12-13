package com.companyguard.app.data.security

import com.companyguard.app.data.local.SqliteFileHeader
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.Test
import java.security.SecureRandom
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey

/**
 * Proves that the data of the outbox, the pending-upload files and the database key is unreadable
 * without the key that protects it.
 *
 * These tests run on a plain JVM with real AES-256-GCM. On a device the same code uses the key
 * held by the Android Keystore.
 */
class AtRestEncryptionTest {

    private fun key(seed: Long): SecretKey {
        val generator = KeyGenerator.getInstance("AES")
        generator.init(256, SecureRandom.getInstance("SHA1PRNG").apply { setSeed(seed) })
        return generator.generateKey()
    }

    private val outboxPayload = """
        {"id":"018f3a1e-7c2b-7c3d-9f10-2b4c6d8e0f12","operation":"create",
         "payloadJson":"{\"title\":\"Dossier confidentiel Martin\",\"description\":\"Contrat 45000 euros\"}"}
    """.trimIndent().toByteArray()

    @Test
    fun `sealed outbox payload hides the business data`() {
        val sealed = AesGcmBox.seal(key(1), outboxPayload)

        assertFalse(String(sealed, Charsets.ISO_8859_1).contains("Dossier confidentiel"))
        assertFalse(String(sealed, Charsets.ISO_8859_1).contains("Martin"))
        assertFalse(String(sealed, Charsets.ISO_8859_1).contains("45000"))
        // The format marker is the only readable part.
        assertTrue(String(sealed, Charsets.US_ASCII).startsWith("CGF1"))
    }

    @Test
    fun `sealed payload opens with the same key`() {
        val secretKey = key(2)
        val sealed = AesGcmBox.seal(secretKey, outboxPayload)

        assertArrayEquals(outboxPayload, AesGcmBox.open(secretKey, sealed))
    }

    @Test
    fun `sealed payload is unreadable with another key`() {
        val sealed = AesGcmBox.seal(key(3), outboxPayload)

        try {
            AesGcmBox.open(key(4), sealed)
            fail("A different key must not decrypt the file")
        } catch (e: DecryptionFailedException) {
            assertFalse(e.message.orEmpty().contains("Martin"))
        }
    }

    @Test
    fun `modified payload is rejected instead of returning wrong data`() {
        val secretKey = key(5)
        val sealed = AesGcmBox.seal(secretKey, outboxPayload)
        sealed[sealed.size - 5] = (sealed[sealed.size - 5].toInt() xor 0x01).toByte()

        try {
            AesGcmBox.open(secretKey, sealed)
            fail("A modified file must be rejected")
        } catch (e: DecryptionFailedException) {
            assertTrue(e.message.orEmpty().contains("altéré"))
        }
    }

    @Test
    fun `truncated payload is rejected`() {
        val secretKey = key(6)
        val sealed = AesGcmBox.seal(secretKey, outboxPayload)

        try {
            AesGcmBox.open(secretKey, sealed.copyOfRange(0, 20))
            fail("A truncated file must be rejected")
        } catch (e: DecryptionFailedException) {
            assertTrue(e.message.orEmpty().contains("incomplet"))
        }
    }

    @Test
    fun `database passphrase is random, 64 hexadecimal characters and decodes to 32 bytes`() {
        val first = DatabasePassphrase.generate()
        val second = DatabasePassphrase.generate()

        assertNotEquals(first, second)
        assertTrue(DatabasePassphrase.isValid(first))
        assertEquals(DatabasePassphrase.HEX_LENGTH, first.length)
        assertEquals(DatabasePassphrase.BYTES, DatabasePassphrase.decode(first).size)
    }

    @Test
    fun `database passphrase rejects weak values`() {
        assertFalse(DatabasePassphrase.isValid(null))
        assertFalse(DatabasePassphrase.isValid(""))
        assertFalse(DatabasePassphrase.isValid("abcd"))
        assertFalse(DatabasePassphrase.isValid("z".repeat(64)))
        // Round trip of a fixed value.
        val bytes = ByteArray(DatabasePassphrase.BYTES) { (it * 7).toByte() }
        assertArrayEquals(bytes, DatabasePassphrase.decode(DatabasePassphrase.encode(bytes)))
    }

    @Test
    fun `database file header tells plain sqlite from encrypted data`() {
        val plain = "SQLite format 3\u0000".toByteArray(Charsets.US_ASCII) + ByteArray(84)

        assertTrue(SqliteFileHeader.isPlaintext(plain))
        assertFalse(SqliteFileHeader.isPlaintext("CGF1".toByteArray(Charsets.US_ASCII)))
        assertFalse(SqliteFileHeader.isPlaintext(ByteArray(0)))
        assertFalse(SqliteFileHeader.isPlaintext(ByteArray(8)))
    }
}
