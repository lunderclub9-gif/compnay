package com.companyguard.app.data.local

import java.io.File

/**
 * Tells a plain SQLite database from an encrypted one by its file header.
 *
 * A plain database starts with "SQLite format 3\0". A SQLCipher database does not, because the
 * whole file is encrypted, including the header.
 */
object SqliteFileHeader {
    private val PLAINTEXT = "SQLite format 3\u0000".toByteArray(Charsets.US_ASCII)

    fun isPlaintext(header: ByteArray): Boolean =
        header.size >= PLAINTEXT.size &&
            header.copyOfRange(0, PLAINTEXT.size).contentEquals(PLAINTEXT)

    fun isPlaintext(file: File): Boolean {
        if (!file.isFile || file.length() < PLAINTEXT.size) return false
        return isPlaintext(readHeader(file))
    }

    private fun readHeader(file: File): ByteArray {
        val header = ByteArray(PLAINTEXT.size)
        var read = 0
        file.inputStream().use { stream ->
            while (read < header.size) {
                val count = stream.read(header, read, header.size - read)
                if (count < 0) break
                read += count
            }
        }
        return if (read == header.size) header else header.copyOf(read)
    }
}
