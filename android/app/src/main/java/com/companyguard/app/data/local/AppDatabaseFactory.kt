package com.companyguard.app.data.local

import android.content.Context
import androidx.room.Room
import net.zetetic.database.sqlcipher.SQLiteDatabase
import net.zetetic.database.sqlcipher.SupportOpenHelperFactory
import java.io.File

/**
 * Builds the local Room database with SQLCipher, so the whole file is encrypted at rest.
 *
 * The passphrase comes from [com.companyguard.app.data.security.DatabaseKeyStore] and is backed
 * by the Android Keystore. A database written by an older version (plain SQLite) is converted
 * once, before Room opens it, so no local change is lost during the upgrade.
 */
object AppDatabaseFactory {
    const val DATABASE_NAME = "companyguard.db"

    @Volatile
    private var libraryLoaded = false

    fun build(context: Context, passphrase: String): AppDatabase {
        require(passphrase.isNotBlank()) { "Phrase secrète de la base manquante." }
        loadSqlCipher()
        migratePlaintextDatabase(context, passphrase)

        val database = open(context, passphrase)
        try {
            // Force the file open now, so a key mismatch is visible here and not in a random query.
            database.openHelper.writableDatabase
        } catch (e: Exception) {
            database.close()
            if (!isKeyFailure(e)) throw e
            // The Keystore key no longer matches the file: the data is unreadable anyway.
            // Keep the file for support, and start a new encrypted database.
            quarantine(context)
            return open(context, passphrase)
        }
        return database
    }

    private fun open(context: Context, passphrase: String): AppDatabase =
        Room.databaseBuilder(context, AppDatabase::class.java, DATABASE_NAME)
            .openHelperFactory(
                SupportOpenHelperFactory(passphrase.toByteArray(Charsets.US_ASCII))
            )
            .addMigrations(AppDatabase.MIGRATION_1_2, AppDatabase.MIGRATION_2_3, AppDatabase.MIGRATION_3_4)
            .build()

    /**
     * Converts a plain SQLite file into an encrypted one, then replaces it.
     * Runs once per installation; the export is done by SQLCipher itself.
     */
    internal fun migratePlaintextDatabase(context: Context, passphrase: String) {
        val databaseFile = context.getDatabasePath(DATABASE_NAME)
        if (!databaseFile.isFile || !SqliteFileHeader.isPlaintext(databaseFile)) return

        val parent = databaseFile.parentFile
            ?: throw IllegalStateException("Dossier de données local introuvable.")
        parent.mkdirs()
        parent.setWritable(true)
        parent.setReadable(true, false)
        // Make sure the source file is writable before we open it read-write.
        databaseFile.setWritable(true)
        databaseFile.setReadable(true)
        val encryptedFile = File(parent, "$DATABASE_NAME.enc")
        // Remove any leftover encrypted file (and its sidecars) from a previous, possibly
        // failed, run before attaching: a stale read-only file makes sqlcipher_export fail.
        listOf("", "-wal", "-shm", "-journal").forEach { suffix ->
            File(parent, "$DATABASE_NAME.enc$suffix").delete()
        }
        encryptedFile.delete()

        val plaintext = SQLiteDatabase.openDatabase(
            databaseFile.absolutePath,
            "",
            null,
            SQLiteDatabase.OPEN_READWRITE
        )
        try {
            val path = encryptedFile.absolutePath.replace("'", "''")
            plaintext.rawExecSQL("ATTACH DATABASE '$path' AS encrypted KEY '$passphrase'")
            plaintext.rawExecSQL("SELECT sqlcipher_export('encrypted')")
            plaintext.rawExecSQL("DETACH DATABASE encrypted")
        } finally {
            plaintext.close()
        }

        val sidecars = listOf("-wal", "-shm", "-journal")
            .map { File(parent, DATABASE_NAME + it) }
        if (!databaseFile.delete()) {
            throw IllegalStateException("Conversion de la base locale impossible (fichier verrouillé).")
        }
        sidecars.forEach { it.delete() }
        if (!encryptedFile.renameTo(databaseFile)) {
            throw IllegalStateException("Conversion de la base locale impossible (renommage).")
        }
        databaseFile.setWritable(true)
        databaseFile.setReadable(true)
    }

    /** Keeps an unreadable database aside instead of deleting it. */
    private fun quarantine(context: Context) {
        val databaseFile = context.getDatabasePath(DATABASE_NAME)
        if (!databaseFile.isFile) return
        val parent = databaseFile.parentFile ?: return
        val target = File(parent, "$DATABASE_NAME.unreadable-${System.currentTimeMillis()}")
        databaseFile.renameTo(target)
        listOf("-wal", "-shm", "-journal").forEach { File(parent, DATABASE_NAME + it).delete() }
    }

    private fun isKeyFailure(error: Throwable): Boolean {
        val text = error.message?.lowercase().orEmpty()
        return text.contains("not a database") || text.contains("file is encrypted")
    }

    private fun loadSqlCipher() {
        if (libraryLoaded) return
        synchronized(this) {
            if (libraryLoaded) return
            try {
                System.loadLibrary("sqlcipher")
            } catch (e: UnsatisfiedLinkError) {
                throw IllegalStateException(
                    "Chiffrement de la base locale indisponible sur cet appareil.",
                    e
                )
            }
            libraryLoaded = true
        }
    }
}
