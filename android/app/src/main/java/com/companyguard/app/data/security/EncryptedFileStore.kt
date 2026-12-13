package com.companyguard.app.data.security

import android.content.Context
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import java.io.File
import java.io.IOException
import java.security.KeyStore
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey

/** AES-256 key kept inside the Android Keystore. It never leaves the device. */
class KeystoreKeyProvider(private val alias: String = DEFAULT_ALIAS) {
    fun key(): SecretKey {
        val keyStore = KeyStore.getInstance(PROVIDER).apply { load(null) }
        val existing = keyStore.getEntry(alias, null) as? KeyStore.SecretKeyEntry
        if (existing != null) return existing.secretKey

        val generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, PROVIDER)
        generator.init(
            KeyGenParameterSpec.Builder(
                alias,
                KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT
            )
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .setKeySize(256)
                .build()
        )
        return generator.generateKey()
    }

    companion object {
        const val DEFAULT_ALIAS = "companyguard_local_files"
        private const val PROVIDER = "AndroidKeyStore"
    }
}

/**
 * Local files of the app, encrypted at rest with an Android Keystore key.
 *
 * The pending-upload store uses it: a queued document is written as ciphertext, so the file is
 * unreadable when it is copied off the device and no usable key is present.
 */
class EncryptedFileStore(
    context: Context,
    private val keys: KeystoreKeyProvider = KeystoreKeyProvider()
) {
    private val directory = File(context.filesDir, "pending-upload")

    fun write(id: String, plaintext: ByteArray) {
        val target = fileFor(id)
        if (!directory.exists() && !directory.mkdirs()) {
            throw IOException("Dossier local inaccessible.")
        }
        val temporary = File(directory, "${target.name}.tmp")
        temporary.writeBytes(AesGcmBox.seal(keys.key(), plaintext))
        if (!temporary.renameTo(target)) {
            temporary.delete()
            throw IOException("Écriture locale impossible.")
        }
    }

    fun read(id: String): ByteArray = AesGcmBox.open(keys.key(), fileFor(id).readBytes())

    fun exists(id: String): Boolean = fileFor(id).isFile

    fun delete(id: String): Boolean = fileFor(id).delete()

    fun list(): List<String> = directory
        .listFiles { file -> file.isFile && !file.name.endsWith(".tmp") }
        ?.map { it.name }
        ?.sorted()
        ?: emptyList()

    private fun fileFor(id: String): File {
        require(SAFE_ID.matches(id)) { "Identifiant de fichier invalide." }
        return File(directory, id)
    }

    private companion object {
        val SAFE_ID = Regex("^[A-Za-z0-9_-]{1,80}$")
    }
}
