package com.companyguard.app.data.security

import java.security.SecureRandom

/**
 * RFC 9562 UUIDv7 generator: a 48-bit Unix millisecond timestamp followed by random bits.
 * Used for locally created records so an offline device can mint stable identifiers.
 */
object Uuid7 {
    private val random = SecureRandom()

    fun generate(): String {
        val timestamp = System.currentTimeMillis()
        val bytes = ByteArray(16)
        random.nextBytes(bytes)
        bytes[0] = (timestamp shr 40).toByte()
        bytes[1] = (timestamp shr 32).toByte()
        bytes[2] = (timestamp shr 24).toByte()
        bytes[3] = (timestamp shr 16).toByte()
        bytes[4] = (timestamp shr 8).toByte()
        bytes[5] = timestamp.toByte()
        bytes[6] = ((bytes[6].toInt() and 0x0F) or 0x70).toByte()
        bytes[8] = ((bytes[8].toInt() and 0x3F) or 0x80).toByte()

        val hex = StringBuilder(36)
        for (index in bytes.indices) {
            if (index == 4 || index == 6 || index == 8 || index == 10) hex.append('-')
            hex.append("%02x".format(bytes[index]))
        }
        return hex.toString()
    }
}
